using System;

namespace AlchemyWallpaper.Core.Alchemy
{
    public enum AlchemyKernelKind
    {
        CombShear = 0,
        StretchShift = 1,
        LinearShift = 2,
        VortexShift = 3,
        Kaleidoscope = 4
    }

    // Fast cached-LUT feedback warp + 5-tap SWAR plus-shaped blur engine (zero per-frame allocations).
    public sealed class AlchemyWarpKernel
    {
        private int _width;
        private int _height;
        private AlchemyKernelKind _kind;
        private int _variant;
        private int[] _lut;
        private uint[] _temp;

        public AlchemyKernelKind Kind { get { return _kind; } }

        public void Configure(int width, int height, AlchemyKernelKind kind, int variant)
        {
            if (width < 16) width = 16;
            if (height < 16) height = 16;

            bool needRealloc = (_lut == null || _width != width || _height != height);
            bool needRebuild = needRealloc || _kind != kind || _variant != variant;

            if (!needRebuild) return;

            _width = width;
            _height = height;
            _kind = kind;
            _variant = variant;

            int count = width * height;
            if (needRealloc)
            {
                _lut = new int[count];
                _temp = new uint[count];
            }

            BuildLut();
        }

        private void BuildLut()
        {
            int w = _width;
            int h = _height;
            int maxX = w - 1;
            int maxY = h - 1;
            int maxIdx = w * h - 1;

            // Scale shift speeds with resolution so 540p, 1080p, and 4K have matching trail aesthetics
            float resScale = Math.Max(0.6f, Math.Min(3.0f, h / 540.0f));

            switch (_kind)
            {
                case AlchemyKernelKind.CombShear:
                    BuildCombShear(w, h, maxX, maxY, resScale);
                    break;
                case AlchemyKernelKind.StretchShift:
                    BuildStretchOrVortex(w, h, maxX, maxY, resScale, false);
                    break;
                case AlchemyKernelKind.LinearShift:
                    BuildLinearShift(w, h, maxX, maxY, resScale);
                    break;
                case AlchemyKernelKind.VortexShift:
                    BuildStretchOrVortex(w, h, maxX, maxY, resScale, true);
                    break;
                case AlchemyKernelKind.Kaleidoscope:
                default:
                    BuildKaleidoscope(w, h, maxX, maxY, resScale);
                    break;
            }

            // Final defensive clamp guarantee: every LUT entry strictly within [0, w*h - 1]
            for (int i = 0; i <= maxIdx; i++)
            {
                int v = _lut[i];
                if (v < 0) _lut[i] = 0;
                else if (v > maxIdx) _lut[i] = maxIdx;
            }
        }

        // Authentic WMP CombShear: alternating horizontal/vertical woven ribbon bands
        private void BuildCombShear(int w, int h, int maxX, int maxY, float resScale)
        {
            int band = Math.Max(8, (int)Math.Round((14 + (_variant % 3) * 6) * resScale));
            int speed = Math.Max(1, (int)Math.Round(2.0f * resScale));
            int period = band * 2;
            bool horizontal = (_variant & 1) != 0;
            bool subtleZoom = (_variant & 2) != 0;
            float cx = w * 0.5f;
            float cy = h * 0.5f;

            for (int y = 0; y < h; y++)
            {
                int rowOff = y * w;
                int ry = y % period;
                for (int x = 0; x < w; x++)
                {
                    int rx = x % period;
                    int sx = x;
                    int sy = y;

                    if (!horizontal)
                    {
                        // Classic vertical comb shear + gentle diagonal weave
                        sy = (rx <= band) ? (y - speed) : (y + speed);
                        sx = (ry <= band) ? (x - 1) : (x + 1);
                    }
                    else
                    {
                        // Classic horizontal comb shear with diagonal corner transitions
                        if (ry > band)
                        {
                            if ((w - x) >= band || rx <= (ry - band)) sx = x + speed;
                            else sy = y + speed;
                        }
                        else
                        {
                            if (x >= band || rx <= ry) sx = x - speed;
                            else sy = y + speed;
                        }
                    }

                    if (subtleZoom)
                    {
                        sx -= (int)((x - cx) * 0.008f);
                        sy -= (int)((y - cy) * 0.008f);
                    }

                    if (sx < 0) sx = 0; else if (sx > maxX) sx = maxX;
                    if (sy < 0) sy = 0; else if (sy > maxY) sy = maxY;
                    _lut[rowOff + x] = sy * w + sx;
                }
            }
        }

        // Authentic WMP StretchShift (radial tunnel zoom) and VortexShift (swirl + radial flow)
        private void BuildStretchOrVortex(int w, int h, int maxX, int maxY, float resScale, bool vortex)
        {
            float cx = w * 0.5f;
            float cy = h * 0.5f;
            if (!vortex && (_variant % 3) == 1)
            {
                cx = w * 0.48f;
                cy = h * 0.52f;
            }

            float maxR = (float)Math.Sqrt(cx * cx + cy * cy);
            if (maxR < 1f) maxR = 1f;

            // Outward expansion zoom: sampling slightly closer to center causes glowing trails to expand outward!
            float moveAmp = (vortex ? 0.045f : 0.085f) * h;
            float linearPull = (vortex ? 1.4f : 2.2f) * resScale;
            float rotSign = (_variant & 1) == 0 ? 1f : -1f;
            float rotation = vortex ? (0.042f * rotSign) : (0.014f * rotSign);
            bool sinWave = (_variant & 2) != 0;
            float sinLoops = 2.0f;

            for (int y = 0; y < h; y++)
            {
                int rowOff = y * w;
                float dy = y - cy;
                for (int x = 0; x < w; x++)
                {
                    float dx = x - cx;
                    float r = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (r < 0.5f)
                    {
                        _lut[rowOff + x] = rowOff + x;
                        continue;
                    }

                    float t = r / maxR;
                    float rSrc = r - (linearPull + moveAmp * t * t * t);
                    if (rSrc < 0f) rSrc = 0f;

                    float wAng = sinWave ? (float)Math.Sin(sinLoops * t * Math.PI) * 0.7f + 0.35f : (0.45f + 0.55f * t);
                    float ang = (float)Math.Atan2(dy, dx) + wAng * rotation;

                    int sx = (int)Math.Round(cx + Math.Cos(ang) * rSrc);
                    int sy = (int)Math.Round(cy + Math.Sin(ang) * rSrc);
                    if (sx < 0) sx = 0; else if (sx > maxX) sx = maxX;
                    if (sy < 0) sy = 0; else if (sy > maxY) sy = maxY;
                    _lut[rowOff + x] = sy * w + sx;
                }
            }
        }

        // Authentic WMP LinearShift: directional flow + sinusoidal heat-wave shimmer
        private void BuildLinearShift(int w, int h, int maxX, int maxY, float resScale)
        {
            float baseShift = Math.Max(1.2f, 2.1f * resScale);
            float dirX = (_variant & 1) == 0 ? baseShift : -baseShift;
            float dirY = (_variant & 2) == 0 ? -baseShift * 0.85f : baseShift * 0.85f;
            float waveAmp = 2.8f * resScale;
            float sinLoops = 3.0f;
            float cx = w * 0.5f;
            float cy = h * 0.5f;

            for (int y = 0; y < h; y++)
            {
                int rowOff = y * w;
                float waveX = (float)Math.Sin((y / (float)h) * sinLoops * Math.PI) * waveAmp;
                for (int x = 0; x < w; x++)
                {
                    float waveY = (float)Math.Cos((x / (float)w) * (sinLoops * 1.5f) * Math.PI) * (waveAmp * 0.65f);
                    // Gentle outward edge expansion + diagonal heat-wave drift
                    float pullX = (x - cx) * 0.010f;
                    float pullY = (y - cy) * 0.010f;

                    int sx = (int)Math.Round(x - dirX - pullX + waveX);
                    int sy = (int)Math.Round(y - dirY - pullY + waveY);

                    if (sx < 0) sx = 0; else if (sx > maxX) sx = maxX;
                    if (sy < 0) sy = 0; else if (sy > maxY) sy = maxY;
                    _lut[rowOff + x] = sy * w + sx;
                }
            }
        }

        // Authentic 4-way symmetry Kaleidoscope + gentle radial & comb shimmer
        private void BuildKaleidoscope(int w, int h, int maxX, int maxY, float resScale)
        {
            float cx = w * 0.5f;
            float cy = h * 0.5f;
            float maxR = (float)Math.Sqrt(cx * cx + cy * cy);
            if (maxR < 1f) maxR = 1f;
            int band = Math.Max(8, (int)Math.Round(16.0f * resScale));
            int speed = Math.Max(1, (int)Math.Round(1.5f * resScale));
            float rot = 0.022f * ((_variant & 1) == 0 ? 1f : -1f);

            for (int y = 0; y < h; y++)
            {
                int rowOff = y * w;
                // Mirror into symmetric radial space, then apply gentle swirl + comb warp
                float dy = y - cy;
                for (int x = 0; x < w; x++)
                {
                    float dx = x - cx;
                    float r = (float)Math.Sqrt(dx * dx + dy * dy);
                    float t = r / maxR;

                    // Subtle swirl & outward bloom
                    float rSrc = r - (1.6f * resScale + 0.04f * h * t * t);
                    if (rSrc < 0f) rSrc = 0f;
                    float ang = (float)Math.Atan2(dy, dx) + rot * (float)Math.Sin(t * Math.PI * 2.0);

                    int sx = (int)Math.Round(cx + Math.Cos(ang) * rSrc);
                    int sy = (int)Math.Round(cy + Math.Sin(ang) * rSrc);

                    // Subtle comb weave in outer field
                    if (((x / band) & 1) == 0) sy -= speed;
                    else sy += speed;

                    // Average with identity for silky kaleidoscope persistence
                    sx = (sx * 3 + x) >> 2;
                    sy = (sy * 3 + y) >> 2;

                    if (sx < 0) sx = 0; else if (sx > maxX) sx = maxX;
                    if (sy < 0) sy = 0; else if (sy > maxY) sy = maxY;
                    _lut[rowOff + x] = sy * w + sx;
                }
            }
        }

        // Executes LUT gather + 5-tap SWAR velvety blur + gentle persistence decay.
        // Always leaves 0xFF opaque alpha on every pixel.
        public unsafe void ApplyFeedback(uint[] src, uint[] dst, int width, int height, int decay256)
        {
            if (_lut == null || _temp == null || width != _width || height != _height) return;
            int count = width * height;
            if (src.Length < count || dst.Length < count) return;

            if (decay256 < 200) decay256 = 200;
            else if (decay256 > 255) decay256 = 255;
            uint decayU = (uint)decay256;

            fixed (uint* pSrc = src)
            fixed (uint* pTmp = _temp)
            fixed (uint* pDst = dst)
            fixed (int* pLut = _lut)
            {
                // Pass 1: Fast LUT gather
                for (int i = 0; i < count; i++)
                {
                    pTmp[i] = pSrc[pLut[i]];
                }

                // Clear top & bottom border rows to opaque black so trails drain off edges cleanly
                int lastRow = (height - 1) * width;
                for (int x = 0; x < width; x++)
                {
                    pDst[x] = 0xFF000000u;
                    pDst[lastRow + x] = 0xFF000000u;
                }

                // Pass 2: 5-tap plus-shaped SWAR blur + gentle persistence decay
                // Pack RB = px & 0x00FF00FFu, G = px & 0x0000FF00u
                for (int y = 1; y < height - 1; y++)
                {
                    int row = y * width;
                    pDst[row] = 0xFF000000u;
                    pDst[row + width - 1] = 0xFF000000u;

                    uint* rCur = pTmp + row;
                    uint* rUp = rCur - width;
                    uint* rDn = rCur + width;
                    uint* rOut = pDst + row;

                    for (int x = 1; x < width - 1; x++)
                    {
                        uint u = rUp[x];
                        uint d = rDn[x];
                        uint l = rCur[x - 1];
                        uint r = rCur[x + 1];
                        uint c = rCur[x];

                        uint sumRB = (u & 0x00FF00FFu) + (d & 0x00FF00FFu) + (l & 0x00FF00FFu) + (r & 0x00FF00FFu);
                        uint sumG = (u & 0x0000FF00u) + (d & 0x0000FF00u) + (l & 0x0000FF00u) + (r & 0x0000FF00u);

                        uint mRB = (sumRB >> 2) & 0x00FF00FFu;
                        uint mG = (sumG >> 2) & 0x0000FF00u;

                        // Weight: 5/8 neighbor mean + 3/8 center for silky yet crisp glowing trails
                        uint bRB = ((mRB * 5u + (c & 0x00FF00FFu) * 3u) >> 3) & 0x00FF00FFu;
                        uint bG = ((mG * 5u + (c & 0x0000FF00u) * 3u) >> 3) & 0x0000FF00u;

                        // Gentle multiplicative decay (prevents whiteout & leaves pure deep obsidian blacks)
                        uint outR = (((bRB >> 16) & 0xFFu) * decayU) >> 8;
                        uint outG = (((bG >> 8) & 0xFFu) * decayU) >> 8;
                        uint outB = ((bRB & 0xFFu) * decayU) >> 8;

                        // Subtle dark-floor snap (-1 when very dim) eliminates ghostly gray banding
                        if (outR > 0u && outR < 4u) outR--;
                        if (outG > 0u && outG < 4u) outG--;
                        if (outB > 0u && outB < 4u) outB--;

                        rOut[x] = 0xFF000000u | (outR << 16) | (outG << 8) | outB;
                    }
                }
            }
        }
    }
}
