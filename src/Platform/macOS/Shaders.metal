#include <metal_stdlib>
using namespace metal;

// Exact 1-to-1 Metal Shading Language port of Windows DCompPresenter.cs HLSL shader.
// Uniform buffer matches 48-byte 3x float4 layout (16-byte aligned).
struct UpscaleUniforms {
    float4 srcSize; // (SrcW, SrcH, 1/SrcW, 1/SrcH)
    float4 fx1;     // (UpscaleMode, SharpenStrength, GlowStrength, Brightness)
    float4 fx2;     // (Contrast, Saturation, ChromaticShift, 0)
};

struct VSOut {
    float4 pos [[position]];
    float2 uv;
};

vertex VSOut VSMain(uint vid [[vertex_id]]) {
    VSOut o;
    float2 uv = float2(float((vid << 1) & 2), float(vid & 2));
    o.uv = uv;
    o.pos = float4(uv * float2(2.0, -2.0) + float2(-1.0, 1.0), 0.0, 1.0);
    return o;
}

static inline float4 catmullRomWeights(float f) {
    float f2 = f * f;
    float f3 = f2 * f;
    return float4(
        -0.5 * f3 + f2 - 0.5 * f,
         1.5 * f3 - 2.5 * f2 + 1.0,
        -1.5 * f3 + 2.0 * f2 + 0.5 * f,
         0.5 * f3 - 0.5 * f2);
}

static inline float3 sampleBicubic(texture2d<float> srcTex, sampler sampPoint, float2 uv, float4 srcSize) {
    float2 tc = uv * srcSize.xy - 0.5;
    float2 basePos = floor(tc);
    float2 f = tc - basePos;
    float4 wx = catmullRomWeights(f.x);
    float4 wy = catmullRomWeights(f.y);
    float2 inv = srcSize.zw;
    float3 sum = float3(0.0);

    for (int y = -1; y <= 2; y++) {
        float3 row = float3(0.0);
        float wyVal = (y == -1) ? wy.x : ((y == 0) ? wy.y : ((y == 1) ? wy.z : wy.w));
        for (int x = -1; x <= 2; x++) {
            float wxVal = (x == -1) ? wx.x : ((x == 0) ? wx.y : ((x == 1) ? wx.z : wx.w));
            float2 p = (basePos + float2(float(x), float(y)) + 0.5) * inv;
            row += srcTex.sample(sampPoint, p, level(0.0)).rgb * wxVal;
        }
        sum += row * wyVal;
    }
    return saturate(sum);
}

static inline float3 applyCAS(texture2d<float> srcTex, sampler sampLinear, float3 c, float2 uv, float2 inv, float strength) {
    float3 n = srcTex.sample(sampLinear, uv + float2(0.0, -inv.y), level(0.0)).rgb;
    float3 s = srcTex.sample(sampLinear, uv + float2(0.0,  inv.y), level(0.0)).rgb;
    float3 e = srcTex.sample(sampLinear, uv + float2( inv.x, 0.0), level(0.0)).rgb;
    float3 w = srcTex.sample(sampLinear, uv + float2(-inv.x, 0.0), level(0.0)).rgb;

    float3 mn = min(c, min(min(n, s), min(e, w)));
    float3 mx = max(c, max(max(n, s), max(e, w)));
    float3 amp = saturate(min(mn, 1.0 - mx) / max(mx, float3(0.0001)));
    float3 weight = -0.18 * saturate(strength) * sqrt(amp);
    return saturate((c + (n + s + e + w) * weight) / (1.0 + 4.0 * weight));
}

static inline float3 sampleGlow(texture2d<float> srcTex, sampler sampLinear, float2 uv, float2 inv) {
    float2 d = inv * 2.5;
    float3 g = max(srcTex.sample(sampLinear, uv, level(0.0)).rgb - 0.16, 0.0) * 0.25;
    g += max(srcTex.sample(sampLinear, uv + float2( d.x,  0.0), level(0.0)).rgb - 0.16, 0.0) * 0.125;
    g += max(srcTex.sample(sampLinear, uv + float2(-d.x,  0.0), level(0.0)).rgb - 0.16, 0.0) * 0.125;
    g += max(srcTex.sample(sampLinear, uv + float2( 0.0,  d.y), level(0.0)).rgb - 0.16, 0.0) * 0.125;
    g += max(srcTex.sample(sampLinear, uv + float2( 0.0, -d.y), level(0.0)).rgb - 0.16, 0.0) * 0.125;
    g += max(srcTex.sample(sampLinear, uv + float2( d.x,  d.y), level(0.0)).rgb - 0.16, 0.0) * 0.0625;
    g += max(srcTex.sample(sampLinear, uv + float2(-d.x,  d.y), level(0.0)).rgb - 0.16, 0.0) * 0.0625;
    g += max(srcTex.sample(sampLinear, uv + float2( d.x, -d.y), level(0.0)).rgb - 0.16, 0.0) * 0.0625;
    g += max(srcTex.sample(sampLinear, uv + float2(-d.x, -d.y), level(0.0)).rgb - 0.16, 0.0) * 0.0625;
    return g;
}

fragment float4 PSMain(
    VSOut in [[stage_in]],
    texture2d<float> srcTex [[texture(0)]],
    sampler sampPoint [[sampler(0)]],
    sampler sampLinear [[sampler(1)]],
    constant UpscaleUniforms& u [[buffer(0)]]
) {
    int mode = int(u.fx1.x + 0.5);
    float3 c;
    if (mode == 0) {
        c = srcTex.sample(sampPoint, in.uv, level(0.0)).rgb;
    } else if (mode == 1) {
        c = srcTex.sample(sampLinear, in.uv, level(0.0)).rgb;
    } else {
        c = sampleBicubic(srcTex, sampPoint, in.uv, u.srcSize);
        if (mode >= 3 && u.fx1.y > 0.001) {
            c = applyCAS(srcTex, sampLinear, c, in.uv, u.srcSize.zw, u.fx1.y);
        }
    }

    if (u.fx1.z > 0.001) {
        c += sampleGlow(srcTex, sampLinear, in.uv, u.srcSize.zw) * (u.fx1.z * 0.90);
    }

    if (u.fx2.z > 0.001) {
        float2 delta = (in.uv - 0.5) * (u.fx2.z * 0.0035);
        float rShift = srcTex.sample(sampLinear, in.uv + delta, level(0.0)).r;
        float bShift = srcTex.sample(sampLinear, in.uv - delta, level(0.0)).b;
        float mixAmt = saturate(u.fx2.z * 0.85);
        c.r = mix(c.r, rShift, mixAmt);
        c.b = mix(c.b, bShift, mixAmt);
    }

    c *= u.fx1.w;
    c = (c - 0.5) * u.fx2.x + 0.5;
    float luma = dot(c, float3(0.2126, 0.7152, 0.0722));
    c = mix(float3(luma), c, u.fx2.y);
    return float4(saturate(c), 1.0);
}
