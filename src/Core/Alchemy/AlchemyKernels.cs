using System;

namespace AlchemyWallpaper.Core.Alchemy
{
    public enum AlchemyKernelKind
    {
        CombShear = 0,
        LinearShift = 1,
        StretchShift = 2,
        ShiftOScope = 3
    }

    public struct WarpKernelParams
    {
        public AlchemyKernelKind Kind;

        // CombShear
        public int Band;
        public int Speed;
        public bool Vertical;

        // LinearShift
        public int XShift;
        public int YShift;
        public bool Falloff;
        public int FallDir;
        public float FallPctX;
        public float FallPctY;
        public int LinearSinShake; // 0=off, 1=x+=sin(y), 2=y+=sin(x)
        public int LinearSinLoops;

        // StretchShift
        public float PolePctX;
        public float PolePctY;
        public float MovePct;
        public float Rotation;
        public bool StretchSinShake;
        public int StretchSinLoops;

        // ShiftOScope
        public int ReflectionMode; // 0=4-quadrant, 1=4-triangle, 2=circular disk, 3=tiled circle, 4=checkerboard
        public int SubWarpMode;    // 0=Spin, 1=StretchShift, 2=LinearShift, 3=CombShear
        public float SpinFactor;
        public int TileCount;
        public int CheckerGrid;

        // Optional 2-kernel chaining (20% in Random mode when chainable)
        public bool ChainEnabled;
        public AlchemyKernelKind ChainKind;
        public int ChainBand;
        public int ChainSpeed;
        public bool ChainVertical;
        public int ChainXShift;
        public int ChainYShift;
        public float ChainMovePct;
        public float ChainRotation;

        public string DisplayName
        {
            get
            {
                switch (Kind)
                {
                    case AlchemyKernelKind.CombShear: return "Comb Shear";
                    case AlchemyKernelKind.LinearShift: return "Linear Shift";
                    case AlchemyKernelKind.StretchShift: return "Stretch Shift";
                    case AlchemyKernelKind.ShiftOScope: return "Shift O' Scope";
                    default: return "Shift";
                }
            }
        }

        public static WarpKernelParams CreateRandom(Random rng, AlchemyKernelKind forcedKind, bool allowForce)
        {
            WarpKernelParams p = new WarpKernelParams();
            if (allowForce)
            {
                p.Kind = forcedKind;
            }
            else
            {
                // Authentic weighted pool: ShiftOScope 40%, StretchShift 20%, LinearShift 20%, CombShear 20%
                int r = rng.Next(100);
                if (r < 40) p.Kind = AlchemyKernelKind.ShiftOScope;
                else if (r < 60) p.Kind = AlchemyKernelKind.StretchShift;
                else if (r < 80) p.Kind = AlchemyKernelKind.LinearShift;
                else p.Kind = AlchemyKernelKind.CombShear;
            }

            // CombShear parameters
            p.Band = 10 + rng.Next(26);
            p.Speed = 1 + rng.Next(3);
            p.Vertical = rng.Next(100) < 40;

            // LinearShift parameters
            p.XShift = rng.Next(7) - 3;
            p.YShift = rng.Next(7) - 3;
            if (p.XShift == 0 && p.YShift == 0) p.YShift = rng.Next(2) == 0 ? -2 : 2;
            p.Falloff = rng.Next(3) != 0;
            p.FallDir = rng.Next(8);
            p.FallPctX = 0.012f + (float)rng.NextDouble() * 0.055f;
            p.FallPctY = 0.012f + (float)rng.NextDouble() * 0.055f;
            p.LinearSinShake = rng.Next(3);
            p.LinearSinLoops = 2 + rng.Next(8);

            // StretchShift parameters
            bool centered = rng.Next(100) < 55;
            p.PolePctX = centered ? 0.5f : (0.20f + (float)rng.NextDouble() * 0.60f);
            p.PolePctY = centered ? 0.5f : (0.20f + (float)rng.NextDouble() * 0.60f);
            p.MovePct = 0.06f + (float)rng.NextDouble() * 0.16f;
            p.StretchSinShake = rng.Next(2) == 0;
            float maxRot = p.StretchSinShake ? 0.16f : 0.09f;
            p.Rotation = ((float)rng.NextDouble() * 2f - 1f) * maxRot;
            if (Math.Abs(p.Rotation) < 0.015f) p.Rotation = (p.Rotation >= 0f ? 0.025f : -0.025f);
            p.StretchSinLoops = 1 + rng.Next(7);

            // ShiftOScope parameters
            int rmRoll = rng.Next(100);
            if (rmRoll < 38) p.ReflectionMode = 0;       // 4-Quadrant mirror (iconic)
            else if (rmRoll < 65) p.ReflectionMode = 1;  // 4-Triangle diagonal kaleidoscope
            else if (rmRoll < 86) p.ReflectionMode = 2;  // Circular disk mirror
            else if (rmRoll < 95) p.ReflectionMode = 3;  // Center circle + tiled mosaic
            else p.ReflectionMode = 4;                   // Checkerboard sub-warp

            p.SubWarpMode = rng.Next(4);
            p.SpinFactor = ((float)rng.NextDouble() * 2f - 1f) * 0.065f;
            if (Math.Abs(p.SpinFactor) < 0.018f) p.SpinFactor = (p.SpinFactor >= 0f ? 0.028f : -0.028f);
            p.TileCount = 4 + rng.Next(7);
            p.CheckerGrid = 18 + rng.Next(26);

            // 20% 2-kernel chaining when chainable (not ShiftOScope)
            if (p.Kind != AlchemyKernelKind.ShiftOScope && rng.Next(100) < 20)
            {
                p.ChainEnabled = true;
                int cRoll = rng.Next(3);
                p.ChainKind = (AlchemyKernelKind)cRoll;
                if (p.ChainKind == p.Kind)
                    p.ChainKind = (AlchemyKernelKind)((cRoll + 1) % 3);
                p.ChainBand = 12 + rng.Next(20);
                p.ChainSpeed = 1 + rng.Next(2);
                p.ChainVertical = rng.Next(2) == 0;
                p.ChainXShift = rng.Next(5) - 2;
                p.ChainYShift = rng.Next(5) - 2;
                if (p.ChainXShift == 0 && p.ChainYShift == 0) p.ChainXShift = 1;
                p.ChainMovePct = 0.05f + (float)rng.NextDouble() * 0.12f;
                p.ChainRotation = ((float)rng.NextDouble() * 2f - 1f) * 0.06f;
            }

            return p;
        }
    }

    // Authentic WMP Alchemy Shift engine: exact cached LUT gather + smooth morphing + 5-tap SWAR (3*m + c) >> 2 blur.
    public sealed class AlchemyWarpKernel
    {
        private const int MorphTicks = 20;

        private int _width;
        private int _height;
        private WarpKernelParams _params;
        private int[] _lut;
        private int[] _prevLut;
        private int[] _morphLut;
        private uint[] _temp;
        private int _morphStep;
        private bool _morphActive;
        private int _feedbackTick;

        public WarpKernelParams CurrentParams { get { return _params; } }

        public void EnsureSize(int width, int height)
        {
            if (width < 16) width = 16;
            if (height < 16) height = 16;
            if (_lut != null && _width == width && _height == height) return;

            _width = width;
            _height = height;
            int count = width * height;
            _lut = new int[count];
            _prevLut = new int[count];
            _morphLut = new int[count];
            _temp = new uint[count];
            _morphActive = false;
            _morphStep = 0;

            BuildLut(_lut, _params);
        }

        public void SetKernel(int width, int height, WarpKernelParams nextParams, bool smoothMorph)
        {
            if (width < 16) width = 16;
            if (height < 16) height = 16;

            bool resized = (_lut == null || _width != width || _height != height);
            if (resized)
            {
                _width = width;
                _height = height;
                int count = width * height;
                _lut = new int[count];
                _prevLut = new int[count];
                _morphLut = new int[count];
                _temp = new uint[count];
                smoothMorph = false;
            }

            if (smoothMorph)
            {
                // Preserve current active warp as morph starting point
                int[] srcCurrent = _morphActive ? _morphLut : _lut;
                Array.Copy(srcCurrent, _prevLut, _width * _height);
                _params = nextParams;
                BuildLut(_lut, _params);
                _morphStep = 0;
                _morphActive = true;
            }
            else
            {
                _params = nextParams;
                BuildLut(_lut, _params);
                _morphActive = false;
                _morphStep = 0;
            }
        }

        private void BuildLut(int[] targetLut, WarpKernelParams p)
        {
            int w = _width;
            int h = _height;
            int maxIdx = w * h - 1;
            float resScale = Math.Max(0.65f, Math.Min(3.0f, h / 540.0f));

            for (int y = 0; y < h; y++)
            {
                int rowOff = y * w;
                for (int x = 0; x < w; x++)
                {
                    int sx = x;
                    int sy = y;
                    bool identityFallback = EvaluateKernel(p, w, h, resScale, ref sx, ref sy);

                    if (p.ChainEnabled && p.Kind != AlchemyKernelKind.ShiftOScope)
                    {
                        int cx = sx;
                        int cy = sy;
                        if (cx < 0) cx = 0; else if (cx >= w) cx = w - 1;
                        if (cy < 0) cy = 0; else if (cy >= h) cy = h - 1;
                        EvaluateChainKernel(p, w, h, resScale, ref cx, ref cy);
                        // Authentic WMP kernel chaining: average chained coordinate with identity
                        sx = (cx + x) >> 1;
                        sy = (cy + y) >> 1;
                    }

                    if (sx < 0 || sx >= w || sy < 0 || sy >= h)
                    {
                        if (identityFallback)
                        {
                            if (sx < 0 || sx >= w) sx = x;
                            if (sy < 0 || sy >= h) sy = y;
                        }
                        else
                        {
                            // Sample (0, 0) black border so drifting trails pull in pure black cleanly
                            sx = 0;
                            sy = 0;
                        }
                    }

                    int idx = sy * w + sx;
                    if (idx < 0) idx = 0;
                    else if (idx > maxIdx) idx = maxIdx;
                    targetLut[rowOff + x] = idx;
                }
            }
        }

        // Returns true if out-of-bounds should fall back to identity (CombShear), false for black border (0,0).
        private static bool EvaluateKernel(WarpKernelParams p, int w, int h, float resScale, ref int x, ref int y)
        {
            switch (p.Kind)
            {
                case AlchemyKernelKind.CombShear:
                    EvalCombShear(p.Band, p.Speed, p.Vertical, w, resScale, ref x, ref y);
                    return true;
                case AlchemyKernelKind.LinearShift:
                    EvalLinearShift(p, w, h, resScale, ref x, ref y);
                    return false;
                case AlchemyKernelKind.StretchShift:
                    EvalStretchShift(p.PolePctX, p.PolePctY, p.MovePct, p.Rotation, p.StretchSinShake, p.StretchSinLoops, w, h, ref x, ref y);
                    return false;
                case AlchemyKernelKind.ShiftOScope:
                default:
                    EvalShiftOScope(p, w, h, resScale, ref x, ref y);
                    return false;
            }
        }

        private static void EvaluateChainKernel(WarpKernelParams p, int w, int h, float resScale, ref int x, ref int y)
        {
            switch (p.ChainKind)
            {
                case AlchemyKernelKind.CombShear:
                    EvalCombShear(p.ChainBand, p.ChainSpeed, p.ChainVertical, w, resScale, ref x, ref y);
                    break;
                case AlchemyKernelKind.LinearShift:
                    x += (int)Math.Round(p.ChainXShift * resScale);
                    y += (int)Math.Round(p.ChainYShift * resScale);
                    break;
                case AlchemyKernelKind.StretchShift:
                    EvalStretchShift(0.5f, 0.5f, p.ChainMovePct, p.ChainRotation, false, 1, w, h, ref x, ref y);
                    break;
            }
        }

        // Authentic WMP CombShear (kernels.ts:52-79): pure vertical or horizontal silky ribbons — NO checkerboard!
        private static void EvalCombShear(int bandBase, int speedBase, bool vertical, int w, float resScale, ref int x, ref int y)
        {
            int b = Math.Max(6, (int)Math.Round(bandBase * resScale));
            int s = Math.Max(1, (int)Math.Round(speedBase * resScale));
            int p = b * 2;
            int rx = x % p;
            int ry = y % p;

            if (vertical)
            {
                // Pure vertical alternating shear bands — never touch x!
                y = (rx <= b) ? (y - s) : (y + s);
            }
            else
            {
                // Authentic horizontal CombShear with diagonal corner drains
                if (ry > b)
                {
                    if ((w - x) >= b || rx <= (ry - b)) x += s;
                    else y += s;
                }
                else
                {
                    if (x >= b || rx <= ry) x -= s;
                    else y += s;
                }
            }
        }

        // Authentic WMP LinearShift (kernels.ts:82-168): drift / 8-dir falloff + optional sinusoidal heat-wave.
        private static void EvalLinearShift(WarpKernelParams p, int w, int h, float resScale, ref int x, ref int y)
        {
            int sx = (int)Math.Round(p.XShift * resScale);
            int sy = (int)Math.Round(p.YShift * resScale);

            if (!p.Falloff)
            {
                x += sx;
                y += sy;
            }
            else
            {
                float fx = 1.0f + p.FallPctX;
                float fy = 1.0f + p.FallPctY;
                int nx = x;
                int ny = y;
                switch (p.FallDir & 7)
                {
                    case 0: nx = (int)(x * fx); ny = (int)(y * fy); break;
                    case 1: nx = w - (int)((w - x) * fx); ny = (int)(y * fy); break;
                    case 2: nx = (int)(x * fx); ny = h - (int)((h - y) * fy); break;
                    case 3: nx = w - (int)((w - x) * fx); ny = h - (int)((h - y) * fy); break;
                    case 4: nx = (int)((x - w * 0.5f) * fx + w * 0.5f); ny = y + sy; break;
                    case 5: nx = x + sx; ny = (int)((y - h * 0.5f) * fy + h * 0.5f); break;
                    case 6: nx = (int)((x - w * 0.5f) * fx + w * 0.5f); ny = (int)((y - h * 0.5f) * fy + h * 0.5f); break;
                    default: nx = (int)((x - w * 0.5f) / fx + w * 0.5f); ny = (int)((y - h * 0.5f) / fy + h * 0.5f); break;
                }
                x = nx;
                y = ny;
            }

            if (p.LinearSinShake == 1 && sy != 0)
            {
                x += (int)Math.Round(Math.Sin((y / (double)h) * p.LinearSinLoops * Math.PI) * (3.0 * sy));
            }
            else if (p.LinearSinShake == 2 && sx != 0)
            {
                y += (int)Math.Round(Math.Sin((x / (double)w) * p.LinearSinLoops * Math.PI) * (3.0 * sx));
            }
        }

        // Authentic WMP StretchShift (kernels.ts:171-260): PURE cubic rSrc = r - amp * t^3 (lush central bloom!).
        private static void EvalStretchShift(float polePctX, float polePctY, float movePct, float rotation, bool sinShake, int sinLoops, int w, int h, ref int x, ref int y)
        {
            float cx = w * polePctX;
            float cy = h * polePctY;

            // Max distance from pole to the 4 corners
            float d0 = (float)Math.Sqrt(cx * cx + cy * cy);
            float d1 = (float)Math.Sqrt((w - cx) * (w - cx) + cy * cy);
            float d2 = (float)Math.Sqrt(cx * cx + (h - cy) * (h - cy));
            float d3 = (float)Math.Sqrt((w - cx) * (w - cx) + (h - cy) * (h - cy));
            float maxR = Math.Max(Math.Max(d0, d1), Math.Max(d2, d3));
            if (maxR < 1f) maxR = 1f;

            float dx = x - cx;
            float dy = y - cy;
            float r = (float)Math.Sqrt(dx * dx + dy * dy);
            if (r < 0.001f) return;

            float t = r / maxR;
            float amp = h * movePct;
            // Pure cubic pull: zero shift at center so glowing light blooms softly outward!
            float rSrc = r - amp * t * t * t;
            if (rSrc < 0f) rSrc = 0f;

            float wAng = sinShake ? (float)Math.Sin(sinLoops * t * Math.PI) : t;
            float aSrc = (float)Math.Atan2(dy, dx) + wAng * rotation;

            x = (int)Math.Round(Math.Cos(aSrc) * rSrc + cx);
            y = (int)Math.Round(Math.Sin(aSrc) * rSrc + cy);
        }

        // Authentic WMP ShiftOScope (kernels.ts:263-449): 5 true kaleidoscope mirror modes wrapping sub-warps!
        private static void EvalShiftOScope(WarpKernelParams p, int w, int h, float resScale, ref int x, ref int y)
        {
            int mx = w >> 1;
            int my = h >> 1;

            switch (p.ReflectionMode)
            {
                case 0: // 4-Quadrant Mirror (iconic ref_v2_authentic_dll.png look!)
                {
                    bool inLeft = (x <= mx);
                    if (!inLeft) x = w - 1 - x;
                    if (y > my)
                    {
                        y = h - 1 - y;
                    }
                    else if (inLeft)
                    {
                        EvalScopeSubWarp(p, w, h, resScale, ref x, ref y);
                    }
                    break;
                }
                case 1: // 4-Triangle Diagonal Kaleidoscope
                {
                    long wy = (long)w * y;
                    long hx = (long)h * x;
                    long hInvX = (long)h * (w - x);
                    bool aboveMain = wy < hx;
                    bool aboveAnti = wy < hInvX;

                    if (aboveMain && aboveAnti)
                    {
                        // Top triangle -> mirror into left triangle via aspect-scaled transpose
                        int tx = (int)((long)y * w / Math.Max(1, h));
                        int ty = (int)((long)x * h / Math.Max(1, w));
                        x = tx;
                        y = ty;
                    }
                    else if (!aboveMain && !aboveAnti)
                    {
                        // Bottom triangle -> mirror vertically into top then left
                        int my2 = h - 1 - y;
                        int tx = (int)((long)my2 * w / Math.Max(1, h));
                        int ty = (int)((long)x * h / Math.Max(1, w));
                        x = tx;
                        y = ty;
                    }
                    else if (aboveMain && !aboveAnti)
                    {
                        // Right triangle -> mirror horizontally into left triangle
                        x = w - 1 - x;
                    }
                    else
                    {
                        // Left triangle -> run sub-warp!
                        EvalScopeSubWarp(p, w, h, resScale, ref x, ref y);
                    }
                    break;
                }
                case 2: // Circular Disk Mirror
                {
                    float dx = x - mx;
                    float dy = y - my;
                    float r = (float)Math.Sqrt(dx * dx + dy * dy);
                    float diskR = (float)Math.Sqrt(mx * mx + my * my) * 0.56f;
                    if (r >= diskR && r > 0.001f)
                    {
                        // Radial mirror reflection outside the disk
                        float rSrc = 2f * diskR - r;
                        if (rSrc < 0f) rSrc = -rSrc;
                        float scale = rSrc / r;
                        x = (int)Math.Round(mx + dx * scale);
                        y = (int)Math.Round(my + dy * scale);
                    }
                    else
                    {
                        // Inside disk: 4-quadrant mirror + sub-warp
                        bool inLeft = (x <= mx);
                        if (!inLeft) x = w - 1 - x;
                        if (y > my) y = h - 1 - y;
                        else if (inLeft) EvalScopeSubWarp(p, w, h, resScale, ref x, ref y);
                    }
                    break;
                }
                case 3: // Center Circle + Tiled Mosaic
                {
                    float dx = x - mx;
                    float dy = y - my;
                    float r = (float)Math.Sqrt(dx * dx + dy * dy);
                    float centerR = Math.Min(mx, my) * 0.58f;
                    if (r <= centerR)
                    {
                        EvalScopeSubWarp(p, w, h, resScale, ref x, ref y);
                    }
                    else
                    {
                        int n = Math.Max(4, p.TileCount);
                        int tileW = Math.Max(16, w / n);
                        int tileH = Math.Max(16, h / n);
                        float u = (x % tileW) / (float)tileW;
                        float v = (y % tileH) / (float)tileH;
                        x = (int)(mx - centerR + u * (2f * centerR));
                        y = (int)(my - centerR + v * (2f * centerR));
                    }
                    break;
                }
                default: // Mode 4: Checkerboard Subwarp
                {
                    int g = Math.Max(12, (int)Math.Round(p.CheckerGrid * resScale));
                    if ((((x / g) & 1) == 0) && (((y / g) & 1) == 0))
                    {
                        EvalScopeSubWarp(p, w, h, resScale, ref x, ref y);
                    }
                    break;
                }
            }
        }

        private static void EvalScopeSubWarp(WarpKernelParams p, int w, int h, float resScale, ref int x, ref int y)
        {
            switch (p.SubWarpMode & 3)
            {
                case 0: // Pure Spin around center
                {
                    float cx = w * 0.5f;
                    float cy = h * 0.5f;
                    float dx = x - cx;
                    float dy = y - cy;
                    float r = (float)Math.Sqrt(dx * dx + dy * dy);
                    float a = (float)Math.Atan2(dy, dx) + p.SpinFactor;
                    float rSrc = r * 0.992f;
                    x = (int)Math.Round(cx + Math.Cos(a) * rSrc);
                    y = (int)Math.Round(cy + Math.Sin(a) * rSrc);
                    break;
                }
                case 1:
                    EvalStretchShift(0.5f, 0.5f, p.MovePct * 0.85f, p.Rotation, p.StretchSinShake, p.StretchSinLoops, w, h, ref x, ref y);
                    break;
                case 2:
                    EvalLinearShift(p, w, h, resScale, ref x, ref y);
                    break;
                default:
                    EvalCombShear(p.Band, p.Speed, p.Vertical, w, resScale, ref x, ref y);
                    break;
            }
        }

        // Executes LUT gather (with optional smooth warp morphing) + exact WMP 5-tap SWAR (3*m + c) >> 2 blur.
        public unsafe void ApplyFeedback(uint[] src, uint[] dst, int width, int height)
        {
            if (_lut == null || _temp == null || width != _width || height != _height) return;
            int count = width * height;
            if (src.Length < count || dst.Length < count) return;

            int[] activeLut = _lut;
            if (_morphActive)
            {
                _morphStep++;
                if (_morphStep >= MorphTicks)
                {
                    _morphActive = false;
                    activeLut = _lut;
                }
                else
                {
                    float t = (float)Math.Sin((_morphStep / (float)MorphTicks) * (Math.PI * 0.5));
                    int t256 = (int)(t * 256f + 0.5f);
                    int inv256 = 256 - t256;
                    int maxX = width - 1;
                    int maxY = height - 1;
                    fixed (int* pPrev = _prevLut)
                    fixed (int* pNext = _lut)
                    fixed (int* pOut = _morphLut)
                    {
                        for (int i = 0; i < count; i++)
                        {
                            int a = pPrev[i];
                            int b = pNext[i];
                            int ay = a / width;
                            int ax = a - ay * width;
                            int by = b / width;
                            int bx = b - by * width;
                            int mx = (ax * inv256 + bx * t256) >> 8;
                            int my = (ay * inv256 + by * t256) >> 8;
                            if (mx < 0) mx = 0; else if (mx > maxX) mx = maxX;
                            if (my < 0) my = 0; else if (my > maxY) my = maxY;
                            pOut[i] = my * width + mx;
                        }
                    }
                    activeLut = _morphLut;
                }
            }

            _feedbackTick++;
            bool settleDarkFloor = (_feedbackTick & 1) == 0;

            fixed (uint* pSrc = src)
            fixed (uint* pTmp = _temp)
            fixed (uint* pDst = dst)
            fixed (int* pLut = activeLut)
            {
                // Pass 1: Fast LUT gather
                for (int i = 0; i < count; i++)
                {
                    pTmp[i] = pSrc[pLut[i]];
                }

                // Fill border rows with pure opaque black so trails drain cleanly off edges
                int lastRow = (height - 1) * width;
                for (int x = 0; x < width; x++)
                {
                    pDst[x] = 0xFF000000u;
                    pDst[lastRow + x] = 0xFF000000u;
                }

                // Pass 2: Authentic WMP mpvis.dll 5-tap SWAR blur:
                // m = (up + down + left + right) >> 2
                // out = (3 * m + center) >> 2  (75% neighbor mean + 25% center)
                // plus silky ~1.2% tail fade (253/256) so StretchShift/Kaleidoscope edges melt into deep obsidian black.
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

                        uint mRB = (((u & 0x00FF00FFu) + (d & 0x00FF00FFu) + (l & 0x00FF00FFu) + (r & 0x00FF00FFu)) >> 2) & 0x00FF00FFu;
                        uint mG = (((u & 0x0000FF00u) + (d & 0x0000FF00u) + (l & 0x0000FF00u) + (r & 0x0000FF00u)) >> 2) & 0x0000FF00u;

                        uint outRB = ((mRB * 3u + (c & 0x00FF00FFu)) >> 2) & 0x00FF00FFu;
                        uint outG = ((mG * 3u + (c & 0x0000FF00u)) >> 2) & 0x0000FF00u;

                        // Gentle ~1.5% tail attenuation (252/256) keeps lush long trails while preventing grey edge washout
                        uint cr = (((outRB >> 16) & 0xFFu) * 252u) >> 8;
                        uint cg = (((outG >> 8) & 0xFFu) * 252u) >> 8;
                        uint cb = ((outRB & 0xFFu) * 252u) >> 8;

                        if (settleDarkFloor)
                        {
                            if (cr > 0u && cr < 6u) cr--;
                            if (cg > 0u && cg < 6u) cg--;
                            if (cb > 0u && cb < 6u) cb--;
                        }

                        rOut[x] = 0xFF000000u | (cr << 16) | (cg << 8) | cb;
                    }
                }
            }
        }
    }
}
