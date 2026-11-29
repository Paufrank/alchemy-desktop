using System;
using System.Runtime.InteropServices;
using System.Text;
using AlchemyWallpaper.Core;

namespace AlchemyWallpaper.Platform.Windows
{
    // Pure-COM DirectComposition + DXGI Flip-Discard + D3D11 HLSL GPU Upscaler & Post-FX presenter.
    // Falls back cleanly to direct swapchain blit + DComp linear scale if shader compilation fails.
    internal sealed class DCompPresenter : IFramePresenter
    {
        private const uint D3D_DRIVER_TYPE_HARDWARE = 1;
        private const uint D3D_DRIVER_TYPE_WARP = 5;
        private const uint D3D11_CREATE_DEVICE_BGRA_SUPPORT = 0x20;
        private const uint D3D11_SDK_VERSION = 7;

        private const uint DXGI_FORMAT_B8G8R8A8_UNORM = 87;
        private const uint DXGI_USAGE_RENDER_TARGET_OUTPUT = 0x20;
        private const uint DXGI_SCALING_STRETCH = 0;
        private const uint DXGI_SWAP_EFFECT_FLIP_DISCARD = 4;
        private const uint DXGI_ALPHA_MODE_IGNORE = 3;
        private const int DCOMPOSITION_BITMAP_INTERPOLATION_MODE_LINEAR = 1;

        private const uint D3D11_BIND_CONSTANT_BUFFER = 4;
        private const uint D3D11_BIND_SHADER_RESOURCE = 8;
        private const uint D3D11_FILTER_MIN_MAG_MIP_POINT = 0x0;
        private const uint D3D11_FILTER_MIN_MAG_MIP_LINEAR = 0x15;
        private const uint D3D11_TEXTURE_ADDRESS_CLAMP = 3;
        private const uint D3D11_COMPARISON_NEVER = 1;
        private const uint D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST = 4;
        private const uint D3DCOMPILE_OPTIMIZATION_LEVEL3 = 0x8000;

        private static readonly Guid IID_IDXGIDevice = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
        private static readonly Guid IID_IDXGIFactory2 = new Guid("50c83a1c-e072-4c48-87b0-3630fa36a6d0");
        private static readonly Guid IID_ID3D11Texture2D = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
        private static readonly Guid IID_IDCompositionDevice = new Guid("C37EA93A-E7AA-450D-B16F-9746CB0407F3");

        private const string HlslSource = @"
Texture2D srcTex : register(t0);
SamplerState sampPoint : register(s0);
SamplerState sampLinear : register(s1);

cbuffer Params : register(b0)
{
    float4 srcSize; // (SrcW, SrcH, 1/SrcW, 1/SrcH)
    float4 fx1;     // (UpscaleMode, SharpenStrength, GlowStrength, Brightness)
    float4 fx2;     // (Contrast, Saturation, ChromaticShift, 0)
};

struct VSOut
{
    float4 pos : SV_Position;
    float2 uv  : TEXCOORD0;
};

VSOut VSMain(uint id : SV_VertexID)
{
    VSOut o;
    float2 uv = float2((id << 1) & 2, id & 2);
    o.uv = uv;
    o.pos = float4(uv * float2(2.0, -2.0) + float2(-1.0, 1.0), 0.0, 1.0);
    return o;
}

float4 CatmullRomWeights(float f)
{
    float f2 = f * f;
    float f3 = f2 * f;
    return float4(
        -0.5 * f3 + f2 - 0.5 * f,
         1.5 * f3 - 2.5 * f2 + 1.0,
        -1.5 * f3 + 2.0 * f2 + 0.5 * f,
         0.5 * f3 - 0.5 * f2);
}

float3 SampleBicubic(float2 uv)
{
    float2 tc = uv * srcSize.xy - 0.5;
    float2 basePos = floor(tc);
    float2 f = tc - basePos;
    float4 wx = CatmullRomWeights(f.x);
    float4 wy = CatmullRomWeights(f.y);
    float2 inv = srcSize.zw;
    float3 sum = 0.0;

    [unroll]
    for (int y = -1; y <= 2; y++)
    {
        float3 row = 0.0;
        [unroll]
        for (int x = -1; x <= 2; x++)
        {
            float2 p = (basePos + float2((float)x, (float)y) + 0.5) * inv;
            row += srcTex.SampleLevel(sampPoint, p, 0.0).rgb * wx[x + 1];
        }
        sum += row * wy[y + 1];
    }
    return saturate(sum);
}

float3 ApplyCAS(float3 c, float2 uv, float strength)
{
    float2 d = srcSize.zw;
    float3 n = srcTex.SampleLevel(sampLinear, uv + float2(0.0, -d.y), 0.0).rgb;
    float3 s = srcTex.SampleLevel(sampLinear, uv + float2(0.0,  d.y), 0.0).rgb;
    float3 e = srcTex.SampleLevel(sampLinear, uv + float2( d.x, 0.0), 0.0).rgb;
    float3 w = srcTex.SampleLevel(sampLinear, uv + float2(-d.x, 0.0), 0.0).rgb;

    float3 mn = min(c, min(min(n, s), min(e, w)));
    float3 mx = max(c, max(max(n, s), max(e, w)));
    float3 amp = saturate(min(mn, 1.0 - mx) / max(mx, 0.0001));
    float3 weight = -0.18 * saturate(strength) * sqrt(amp);
    return saturate((c + (n + s + e + w) * weight) / (1.0 + 4.0 * weight));
}

float3 SampleGlow(float2 uv)
{
    float2 d = srcSize.zw * 2.5;
    float3 g = max(srcTex.SampleLevel(sampLinear, uv, 0.0).rgb - 0.16, 0.0) * 0.25;
    g += max(srcTex.SampleLevel(sampLinear, uv + float2( d.x,  0.0), 0.0).rgb - 0.16, 0.0) * 0.125;
    g += max(srcTex.SampleLevel(sampLinear, uv + float2(-d.x,  0.0), 0.0).rgb - 0.16, 0.0) * 0.125;
    g += max(srcTex.SampleLevel(sampLinear, uv + float2( 0.0,  d.y), 0.0).rgb - 0.16, 0.0) * 0.125;
    g += max(srcTex.SampleLevel(sampLinear, uv + float2( 0.0, -d.y), 0.0).rgb - 0.16, 0.0) * 0.125;
    g += max(srcTex.SampleLevel(sampLinear, uv + float2( d.x,  d.y), 0.0).rgb - 0.16, 0.0) * 0.0625;
    g += max(srcTex.SampleLevel(sampLinear, uv + float2(-d.x,  d.y), 0.0).rgb - 0.16, 0.0) * 0.0625;
    g += max(srcTex.SampleLevel(sampLinear, uv + float2( d.x, -d.y), 0.0).rgb - 0.16, 0.0) * 0.0625;
    g += max(srcTex.SampleLevel(sampLinear, uv + float2(-d.x, -d.y), 0.0).rgb - 0.16, 0.0) * 0.0625;
    return g;
}

float4 PSMain(VSOut i) : SV_Target
{
    int mode = (int)(fx1.x + 0.5);
    float3 c;
    if (mode == 0)
        c = srcTex.SampleLevel(sampPoint, i.uv, 0.0).rgb;
    else if (mode == 1)
        c = srcTex.SampleLevel(sampLinear, i.uv, 0.0).rgb;
    else
    {
        c = SampleBicubic(i.uv);
        if (mode >= 3 && fx1.y > 0.001)
            c = ApplyCAS(c, i.uv, fx1.y);
    }

    if (fx1.z > 0.001)
        c += SampleGlow(i.uv) * (fx1.z * 0.90);

    if (fx2.z > 0.001)
    {
        float2 delta = (i.uv - 0.5) * (fx2.z * 0.0035);
        float rShift = srcTex.SampleLevel(sampLinear, i.uv + delta, 0.0).r;
        float bShift = srcTex.SampleLevel(sampLinear, i.uv - delta, 0.0).b;
        float mixAmt = saturate(fx2.z * 0.85);
        c.r = lerp(c.r, rShift, mixAmt);
        c.b = lerp(c.b, bShift, mixAmt);
    }

    c *= fx1.w;
    c = (c - 0.5) * fx2.x + 0.5;
    float luma = dot(c, float3(0.2126, 0.7152, 0.0722));
    c = lerp(float3(luma, luma, luma), c, fx2.y);
    return float4(saturate(c), 1.0);
}
";

        [StructLayout(LayoutKind.Sequential)]
        private struct DXGI_SAMPLE_DESC
        {
            public uint Count;
            public uint Quality;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DXGI_SWAP_CHAIN_DESC1
        {
            public uint Width;
            public uint Height;
            public uint Format;
            public int Stereo;
            public DXGI_SAMPLE_DESC SampleDesc;
            public uint BufferUsage;
            public uint BufferCount;
            public uint Scaling;
            public uint SwapEffect;
            public uint AlphaMode;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct D2D_MATRIX_3X2_F
        {
            public float _11, _12;
            public float _21, _22;
            public float _31, _32;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct D3D11_TEXTURE2D_DESC
        {
            public uint Width;
            public uint Height;
            public uint MipLevels;
            public uint ArraySize;
            public uint Format;
            public DXGI_SAMPLE_DESC SampleDesc;
            public uint Usage;
            public uint BindFlags;
            public uint CPUAccessFlags;
            public uint MiscFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct D3D11_BUFFER_DESC
        {
            public uint ByteWidth;
            public uint Usage;
            public uint BindFlags;
            public uint CPUAccessFlags;
            public uint MiscFlags;
            public uint StructureByteStride;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct D3D11_SAMPLER_DESC
        {
            public uint Filter;
            public uint AddressU;
            public uint AddressV;
            public uint AddressW;
            public float MipLODBias;
            public uint MaxAnisotropy;
            public uint ComparisonFunc;
            public float BorderColor0;
            public float BorderColor1;
            public float BorderColor2;
            public float BorderColor3;
            public float MinLOD;
            public float MaxLOD;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct D3D11_VIEWPORT
        {
            public float TopLeftX;
            public float TopLeftY;
            public float Width;
            public float Height;
            public float MinDepth;
            public float MaxDepth;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CbParams
        {
            public float SrcW, SrcH, InvSrcW, InvSrcH;
            public float UpscaleMode, SharpenStrength, GlowStrength, Brightness;
            public float Contrast, Saturation, ChromaticShift, Pad1;
        }

        // ID3DBlob vtable delegates
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate IntPtr BlobGetBufferPointerDelegate(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate UIntPtr BlobGetBufferSizeDelegate(IntPtr self);

        // ID3D11Device vtable delegates
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CreateBufferDelegate(IntPtr self, ref D3D11_BUFFER_DESC pDesc, IntPtr pInitialData, out IntPtr ppBuffer);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CreateTexture2DDelegate(IntPtr self, ref D3D11_TEXTURE2D_DESC pDesc, IntPtr pInitialData, out IntPtr ppTexture2D);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CreateSrvDelegate(IntPtr self, IntPtr pResource, IntPtr pDesc, out IntPtr ppSRView);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CreateRtvDelegate(IntPtr self, IntPtr pResource, IntPtr pDesc, out IntPtr ppRTView);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CreateVertexShaderDelegate(IntPtr self, IntPtr pBytecode, UIntPtr bytecodeLen, IntPtr pClassLinkage, out IntPtr ppVS);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CreatePixelShaderDelegate(IntPtr self, IntPtr pBytecode, UIntPtr bytecodeLen, IntPtr pClassLinkage, out IntPtr ppPS);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CreateSamplerStateDelegate(IntPtr self, ref D3D11_SAMPLER_DESC pDesc, out IntPtr ppSampler);

        // ID3D11DeviceContext vtable delegates
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void PSSetShaderResourcesDelegate(IntPtr self, uint startSlot, uint numViews, IntPtr[] ppViews);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void PSSetShaderDelegate(IntPtr self, IntPtr pPS, IntPtr ppClassInstances, uint numClassInstances);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void PSSetSamplersDelegate(IntPtr self, uint startSlot, uint numSamplers, IntPtr[] ppSamplers);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void VSSetShaderDelegate(IntPtr self, IntPtr pVS, IntPtr ppClassInstances, uint numClassInstances);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void DrawDelegate(IntPtr self, uint vertexCount, uint startVertexLocation);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void PSSetConstantBuffersDelegate(IntPtr self, uint startSlot, uint numBuffers, IntPtr[] ppBuffers);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void IASetPrimitiveTopologyDelegate(IntPtr self, uint topology);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void OMSetRenderTargetsDelegate(IntPtr self, uint numViews, IntPtr[] ppRtvs, IntPtr pDsv);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void RSSetViewportsDelegate(IntPtr self, uint numViewports, ref D3D11_VIEWPORT pViewport);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void UpdateSubresourceDelegate(IntPtr self, IntPtr dstRes, uint dstSubres, IntPtr dstBox, IntPtr srcData, uint srcRowPitch, uint srcDepthPitch);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void ClearStateDelegate(IntPtr self);

        // DXGI & DirectComposition vtable delegates
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CreateSwapChainForCompositionDelegate(IntPtr self, IntPtr pDevice, ref DXGI_SWAP_CHAIN_DESC1 pDesc, IntPtr pRestrictToOutput, out IntPtr ppSwapChain);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int SwapChainPresentDelegate(IntPtr self, uint syncInterval, uint flags);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int SwapChainGetBufferDelegate(IntPtr self, uint buffer, ref Guid riid, out IntPtr ppSurface);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int SwapChainResizeBuffersDelegate(IntPtr self, uint bufferCount, uint width, uint height, uint newFormat, uint flags);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int DCompCommitDelegate(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int DCompCreateTargetForHwndDelegate(IntPtr self, IntPtr hwnd, int topmost, out IntPtr ppTarget);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int DCompCreateVisualDelegate(IntPtr self, out IntPtr ppVisual);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int TargetSetRootDelegate(IntPtr self, IntPtr visual);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int VisualSetTransformDelegate(IntPtr self, ref D2D_MATRIX_3X2_F matrix);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int VisualSetInterpolationDelegate(IntPtr self, int mode);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int VisualSetContentDelegate(IntPtr self, IntPtr content);

        // Core COM objects
        private IntPtr _d3dDev;
        private IntPtr _d3dCtx;
        private IntPtr _dxgiDev;
        private IntPtr _factory2;
        private IntPtr _dcompDev;
        private IntPtr _swapChain;
        private IntPtr _target;
        private IntPtr _visual;

        // HLSL pipeline COM objects
        private IntPtr _vs;
        private IntPtr _ps;
        private IntPtr _sampPoint;
        private IntPtr _sampLinear;
        private IntPtr _cb;
        private IntPtr _srcTex;
        private IntPtr _srcSrv;
        private IntPtr _backBuf;
        private IntPtr _rtv;
        private IntPtr _cbDataPtr;

        // Cached delegates
        private CreateBufferDelegate _devCreateBuffer;
        private CreateTexture2DDelegate _devCreateTexture2D;
        private CreateSrvDelegate _devCreateSrv;
        private CreateRtvDelegate _devCreateRtv;
        private CreateVertexShaderDelegate _devCreateVS;
        private CreatePixelShaderDelegate _devCreatePS;
        private CreateSamplerStateDelegate _devCreateSampler;

        private PSSetShaderResourcesDelegate _ctxPsSetSrvs;
        private PSSetShaderDelegate _ctxPsSetShader;
        private PSSetSamplersDelegate _ctxPsSetSamplers;
        private VSSetShaderDelegate _ctxVsSetShader;
        private DrawDelegate _ctxDraw;
        private PSSetConstantBuffersDelegate _ctxPsSetCbs;
        private IASetPrimitiveTopologyDelegate _ctxIaSetTopology;
        private OMSetRenderTargetsDelegate _ctxOmSetRtvs;
        private RSSetViewportsDelegate _ctxRsSetViewports;
        private UpdateSubresourceDelegate _ctxUpdateSubresource;
        private ClearStateDelegate _ctxClearState;

        private CreateSwapChainForCompositionDelegate _createSwapChain;
        private SwapChainPresentDelegate _scPresent;
        private SwapChainGetBufferDelegate _scGetBuffer;
        private SwapChainResizeBuffersDelegate _scResizeBuffers;
        private DCompCommitDelegate _dcompCommit;
        private DCompCreateTargetForHwndDelegate _dcompCreateTarget;
        private TargetSetRootDelegate _targetSetRoot;
        private VisualSetTransformDelegate _visualSetTransform;
        private VisualSetInterpolationDelegate _visualSetInterpolation;
        private VisualSetContentDelegate _visualSetContent;

        // Reusable zero-alloc binding arrays
        private readonly IntPtr[] _rtvArr = new IntPtr[1];
        private readonly IntPtr[] _srvArr = new IntPtr[1];
        private readonly IntPtr[] _cbArr = new IntPtr[1];
        private readonly IntPtr[] _sampArr = new IntPtr[2];

        private int _scW;
        private int _scH;
        private int _srcW;
        private int _srcH;
        private bool _shaderActive;
        private string _shaderStatus;

        public string DriverName { get; private set; }
        public uint FeatureLevel { get; private set; }
        public bool ShaderActive { get { return _shaderActive; } }
        public string ShaderStatus { get { return _shaderStatus; } }
        public float ChromaticShift { get; set; }
        public bool IsReady
        {
            get
            {
                if (_target == IntPtr.Zero || _swapChain == IntPtr.Zero) return false;
                if (_shaderActive && (_srcTex == IntPtr.Zero || _srcSrv == IntPtr.Zero || _rtv == IntPtr.Zero)) return false;
                return true;
            }
        }

        private static T GetSlot<T>(IntPtr comObj, int slot) where T : class
        {
            IntPtr vtable = Marshal.ReadIntPtr(comObj);
            IntPtr fn = Marshal.ReadIntPtr(vtable, slot * IntPtr.Size);
            return Marshal.GetDelegateForFunctionPointer(fn, typeof(T)) as T;
        }

        private static void SafeRelease(ref IntPtr ptr)
        {
            if (ptr != IntPtr.Zero)
            {
                try { Marshal.Release(ptr); } catch { }
                ptr = IntPtr.Zero;
            }
        }

        public static bool TryCreate(out DCompPresenter presenter, out string info)
        {
            return TryCreate(out presenter, out info, false);
        }

        public static bool TryCreate(out DCompPresenter presenter, out string info, bool disableShaders)
        {
            presenter = null;
            DCompPresenter p = new DCompPresenter();
            try
            {
                uint fl;
                string drv = "HW";
                int hr = Native.D3D11CreateDevice(
                    IntPtr.Zero, D3D_DRIVER_TYPE_HARDWARE, IntPtr.Zero, D3D11_CREATE_DEVICE_BGRA_SUPPORT,
                    IntPtr.Zero, 0, D3D11_SDK_VERSION, out p._d3dDev, out fl, out p._d3dCtx);
                if (hr < 0 || p._d3dDev == IntPtr.Zero)
                {
                    drv = "WARP";
                    hr = Native.D3D11CreateDevice(
                        IntPtr.Zero, D3D_DRIVER_TYPE_WARP, IntPtr.Zero, D3D11_CREATE_DEVICE_BGRA_SUPPORT,
                        IntPtr.Zero, 0, D3D11_SDK_VERSION, out p._d3dDev, out fl, out p._d3dCtx);
                }
                if (hr < 0 || p._d3dDev == IntPtr.Zero || p._d3dCtx == IntPtr.Zero)
                {
                    info = string.Format("D3D11CreateDevice failed hr=0x{0:X8}", hr);
                    p.Dispose();
                    return false;
                }
                p.DriverName = drv;
                p.FeatureLevel = fl;

                Guid iidDxgi = IID_IDXGIDevice;
                hr = Marshal.QueryInterface(p._d3dDev, ref iidDxgi, out p._dxgiDev);
                if (hr < 0 || p._dxgiDev == IntPtr.Zero)
                {
                    info = string.Format("QI(IDXGIDevice) failed hr=0x{0:X8}", hr);
                    p.Dispose();
                    return false;
                }

                Guid iidFac = IID_IDXGIFactory2;
                hr = Native.CreateDXGIFactory1(ref iidFac, out p._factory2);
                if (hr < 0 || p._factory2 == IntPtr.Zero)
                {
                    info = string.Format("CreateDXGIFactory1(IDXGIFactory2) failed hr=0x{0:X8}", hr);
                    p.Dispose();
                    return false;
                }

                Guid iidDComp = IID_IDCompositionDevice;
                hr = Native.DCompositionCreateDevice(p._dxgiDev, ref iidDComp, out p._dcompDev);
                if (hr < 0 || p._dcompDev == IntPtr.Zero)
                {
                    info = string.Format("DCompositionCreateDevice failed hr=0x{0:X8}", hr);
                    p.Dispose();
                    return false;
                }

                // Bind ID3D11Device slots
                p._devCreateBuffer = GetSlot<CreateBufferDelegate>(p._d3dDev, 3);
                p._devCreateTexture2D = GetSlot<CreateTexture2DDelegate>(p._d3dDev, 5);
                p._devCreateSrv = GetSlot<CreateSrvDelegate>(p._d3dDev, 7);
                p._devCreateRtv = GetSlot<CreateRtvDelegate>(p._d3dDev, 9);
                p._devCreateVS = GetSlot<CreateVertexShaderDelegate>(p._d3dDev, 12);
                p._devCreatePS = GetSlot<CreatePixelShaderDelegate>(p._d3dDev, 15);
                p._devCreateSampler = GetSlot<CreateSamplerStateDelegate>(p._d3dDev, 23);

                // Bind ID3D11DeviceContext slots
                p._ctxPsSetSrvs = GetSlot<PSSetShaderResourcesDelegate>(p._d3dCtx, 8);
                p._ctxPsSetShader = GetSlot<PSSetShaderDelegate>(p._d3dCtx, 9);
                p._ctxPsSetSamplers = GetSlot<PSSetSamplersDelegate>(p._d3dCtx, 10);
                p._ctxVsSetShader = GetSlot<VSSetShaderDelegate>(p._d3dCtx, 11);
                p._ctxDraw = GetSlot<DrawDelegate>(p._d3dCtx, 13);
                p._ctxPsSetCbs = GetSlot<PSSetConstantBuffersDelegate>(p._d3dCtx, 16);
                p._ctxIaSetTopology = GetSlot<IASetPrimitiveTopologyDelegate>(p._d3dCtx, 24);
                p._ctxOmSetRtvs = GetSlot<OMSetRenderTargetsDelegate>(p._d3dCtx, 33);
                p._ctxRsSetViewports = GetSlot<RSSetViewportsDelegate>(p._d3dCtx, 44);
                p._ctxUpdateSubresource = GetSlot<UpdateSubresourceDelegate>(p._d3dCtx, 48);
                p._ctxClearState = GetSlot<ClearStateDelegate>(p._d3dCtx, 110);

                // Bind DXGI & DComp slots
                p._createSwapChain = GetSlot<CreateSwapChainForCompositionDelegate>(p._factory2, 24);
                p._dcompCommit = GetSlot<DCompCommitDelegate>(p._dcompDev, 3);
                p._dcompCreateTarget = GetSlot<DCompCreateTargetForHwndDelegate>(p._dcompDev, 6);
                DCompCreateVisualDelegate createVisual = GetSlot<DCompCreateVisualDelegate>(p._dcompDev, 7);

                hr = createVisual(p._dcompDev, out p._visual);
                if (hr < 0 || p._visual == IntPtr.Zero)
                {
                    info = string.Format("CreateVisual failed hr=0x{0:X8}", hr);
                    p.Dispose();
                    return false;
                }

                p._visualSetTransform = GetSlot<VisualSetTransformDelegate>(p._visual, 8);
                p._visualSetInterpolation = GetSlot<VisualSetInterpolationDelegate>(p._visual, 11);
                p._visualSetContent = GetSlot<VisualSetContentDelegate>(p._visual, 15);

                string shaderErr;
                if (disableShaders)
                {
                    p._shaderActive = false;
                    shaderErr = "Disabled";
                }
                else
                {
                    p._shaderActive = p.InitHlslPipeline(out shaderErr);
                }
                p._shaderStatus = shaderErr;

                info = string.Format("OK driver={0} fl=0x{1:X} hlsl={2}", drv, fl, p._shaderActive ? "OK" : ("FALLBACK(" + shaderErr + ")"));
                presenter = p;
                return true;
            }
            catch (Exception ex)
            {
                info = "Exception: " + ex.GetType().Name + ": " + ex.Message;
                p.Dispose();
                return false;
            }
        }

        private bool InitHlslPipeline(out string status)
        {
            IntPtr srcMem = IntPtr.Zero;
            IntPtr vsBlob = IntPtr.Zero;
            IntPtr psBlob = IntPtr.Zero;
            bool ok = false;
            try
            {
                byte[] srcBytes = Encoding.ASCII.GetBytes(HlslSource);
                srcMem = Marshal.AllocHGlobal(srcBytes.Length);
                Marshal.Copy(srcBytes, 0, srcMem, srcBytes.Length);

                string compileErr;
                if (!CompileShader(srcMem, srcBytes.Length, "VSMain", "vs_4_0", out vsBlob, out compileErr))
                {
                    status = "VS:" + compileErr;
                    return false;
                }
                if (!CompileShader(srcMem, srcBytes.Length, "PSMain", "ps_4_0", out psBlob, out compileErr))
                {
                    status = "PS:" + compileErr;
                    return false;
                }

                BlobGetBufferPointerDelegate vsPtrFn = GetSlot<BlobGetBufferPointerDelegate>(vsBlob, 3);
                BlobGetBufferSizeDelegate vsSizeFn = GetSlot<BlobGetBufferSizeDelegate>(vsBlob, 4);
                int hr = _devCreateVS(_d3dDev, vsPtrFn(vsBlob), vsSizeFn(vsBlob), IntPtr.Zero, out _vs);
                if (hr < 0 || _vs == IntPtr.Zero)
                {
                    status = string.Format("CreateVS hr=0x{0:X8}", hr);
                    return false;
                }

                BlobGetBufferPointerDelegate psPtrFn = GetSlot<BlobGetBufferPointerDelegate>(psBlob, 3);
                BlobGetBufferSizeDelegate psSizeFn = GetSlot<BlobGetBufferSizeDelegate>(psBlob, 4);
                hr = _devCreatePS(_d3dDev, psPtrFn(psBlob), psSizeFn(psBlob), IntPtr.Zero, out _ps);
                if (hr < 0 || _ps == IntPtr.Zero)
                {
                    status = string.Format("CreatePS hr=0x{0:X8}", hr);
                    return false;
                }

                D3D11_SAMPLER_DESC sd = new D3D11_SAMPLER_DESC();
                sd.Filter = D3D11_FILTER_MIN_MAG_MIP_POINT;
                sd.AddressU = D3D11_TEXTURE_ADDRESS_CLAMP;
                sd.AddressV = D3D11_TEXTURE_ADDRESS_CLAMP;
                sd.AddressW = D3D11_TEXTURE_ADDRESS_CLAMP;
                sd.MipLODBias = 0f;
                sd.MaxAnisotropy = 1;
                sd.ComparisonFunc = D3D11_COMPARISON_NEVER;
                sd.MinLOD = 0f;
                sd.MaxLOD = float.MaxValue;

                hr = _devCreateSampler(_d3dDev, ref sd, out _sampPoint);
                if (hr < 0 || _sampPoint == IntPtr.Zero)
                {
                    status = string.Format("CreateSampler(Point) hr=0x{0:X8}", hr);
                    return false;
                }

                sd.Filter = D3D11_FILTER_MIN_MAG_MIP_LINEAR;
                hr = _devCreateSampler(_d3dDev, ref sd, out _sampLinear);
                if (hr < 0 || _sampLinear == IntPtr.Zero)
                {
                    status = string.Format("CreateSampler(Linear) hr=0x{0:X8}", hr);
                    return false;
                }

                D3D11_BUFFER_DESC bd = new D3D11_BUFFER_DESC();
                bd.ByteWidth = (uint)Marshal.SizeOf(typeof(CbParams));
                bd.Usage = 0; // DEFAULT
                bd.BindFlags = D3D11_BIND_CONSTANT_BUFFER;
                hr = _devCreateBuffer(_d3dDev, ref bd, IntPtr.Zero, out _cb);
                if (hr < 0 || _cb == IntPtr.Zero)
                {
                    status = string.Format("CreateBuffer(CB) hr=0x{0:X8}", hr);
                    return false;
                }

                _cbDataPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(CbParams)));
                _sampArr[0] = _sampPoint;
                _sampArr[1] = _sampLinear;
                _cbArr[0] = _cb;

                ok = true;
                status = "OK";
                return true;
            }
            catch (Exception ex)
            {
                status = ex.GetType().Name + ":" + ex.Message;
                return false;
            }
            finally
            {
                if (!ok) ReleaseHlslObjects();
                SafeRelease(ref vsBlob);
                SafeRelease(ref psBlob);
                if (srcMem != IntPtr.Zero) Marshal.FreeHGlobal(srcMem);
            }
        }

        private static bool CompileShader(IntPtr srcPtr, int srcLen, string entry, string target, out IntPtr codeBlob, out string error)
        {
            IntPtr errBlob = IntPtr.Zero;
            codeBlob = IntPtr.Zero;
            try
            {
                int hr = Native.D3DCompile(
                    srcPtr, (UIntPtr)srcLen, "alchemy_upscale.hlsl",
                    IntPtr.Zero, IntPtr.Zero, entry, target,
                    D3DCOMPILE_OPTIMIZATION_LEVEL3, 0,
                    out codeBlob, out errBlob);
                if (hr < 0 || codeBlob == IntPtr.Zero)
                {
                    string msg = string.Format("hr=0x{0:X8}", hr);
                    if (errBlob != IntPtr.Zero)
                    {
                        try
                        {
                            BlobGetBufferPointerDelegate pFn = GetSlot<BlobGetBufferPointerDelegate>(errBlob, 3);
                            BlobGetBufferSizeDelegate sFn = GetSlot<BlobGetBufferSizeDelegate>(errBlob, 4);
                            int len = Math.Min(256, (int)(ulong)sFn(errBlob));
                            if (len > 0) msg += " " + Marshal.PtrToStringAnsi(pFn(errBlob), len).Replace("\r", " ").Replace("\n", " ");
                        }
                        catch { }
                    }
                    error = msg;
                    SafeRelease(ref codeBlob);
                    return false;
                }
                error = "OK";
                return true;
            }
            finally
            {
                SafeRelease(ref errBlob);
            }
        }

        private void ReleaseSwapChainViews()
        {
            if (_ctxClearState != null && _d3dCtx != IntPtr.Zero)
                _ctxClearState(_d3dCtx);
            SafeRelease(ref _rtv);
            SafeRelease(ref _backBuf);
            _rtvArr[0] = IntPtr.Zero;
        }

        private void ReleaseSourceTexture()
        {
            SafeRelease(ref _srcSrv);
            SafeRelease(ref _srcTex);
            _srvArr[0] = IntPtr.Zero;
            _srcW = 0;
            _srcH = 0;
        }

        private void ReleaseHlslObjects()
        {
            ReleaseSourceTexture();
            ReleaseSwapChainViews();
            SafeRelease(ref _cb);
            SafeRelease(ref _sampLinear);
            SafeRelease(ref _sampPoint);
            SafeRelease(ref _ps);
            SafeRelease(ref _vs);
            _cbArr[0] = IntPtr.Zero;
            _sampArr[0] = IntPtr.Zero;
            _sampArr[1] = IntPtr.Zero;
            if (_cbDataPtr != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_cbDataPtr);
                _cbDataPtr = IntPtr.Zero;
            }
        }

        private bool CreateSwapChainRtv(out string error)
        {
            ReleaseSwapChainViews();
            Guid iidTex = IID_ID3D11Texture2D;
            int hr = _scGetBuffer(_swapChain, 0, ref iidTex, out _backBuf);
            if (hr < 0 || _backBuf == IntPtr.Zero)
            {
                error = string.Format("SwapChain.GetBuffer failed hr=0x{0:X8}", hr);
                return false;
            }
            hr = _devCreateRtv(_d3dDev, _backBuf, IntPtr.Zero, out _rtv);
            if (hr < 0 || _rtv == IntPtr.Zero)
            {
                SafeRelease(ref _backBuf);
                error = string.Format("CreateRenderTargetView failed hr=0x{0:X8}", hr);
                return false;
            }
            _rtvArr[0] = _rtv;
            error = "OK";
            return true;
        }

        private bool EnsureSourceTexture(int srcW, int srcH, out string error)
        {
            if (_srcTex != IntPtr.Zero && _srcSrv != IntPtr.Zero && _srcW == srcW && _srcH == srcH)
            {
                error = "OK";
                return true;
            }

            ReleaseSourceTexture();
            D3D11_TEXTURE2D_DESC td = new D3D11_TEXTURE2D_DESC();
            td.Width = (uint)srcW;
            td.Height = (uint)srcH;
            td.MipLevels = 1;
            td.ArraySize = 1;
            td.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
            td.SampleDesc.Count = 1;
            td.SampleDesc.Quality = 0;
            td.Usage = 0; // DEFAULT
            td.BindFlags = D3D11_BIND_SHADER_RESOURCE;

            int hr = _devCreateTexture2D(_d3dDev, ref td, IntPtr.Zero, out _srcTex);
            if (hr < 0 || _srcTex == IntPtr.Zero)
            {
                error = string.Format("CreateTexture2D({0}x{1}) failed hr=0x{2:X8}", srcW, srcH, hr);
                return false;
            }

            hr = _devCreateSrv(_d3dDev, _srcTex, IntPtr.Zero, out _srcSrv);
            if (hr < 0 || _srcSrv == IntPtr.Zero)
            {
                SafeRelease(ref _srcTex);
                error = string.Format("CreateShaderResourceView failed hr=0x{0:X8}", hr);
                return false;
            }

            _srcW = srcW;
            _srcH = srcH;
            _srvArr[0] = _srcSrv;
            error = "OK";
            return true;
        }

        public void DetachTarget()
        {
            if (_target != IntPtr.Zero)
            {
                try
                {
                    if (_targetSetRoot != null) _targetSetRoot(_target, IntPtr.Zero);
                    if (_dcompCommit != null && _dcompDev != IntPtr.Zero) _dcompCommit(_dcompDev);
                }
                catch { }
                SafeRelease(ref _target);
                _targetSetRoot = null;
            }
        }

        public bool AttachTarget(IntPtr hwnd, out string error)
        {
            DetachTarget();
            int hr = _dcompCreateTarget(_dcompDev, hwnd, 1, out _target);
            if (hr < 0 || _target == IntPtr.Zero)
            {
                error = string.Format("CreateTargetForHwnd failed hr=0x{0:X8}", hr);
                return false;
            }
            _targetSetRoot = GetSlot<TargetSetRootDelegate>(_target, 3);
            hr = _targetSetRoot(_target, _visual);
            if (hr < 0)
            {
                error = string.Format("Target.SetRoot failed hr=0x{0:X8}", hr);
                DetachTarget();
                return false;
            }
            hr = _dcompCommit(_dcompDev);
            if (hr < 0)
            {
                error = string.Format("DComp.Commit(AttachTarget) failed hr=0x{0:X8}", hr);
                DetachTarget();
                return false;
            }
            error = "OK";
            return true;
        }

        public bool Resize(int sourceWidth, int sourceHeight, int targetWidth, int targetHeight, out string error)
        {
            if (sourceWidth < 1 || sourceHeight < 1 || targetWidth < 1 || targetHeight < 1)
            {
                error = "Invalid dimensions";
                return false;
            }

            // In HLSL mode, swapchain is native targetWidth x targetHeight; in fallback blit mode, swapchain is sourceWidth x sourceHeight.
            int desiredScW = _shaderActive ? targetWidth : sourceWidth;
            int desiredScH = _shaderActive ? targetHeight : sourceHeight;
            int hr;

            if (_swapChain == IntPtr.Zero)
            {
                DXGI_SWAP_CHAIN_DESC1 desc = new DXGI_SWAP_CHAIN_DESC1();
                desc.Width = (uint)desiredScW;
                desc.Height = (uint)desiredScH;
                desc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
                desc.Stereo = 0;
                desc.SampleDesc.Count = 1;
                desc.SampleDesc.Quality = 0;
                desc.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT;
                desc.BufferCount = 2;
                desc.Scaling = DXGI_SCALING_STRETCH;
                desc.SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD;
                desc.AlphaMode = DXGI_ALPHA_MODE_IGNORE;
                desc.Flags = 0;

                hr = _createSwapChain(_factory2, _d3dDev, ref desc, IntPtr.Zero, out _swapChain);
                if (hr < 0 || _swapChain == IntPtr.Zero)
                {
                    error = string.Format("CreateSwapChainForComposition({0}x{1}) failed hr=0x{2:X8}", desiredScW, desiredScH, hr);
                    return false;
                }
                _scPresent = GetSlot<SwapChainPresentDelegate>(_swapChain, 8);
                _scGetBuffer = GetSlot<SwapChainGetBufferDelegate>(_swapChain, 9);
                _scResizeBuffers = GetSlot<SwapChainResizeBuffersDelegate>(_swapChain, 13);
                _scW = desiredScW;
                _scH = desiredScH;

                hr = _visualSetContent(_visual, _swapChain);
                if (hr < 0)
                {
                    error = string.Format("Visual.SetContent failed hr=0x{0:X8}", hr);
                    return false;
                }
                hr = _visualSetInterpolation(_visual, DCOMPOSITION_BITMAP_INTERPOLATION_MODE_LINEAR);
                if (hr < 0)
                {
                    error = string.Format("Visual.SetBitmapInterpolationMode failed hr=0x{0:X8}", hr);
                    return false;
                }

                if (_shaderActive && !CreateSwapChainRtv(out error))
                    return false;
            }
            else if (desiredScW != _scW || desiredScH != _scH)
            {
                ReleaseSwapChainViews();
                hr = _scResizeBuffers(_swapChain, 2, (uint)desiredScW, (uint)desiredScH, DXGI_FORMAT_B8G8R8A8_UNORM, 0);
                if (hr < 0)
                {
                    error = string.Format("SwapChain.ResizeBuffers({0}x{1}) failed hr=0x{2:X8}", desiredScW, desiredScH, hr);
                    return false;
                }
                _scW = desiredScW;
                _scH = desiredScH;

                if (_shaderActive && !CreateSwapChainRtv(out error))
                    return false;
            }

            if (_shaderActive)
            {
                if (!EnsureSourceTexture(sourceWidth, sourceHeight, out error))
                    return false;
            }

            D2D_MATRIX_3X2_F mat = new D2D_MATRIX_3X2_F();
            if (_shaderActive)
            {
                mat._11 = 1f;
                mat._22 = 1f;
            }
            else
            {
                mat._11 = (float)targetWidth / sourceWidth;
                mat._22 = (float)targetHeight / sourceHeight;
            }

            hr = _visualSetTransform(_visual, ref mat);
            if (hr < 0)
            {
                error = string.Format("Visual.SetTransform failed hr=0x{0:X8}", hr);
                return false;
            }
            hr = _dcompCommit(_dcompDev);
            if (hr < 0)
            {
                error = string.Format("DComp.Commit(Resize) failed hr=0x{0:X8}", hr);
                return false;
            }
            error = "OK";
            return true;
        }

        public int Present(IntPtr bgraPixels, int sourceWidth, int sourceHeight, AppSettings settings)
        {
            if (_swapChain == IntPtr.Zero || _d3dCtx == IntPtr.Zero || bgraPixels == IntPtr.Zero)
                return unchecked((int)0x80004005);

            if (_shaderActive)
            {
                if (_srcTex == IntPtr.Zero || _srcSrv == IntPtr.Zero || _rtv == IntPtr.Zero || sourceWidth != _srcW || sourceHeight != _srcH)
                    return unchecked((int)0x80004005);

                // Upload CPU DIB frame into GPU source texture
                _ctxUpdateSubresource(_d3dCtx, _srcTex, 0, IntPtr.Zero, bgraPixels, (uint)(sourceWidth * 4), 0);

                // Update post-FX constant buffer
                CbParams cb = new CbParams();
                cb.SrcW = (float)sourceWidth;
                cb.SrcH = (float)sourceHeight;
                cb.InvSrcW = 1.0f / sourceWidth;
                cb.InvSrcH = 1.0f / sourceHeight;
                if (settings != null)
                {
                    cb.UpscaleMode = (float)(int)settings.UpscaleMode;
                    cb.SharpenStrength = settings.SharpenStrength;
                    cb.GlowStrength = settings.GlowStrength;
                    cb.Brightness = settings.Brightness;
                    cb.Contrast = settings.Contrast;
                    cb.Saturation = settings.Saturation;
                }
                else
                {
                    cb.UpscaleMode = 3f;
                    cb.SharpenStrength = 0.55f;
                    cb.GlowStrength = 0.25f;
                    cb.Brightness = 1.0f;
                    cb.Contrast = 1.05f;
                    cb.Saturation = 1.10f;
                }
                float cs = ChromaticShift;
                if (cs < 0f || float.IsNaN(cs)) cs = 0f;
                else if (cs > 1f) cs = 1f;
                cb.ChromaticShift = cs;
                Marshal.StructureToPtr(cb, _cbDataPtr, false);
                _ctxUpdateSubresource(_d3dCtx, _cb, 0, IntPtr.Zero, _cbDataPtr, 0, 0);

                // Fullscreen triangle render pass into swapchain backbuffer
                _ctxOmSetRtvs(_d3dCtx, 1, _rtvArr, IntPtr.Zero);
                D3D11_VIEWPORT vp = new D3D11_VIEWPORT();
                vp.TopLeftX = 0f;
                vp.TopLeftY = 0f;
                vp.Width = (float)_scW;
                vp.Height = (float)_scH;
                vp.MinDepth = 0f;
                vp.MaxDepth = 1f;
                _ctxRsSetViewports(_d3dCtx, 1, ref vp);

                _ctxIaSetTopology(_d3dCtx, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
                _ctxVsSetShader(_d3dCtx, _vs, IntPtr.Zero, 0);
                _ctxPsSetShader(_d3dCtx, _ps, IntPtr.Zero, 0);
                _ctxPsSetSrvs(_d3dCtx, 0, 1, _srvArr);
                _ctxPsSetSamplers(_d3dCtx, 0, 2, _sampArr);
                _ctxPsSetCbs(_d3dCtx, 0, 1, _cbArr);
                _ctxDraw(_d3dCtx, 3, 0);

                return _scPresent(_swapChain, 0, 0);
            }

            // Fallback path: direct UpdateSubresource into swapchain backbuffer
            if (sourceWidth != _scW || sourceHeight != _scH)
                return unchecked((int)0x80004005);

            Guid iidTex = IID_ID3D11Texture2D;
            IntPtr backBuf;
            int hr = _scGetBuffer(_swapChain, 0, ref iidTex, out backBuf);
            if (hr < 0 || backBuf == IntPtr.Zero)
                return hr;

            try
            {
                _ctxUpdateSubresource(_d3dCtx, backBuf, 0, IntPtr.Zero, bgraPixels, (uint)(sourceWidth * 4), 0);
            }
            finally
            {
                Marshal.Release(backBuf);
            }

            return _scPresent(_swapChain, 0, 0);
        }

        public void Dispose()
        {
            try
            {
                if (_target != IntPtr.Zero && _targetSetRoot != null)
                    _targetSetRoot(_target, IntPtr.Zero);
                if (_visual != IntPtr.Zero && _visualSetContent != null)
                    _visualSetContent(_visual, IntPtr.Zero);
                if (_dcompDev != IntPtr.Zero && _dcompCommit != null)
                    _dcompCommit(_dcompDev);
            }
            catch { }

            ReleaseHlslObjects();

            SafeRelease(ref _visual);
            SafeRelease(ref _target);
            SafeRelease(ref _swapChain);
            SafeRelease(ref _dcompDev);
            SafeRelease(ref _factory2);
            SafeRelease(ref _dxgiDev);
            SafeRelease(ref _d3dCtx);
            SafeRelease(ref _d3dDev);
        }
    }
}
