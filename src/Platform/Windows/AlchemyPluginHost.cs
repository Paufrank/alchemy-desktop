using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using AlchemyWallpaper.Core;

namespace AlchemyWallpaper.Platform.Windows
{
    internal sealed class AlchemyPluginHost : IVisualizerBackend
    {
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int AimpPluginGetHeaderDelegate(out IntPtr plugin);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int QueryInterfaceDelegate(IntPtr self, IntPtr riid, out IntPtr ppv);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate uint AddRefReleaseDelegate(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CoreCreateObjectDelegate(IntPtr self, IntPtr iid, out IntPtr obj);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CoreGetPathDelegate(IntPtr self, int pathId, out IntPtr str);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CoreRegisterExtDelegate(IntPtr self, IntPtr serviceIid, IntPtr ext);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CoreRegisterSvcDelegate(IntPtr self, IntPtr svc);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CoreUnregisterExtDelegate(IntPtr self, IntPtr ext);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int PluginInitDelegate(IntPtr self, IntPtr core);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int PluginFinalizeDelegate(IntPtr self);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int VizInitializeDelegate(IntPtr self, int width, int height);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void VizFinalizeDelegate(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void VizDrawDelegate(IntPtr self, IntPtr hdc, IntPtr data);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void VizResizeDelegate(IntPtr self, int width, int height);

        private IntPtr _hModule;
        private IntPtr _pluginPtr;
        private IntPtr _vizPtr;
        private IntPtr _coreObjPtr;
        private IntPtr _coreVtablePtr;
        private IntPtr _visualDataBuf;

        private Delegate[] _coreDelegates;
        private PluginFinalizeDelegate _pluginFinalize;
        private AddRefReleaseDelegate _pluginRelease;
        private VizInitializeDelegate _vizInit;
        private VizFinalizeDelegate _vizFinalize;
        private VizDrawDelegate _vizDraw;
        private VizResizeDelegate _vizResize;

        private int _width;
        private int _height;

        public int Width { get { return _width; } }
        public int Height { get { return _height; } }

        public static string ExtractEmbeddedDll()
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AlchemyWallpaper");
            Directory.CreateDirectory(dir);
            string dllPath = Path.Combine(dir, "aimp_alchemy.dll");

            using (Stream res = Assembly.GetExecutingAssembly().GetManifestResourceStream("aimp_alchemy.dll"))
            {
                if (res == null)
                {
                    string local = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "aimp_alchemy.dll");
                    if (File.Exists(local)) return local;
                    throw new FileNotFoundException("Embedded aimp_alchemy.dll resource not found.");
                }

                byte[] expected;
                using (MemoryStream ms = new MemoryStream())
                {
                    res.CopyTo(ms);
                    expected = ms.ToArray();
                }

                bool needWrite = !File.Exists(dllPath) || new FileInfo(dllPath).Length != expected.Length;
                if (!needWrite)
                {
                    using (SHA256 sha = SHA256.Create())
                    {
                        byte[] h1 = sha.ComputeHash(expected);
                        byte[] h2 = sha.ComputeHash(File.ReadAllBytes(dllPath));
                        for (int i = 0; i < h1.Length; i++)
                        {
                            if (h1[i] != h2[i]) { needWrite = true; break; }
                        }
                    }
                }

                if (needWrite)
                {
                    try
                    {
                        File.WriteAllBytes(dllPath, expected);
                    }
                    catch
                    {
                        dllPath = Path.Combine(dir, "aimp_alchemy_" + Process.GetCurrentProcess().Id + ".dll");
                        File.WriteAllBytes(dllPath, expected);
                    }
                }
            }
            return dllPath;
        }

        public AlchemyPluginHost(string dllPath, int width, int height)
        {
            _width = Math.Max(64, Math.Min(3840, width));
            _height = Math.Max(64, Math.Min(2160, height));

            _hModule = Native.LoadLibrary(dllPath);
            if (_hModule == IntPtr.Zero)
                throw new InvalidOperationException("Failed to load aimp_alchemy.dll, Win32 error=" + Marshal.GetLastWin32Error());

            IntPtr proc = Native.GetProcAddress(_hModule, "AIMPPluginGetHeader");
            if (proc == IntPtr.Zero)
                throw new InvalidOperationException("AIMPPluginGetHeader export not found.");

            AimpPluginGetHeaderDelegate getHeader = (AimpPluginGetHeaderDelegate)Marshal.GetDelegateForFunctionPointer(proc, typeof(AimpPluginGetHeaderDelegate));
            int hr = getHeader(out _pluginPtr);
            if (hr != 0 || _pluginPtr == IntPtr.Zero)
                throw new InvalidOperationException("AIMPPluginGetHeader failed: 0x" + hr.ToString("X8"));

            BuildMockCore();

            IntPtr pvt = Marshal.ReadIntPtr(_pluginPtr);
            _pluginRelease = GetVtableDelegate<AddRefReleaseDelegate>(pvt, 2);
            PluginInitDelegate pluginInit = GetVtableDelegate<PluginInitDelegate>(pvt, 5);
            _pluginFinalize = GetVtableDelegate<PluginFinalizeDelegate>(pvt, 6);

            hr = pluginInit(_pluginPtr, _coreObjPtr);
            if (hr != 0 || _vizPtr == IntPtr.Zero)
                throw new InvalidOperationException("CAIMPAlchemyPlugin::Initialize failed: 0x" + hr.ToString("X8"));

            IntPtr vvt = Marshal.ReadIntPtr(_vizPtr);
            _vizInit = GetVtableDelegate<VizInitializeDelegate>(vvt, 6);
            _vizFinalize = GetVtableDelegate<VizFinalizeDelegate>(vvt, 7);
            _vizDraw = GetVtableDelegate<VizDrawDelegate>(vvt, 9);
            _vizResize = GetVtableDelegate<VizResizeDelegate>(vvt, 10);

            _visualDataBuf = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(AimpVisualData)));
            hr = _vizInit(_vizPtr, _width, _height);
            if (hr != 0)
                throw new InvalidOperationException("CAIMPAlchemyVisualization::Initialize failed: 0x" + hr.ToString("X8"));
        }

        private void BuildMockCore()
        {
            QueryInterfaceDelegate qi = delegate(IntPtr self, IntPtr riid, out IntPtr ppv)
            {
                ppv = IntPtr.Zero;
                return unchecked((int)0x80004002); // E_NOINTERFACE
            };
            AddRefReleaseDelegate addRef = delegate(IntPtr self) { return 2; };
            AddRefReleaseDelegate release = delegate(IntPtr self) { return 1; };
            CoreCreateObjectDelegate createObj = delegate(IntPtr self, IntPtr iid, out IntPtr obj)
            {
                obj = IntPtr.Zero;
                return unchecked((int)0x80004001); // E_NOTIMPL
            };
            CoreGetPathDelegate getPath = delegate(IntPtr self, int pid, out IntPtr s)
            {
                s = IntPtr.Zero;
                return unchecked((int)0x80004001);
            };
            CoreRegisterExtDelegate regExt = delegate(IntPtr self, IntPtr svcIid, IntPtr ext)
            {
                _vizPtr = ext;
                return 0;
            };
            CoreRegisterSvcDelegate regSvc = delegate(IntPtr self, IntPtr svc) { return 0; };
            CoreUnregisterExtDelegate unregExt = delegate(IntPtr self, IntPtr ext) { return 0; };

            _coreDelegates = new Delegate[] { qi, addRef, release, createObj, getPath, regExt, regSvc, unregExt };
            int ptrSize = IntPtr.Size;
            _coreVtablePtr = Marshal.AllocHGlobal(_coreDelegates.Length * ptrSize);
            for (int i = 0; i < _coreDelegates.Length; i++)
            {
                Marshal.WriteIntPtr(_coreVtablePtr, i * ptrSize, Marshal.GetFunctionPointerForDelegate(_coreDelegates[i]));
            }
            _coreObjPtr = Marshal.AllocHGlobal(ptrSize);
            Marshal.WriteIntPtr(_coreObjPtr, _coreVtablePtr);
        }

        private static T GetVtableDelegate<T>(IntPtr vtable, int slot) where T : class
        {
            IntPtr fn = Marshal.ReadIntPtr(vtable, slot * IntPtr.Size);
            return Marshal.GetDelegateForFunctionPointer(fn, typeof(T)) as T;
        }

        public void Resize(int width, int height)
        {
            int w = Math.Max(64, Math.Min(3840, width));
            int h = Math.Max(64, Math.Min(2160, height));
            if (w == _width && h == _height) return;
            _width = w;
            _height = h;
            if (_vizResize != null && _vizPtr != IntPtr.Zero)
                _vizResize(_vizPtr, _width, _height);
        }

        public void Draw(IntPtr hdc, ref AimpVisualData data)
        {
            if (_vizDraw == null || _vizPtr == IntPtr.Zero || _visualDataBuf == IntPtr.Zero) return;
            Marshal.StructureToPtr(data, _visualDataBuf, false);
            _vizDraw(_vizPtr, hdc, _visualDataBuf);
        }

        public void Dispose()
        {
            try
            {
                if (_vizFinalize != null && _vizPtr != IntPtr.Zero) _vizFinalize(_vizPtr);
            }
            catch { }
            try
            {
                if (_pluginFinalize != null && _pluginPtr != IntPtr.Zero) _pluginFinalize(_pluginPtr);
            }
            catch { }
            try
            {
                if (_pluginRelease != null && _pluginPtr != IntPtr.Zero) _pluginRelease(_pluginPtr);
            }
            catch { }

            _vizPtr = IntPtr.Zero;
            _pluginPtr = IntPtr.Zero;

            if (_visualDataBuf != IntPtr.Zero) { Marshal.FreeHGlobal(_visualDataBuf); _visualDataBuf = IntPtr.Zero; }
            if (_coreObjPtr != IntPtr.Zero) { Marshal.FreeHGlobal(_coreObjPtr); _coreObjPtr = IntPtr.Zero; }
            if (_coreVtablePtr != IntPtr.Zero) { Marshal.FreeHGlobal(_coreVtablePtr); _coreVtablePtr = IntPtr.Zero; }
            if (_hModule != IntPtr.Zero) { Native.FreeLibrary(_hModule); _hModule = IntPtr.Zero; }
        }
    }
}
