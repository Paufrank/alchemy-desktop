using System;

namespace AlchemyWallpaper.Core.Alchemy
{
    public enum AlchemyKernelKind
    {
        CombShear = 0,
        LinearShift = 1,
        StretchShift = 2,
        ShiftOScope = 3,
        KaleidoHex = 4,
        SpiralTunnel = 5,
        LiquidOil = 6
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

        // KaleidoHex (6-fold stained-glass dihedral mirror)
        public float HexRotation;
        public float HexPull;
        public float HexWedgePhase;

        // SpiralTunnel (logarithmic vortex pull + organic pole drift)
        public float SpiralPull;
        public float SpiralTwist;
        public float SpiralPoleX;
        public float SpiralPoleY;

        // LiquidOil (dual-axis sinusoidal standing-wave refraction field)
        public float OilFreqX;
        public float OilFreqY;
        public float OilAmpX;
        public float OilAmpY;
        public float OilPhaseX;
        public float OilPhaseY;
        public float OilZoom;

        // Optional 2-kernel chaining (20% in Classic, 35% in PsychedelicFlow)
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
                    case AlchemyKernelKind.KaleidoHex: return "Hex Kaleidoscope";
                    case AlchemyKernelKind.SpiralTunnel: return "Spiral Tunnel";
                    case AlchemyKernelKind.LiquidOil: return "Liquid Oil";
                    default: return "Shift";
                }
            }
        }

        public static WarpKernelParams CreateRandom(Random rng, AlchemyKernelKind forcedKind, bool allowForce)
        {
            return CreateRandomCore(rng, forcedKind, allowForce, AlchemyStyle.ClassicWmp);
        }

        public static WarpKernelParams CreateRandomForStyle(Random rng, AlchemyStyle style)
        {
            if (style == AlchemyStyle.ClassicWmp)
                return CreateRandomCore(rng, AlchemyKernelKind.CombShear, false, AlchemyStyle.ClassicWmp);

            int r = rng.Next(100);
            AlchemyKernelKind kind;
            if (style == AlchemyStyle.PsychedelicFlow)
            {
                if (r < 28) kind = AlchemyKernelKind.KaleidoHex;
                else if (r < 54) kind = AlchemyKernelKind.SpiralTunnel;
                else if (r < 78) kind = AlchemyKernelKind.LiquidOil;
                else if (r < 90) kind = AlchemyKernelKind.ShiftOScope;
                else kind = AlchemyKernelKind.StretchShift;
            }
            else // DeepTrance
            {
                if (r < 38) kind = AlchemyKernelKind.LiquidOil;
                else if (r < 70) kind = AlchemyKernelKind.SpiralTunnel;
                else if (r < 92) kind = AlchemyKernelKind.KaleidoHex;
                else kind = AlchemyKernelKind.StretchShift;
            }
            return CreateRandomCore(rng, kind, true, style);
        }

        private static WarpKernelParams CreateRandomCore(Random rng, AlchemyKernelKind forcedKind, bool allowForce, AlchemyStyle style)
        {
            WarpKernelParams p = new WarpKernelParams();
            if (allowForce)
            {
                p.Kind = forcedKind;
            }
            else
            {
                // Authentic Classic WMP weighted pool: ShiftOScope 40%, StretchShift 20%, LinearShift 20%, CombShear 20%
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
            if (rmRoll < 38) p.ReflectionMode = 0;       // 4-Quadrant mirror
            else if (rmRoll < 65) p.ReflectionMode = 1;  // 4-Triangle diagonal kaleidoscope
            else if (rmRoll < 86) p.ReflectionMode = 2;  // Circular disk mirror
            else if (rmRoll < 95) p.ReflectionMode = 3;  // Center circle + tiled mosaic
            else p.ReflectionMode = 4;                   // Checkerboard sub-warp

            p.SubWarpMode = rng.Next(4);
            p.SpinFactor = ((float)rng.NextDouble() * 2f - 1f) * 0.065f;
            if (Math.Abs(p.SpinFactor) < 0.018f) p.SpinFactor = (p.SpinFactor >= 0f ? 0.028f : -0.028f);
            p.TileCount = 4 + rng.Next(7);
            p.CheckerGrid = 18 + rng.Next(26);

            // KaleidoHex parameters (6-fold dihedral stained-glass mandala)
            float tranceScale = (style == AlchemyStyle.DeepTrance) ? 0.72f : 1.0f;
            p.HexRotation = (((float)rng.NextDouble() * 2f - 1f) * 0.038f) * tranceScale;
            if (Math.Abs(p.HexRotation) < 0.010f) p.HexRotation = (p.HexRotation >= 0f ? 0.016f : -0.016f);
            p.HexPull = (0.045f + (float)rng.NextDouble() * 0.060f) * tranceScale;
            p.HexWedgePhase = (float)(rng.NextDouble() * (Math.PI / 6.0));

            // SpiralTunnel parameters (logarithmic vortex pull + subtle organic pole drift)
            p.SpiralPull = (0.060f + (float)rng.NextDouble() * 0.075f) * tranceScale;
            p.SpiralTwist = (((float)rng.NextDouble() * 2f - 1f) * 0.13f) * tranceScale;
            if (Math.Abs(p.SpiralTwist) < 0.032f) p.SpiralTwist = (p.SpiralTwist >= 0f ? 0.048f : -0.048f);
            p.SpiralPoleX = 0.44f + (float)rng.NextDouble() * 0.12f;
            p.SpiralPoleY = 0.44f + (float)rng.NextDouble() * 0.12f;

            // LiquidOil parameters (70s sinusoidal liquid-oil projector standing waves)
            p.OilFreqX = 2.0f + (float)rng.NextDouble() * 2.5f;
            p.OilFreqY = 2.0f + (float)rng.NextDouble() * 2.5f;
            p.OilAmpX = (2.8f + (float)rng.NextDouble() * 3.4f) * tranceScale;
            p.OilAmpY = (2.8f + (float)rng.NextDouble() * 3.4f) * tranceScale;
            p.OilPhaseX = (float)(rng.NextDouble() * Math.PI * 2.0);
            p.OilPhaseY = (float)(rng.NextDouble() * Math.PI * 2.0);
            p.OilZoom = (0.004f + (float)rng.NextDouble() * 0.008f) * tranceScale;

            // 2-kernel chaining: 20% in ClassicWmp, 35% in PsychedelicFlow, 20% in DeepTrance (when chainable)
            int chainChance = (style == AlchemyStyle.PsychedelicFlow) ? 35 : 20;
            bool chainable = (p.Kind != AlchemyKernelKind.ShiftOScope && p.Kind != AlchemyKernelKind.KaleidoHex);
            if (chainable && rng.Next(100) < chainChance)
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

    // Authentic WMP Alchemy Shift engine: hoisted LUT builder, zero-IDIV packed-XY morphing,
    // and exact 5-tap SWAR (3*m + c) >> 2 blur.
    public sealed class AlchemyWarpKernel
    {
        private const int MorphTicks = 20;

        // Per-LUT hoisted invariants so BuildLut never recomputes Sqrt/Round/constants per pixel
        private struct PrecomputedWarp
        {
            public int W;
            public int H;
            public float HalfW;
            public float HalfH;
            public double InvW;
            public double InvH;

            // CombShear
            public int CombBand;
            public int CombSpeed;
            public int CombPeriod;

            // LinearShift
            public int LinSx;
            public int LinSy;
            public float LinFx;
            public float LinFy;
            public double LinSinScaleY;
            public double LinSinScaleX;
            public double LinSinAmpX;
            public double LinSinAmpY;

            // StretchShift (primary)
            public float StretchCx;
            public float StretchCy;
            public float StretchInvMaxR;
            public float StretchAmp;

            // ShiftOScope
            public int ScopeMx;
            public int ScopeMy;
            public float ScopeDiskR;
            public float ScopeCenterR;
            public int ScopeTileW;
            public int ScopeTileH;
            public float ScopeInvTileW;
            public float ScopeInvTileH;
            public int ScopeCheckerG;
            public float ScopeCenterInvMaxR;
            public float ScopeSubAmp;

            // Chained kernel
            public int ChainBand;
            public int ChainSpeed;
            public int ChainPeriod;
            public int ChainSx;
            public int ChainSy;
            public float ChainAmp;

            // KaleidoHex hoisted invariants
            public float HexPullAmp;

            // SpiralTunnel hoisted invariants
            public float SpiralCx;
            public float SpiralCy;
            public float SpiralInvMaxR;
            public float SpiralPullAmp;

            // LiquidOil hoisted invariants
            public double OilFreqXRad;
            public double OilFreqYRad;
            public double OilDiagXRad;
            public double OilDiagYRad;
            public double OilAmpXPx;
            public double OilAmpYPx;
        }

        private int _width;
        private int _height;
        private WarpKernelParams _params;
        private int[] _lut;        // Linear gather indices (sy * w + sx)
        private int[] _lutXY;      // Packed coordinates ((sy << 16) | sx) for zero-IDIV morphing
        private int[] _prevLutXY;  // Packed morph source coordinates
        private int[] _morphLutXY; // Packed current morphed coordinates
        private int[] _morphLut;   // Linear gather indices during active morph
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

            AllocateBuffers(width, height);
            BuildLut(_lut, _lutXY, _params);
        }

        public void SetKernel(int width, int height, WarpKernelParams nextParams, bool smoothMorph)
        {
            if (width < 16) width = 16;
            if (height < 16) height = 16;

            bool resized = (_lut == null || _width != width || _height != height);
            if (resized)
            {
                AllocateBuffers(width, height);
                smoothMorph = false;
            }

            if (smoothMorph)
            {
                int[] srcXY = _morphActive ? _morphLutXY : _lutXY;
                Array.Copy(srcXY, _prevLutXY, _width * _height);
                _params = nextParams;
                BuildLut(_lut, _lutXY, _params);
                _morphStep = 0;
                _morphActive = true;
            }
            else
            {
                _params = nextParams;
                BuildLut(_lut, _lutXY, _params);
                _morphActive = false;
                _morphStep = 0;
            }
        }

        private void AllocateBuffers(int width, int height)
        {
            _width = width;
            _height = height;
            int count = width * height;
            _lut = new int[count];
            _lutXY = new int[count];
            _prevLutXY = new int[count];
            _morphLutXY = new int[count];
            _morphLut = new int[count];
            _temp = new uint[count];
            _morphActive = false;
            _morphStep = 0;
        }

        private static PrecomputedWarp Precompute(WarpKernelParams p, int w, int h)
        {
            PrecomputedWarp c = new PrecomputedWarp();
            c.W = w;
            c.H = h;
            c.HalfW = w * 0.5f;
            c.HalfH = h * 0.5f;
            c.InvW = 1.0 / w;
            c.InvH = 1.0 / h;

            float resScale = Math.Max(0.65f, Math.Min(3.0f, h / 540.0f));

            // CombShear invariants
            c.CombBand = Math.Max(6, (int)Math.Round(p.Band * resScale));
            c.CombSpeed = Math.Max(1, (int)Math.Round(p.Speed * resScale));
            c.CombPeriod = c.CombBand * 2;

            // LinearShift invariants
            c.LinSx = (int)Math.Round(p.XShift * resScale);
            c.LinSy = (int)Math.Round(p.YShift * resScale);
            c.LinFx = 1.0f + p.FallPctX;
            c.LinFy = 1.0f + p.FallPctY;
            c.LinSinScaleY = (p.LinearSinLoops * Math.PI) / h;
            c.LinSinScaleX = (p.LinearSinLoops * Math.PI) / w;
            c.LinSinAmpX = 3.0 * c.LinSy;
            c.LinSinAmpY = 3.0 * c.LinSx;

            // StretchShift invariants (hoists 4x Math.Sqrt out of the pixel loop!)
            c.StretchCx = w * p.PolePctX;
            c.StretchCy = h * p.PolePctY;
            float d0 = (float)Math.Sqrt(c.StretchCx * c.StretchCx + c.StretchCy * c.StretchCy);
            float d1 = (float)Math.Sqrt((w - c.StretchCx) * (w - c.StretchCx) + c.StretchCy * c.StretchCy);
            float d2 = (float)Math.Sqrt(c.StretchCx * c.StretchCx + (h - c.StretchCy) * (h - c.StretchCy));
            float d3 = (float)Math.Sqrt((w - c.StretchCx) * (w - c.StretchCx) + (h - c.StretchCy) * (h - c.StretchCy));
            float maxR = Math.Max(Math.Max(d0, d1), Math.Max(d2, d3));
            c.StretchInvMaxR = 1.0f / Math.Max(1.0f, maxR);
            c.StretchAmp = h * p.MovePct;

            // ShiftOScope invariants
            c.ScopeMx = w >> 1;
            c.ScopeMy = h >> 1;
            float halfDiag = (float)Math.Sqrt((float)c.ScopeMx * c.ScopeMx + (float)c.ScopeMy * c.ScopeMy);
            c.ScopeDiskR = halfDiag * 0.56f;
            c.ScopeCenterR = Math.Min(c.ScopeMx, c.ScopeMy) * 0.58f;
            int tileN = Math.Max(4, p.TileCount);
            c.ScopeTileW = Math.Max(16, w / tileN);
            c.ScopeTileH = Math.Max(16, h / tileN);
            c.ScopeInvTileW = 1.0f / c.ScopeTileW;
            c.ScopeInvTileH = 1.0f / c.ScopeTileH;
            c.ScopeCheckerG = Math.Max(12, (int)Math.Round(p.CheckerGrid * resScale));
            c.ScopeCenterInvMaxR = 1.0f / Math.Max(1.0f, halfDiag);
            c.ScopeSubAmp = h * (p.MovePct * 0.85f);

            // Chained kernel invariants
            c.ChainBand = Math.Max(6, (int)Math.Round(p.ChainBand * resScale));
            c.ChainSpeed = Math.Max(1, (int)Math.Round(p.ChainSpeed * resScale));
            c.ChainPeriod = c.ChainBand * 2;
            c.ChainSx = (int)Math.Round(p.ChainXShift * resScale);
            c.ChainSy = (int)Math.Round(p.ChainYShift * resScale);
            c.ChainAmp = h * p.ChainMovePct;

            // KaleidoHex hoisted invariants
            c.HexPullAmp = h * p.HexPull;

            // SpiralTunnel hoisted invariants (hoists 4x Math.Sqrt out of the pixel loop!)
            c.SpiralCx = w * p.SpiralPoleX;
            c.SpiralCy = h * p.SpiralPoleY;
            float sd0 = (float)Math.Sqrt(c.SpiralCx * c.SpiralCx + c.SpiralCy * c.SpiralCy);
            float sd1 = (float)Math.Sqrt((w - c.SpiralCx) * (w - c.SpiralCx) + c.SpiralCy * c.SpiralCy);
            float sd2 = (float)Math.Sqrt(c.SpiralCx * c.SpiralCx + (h - c.SpiralCy) * (h - c.SpiralCy));
            float sd3 = (float)Math.Sqrt((w - c.SpiralCx) * (w - c.SpiralCx) + (h - c.SpiralCy) * (h - c.SpiralCy));
            float sMaxR = Math.Max(Math.Max(sd0, sd1), Math.Max(sd2, sd3));
            c.SpiralInvMaxR = 1.0f / Math.Max(1.0f, sMaxR);
            c.SpiralPullAmp = h * p.SpiralPull;

            // LiquidOil hoisted invariants
            c.OilFreqXRad = (p.OilFreqX * Math.PI * 2.0) / w;
            c.OilFreqYRad = (p.OilFreqY * Math.PI * 2.0) / h;
            c.OilDiagXRad = p.OilFreqX * Math.PI;
            c.OilDiagYRad = p.OilFreqY * Math.PI;
            c.OilAmpXPx = p.OilAmpX * resScale;
            c.OilAmpYPx = p.OilAmpY * resScale;

            return c;
        }

        private void BuildLut(int[] targetLut, int[] targetXY, WarpKernelParams p)
        {
            int w = _width;
            int h = _height;
            int maxIdx = w * h - 1;
            PrecomputedWarp c = Precompute(p, w, h);

            for (int y = 0; y < h; y++)
            {
                int rowOff = y * w;
                for (int x = 0; x < w; x++)
                {
                    int sx = x;
                    int sy = y;
                    bool identityFallback = EvaluateKernel(ref p, ref c, ref sx, ref sy);

                    if (p.ChainEnabled && p.Kind != AlchemyKernelKind.ShiftOScope && p.Kind != AlchemyKernelKind.KaleidoHex)
                    {
                        int cx = sx;
                        int cy = sy;
                        if (cx < 0) cx = 0; else if (cx >= w) cx = w - 1;
                        if (cy < 0) cy = 0; else if (cy >= h) cy = h - 1;
                        EvaluateChainKernel(ref p, ref c, ref cx, ref cy);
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
                            sx = 0;
                            sy = 0;
                        }
                    }

                    int idx = sy * w + sx;
                    if (idx < 0) idx = 0;
                    else if (idx > maxIdx) idx = maxIdx;
                    targetLut[rowOff + x] = idx;
                    targetXY[rowOff + x] = (sy << 16) | sx;
                }
            }
        }

        private static bool EvaluateKernel(ref WarpKernelParams p, ref PrecomputedWarp c, ref int x, ref int y)
        {
            switch (p.Kind)
            {
                case AlchemyKernelKind.CombShear:
                    EvalCombShear(c.CombBand, c.CombSpeed, c.CombPeriod, p.Vertical, c.W, ref x, ref y);
                    return true;
                case AlchemyKernelKind.LinearShift:
                    EvalLinearShift(ref p, ref c, ref x, ref y);
                    return false;
                case AlchemyKernelKind.StretchShift:
                    EvalStretchShift(c.StretchCx, c.StretchCy, c.StretchInvMaxR, c.StretchAmp, p.Rotation, p.StretchSinShake, p.StretchSinLoops, ref x, ref y);
                    return false;
                case AlchemyKernelKind.KaleidoHex:
                    EvalKaleidoHex(ref p, ref c, ref x, ref y);
                    return false;
                case AlchemyKernelKind.SpiralTunnel:
                    EvalSpiralTunnel(ref p, ref c, ref x, ref y);
                    return false;
                case AlchemyKernelKind.LiquidOil:
                    EvalLiquidOil(ref p, ref c, ref x, ref y);
                    return false;
                case AlchemyKernelKind.ShiftOScope:
                default:
                    EvalShiftOScope(ref p, ref c, ref x, ref y);
                    return false;
            }
        }

        private static void EvaluateChainKernel(ref WarpKernelParams p, ref PrecomputedWarp c, ref int x, ref int y)
        {
            switch (p.ChainKind)
            {
                case AlchemyKernelKind.CombShear:
                    EvalCombShear(c.ChainBand, c.ChainSpeed, c.ChainPeriod, p.ChainVertical, c.W, ref x, ref y);
                    break;
                case AlchemyKernelKind.LinearShift:
                    x += c.ChainSx;
                    y += c.ChainSy;
                    break;
                case AlchemyKernelKind.StretchShift:
                    EvalStretchShift(c.HalfW, c.HalfH, c.ScopeCenterInvMaxR, c.ChainAmp, p.ChainRotation, false, 1, ref x, ref y);
                    break;
            }
        }

        private static void EvalCombShear(int b, int s, int period, bool vertical, int w, ref int x, ref int y)
        {
            int rx = x % period;
            int ry = y % period;

            if (vertical)
            {
                y = (rx <= b) ? (y - s) : (y + s);
            }
            else
            {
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

        private static void EvalLinearShift(ref WarpKernelParams p, ref PrecomputedWarp c, ref int x, ref int y)
        {
            if (!p.Falloff)
            {
                x += c.LinSx;
                y += c.LinSy;
            }
            else
            {
                int nx = x;
                int ny = y;
                switch (p.FallDir & 7)
                {
                    case 0: nx = (int)(x * c.LinFx); ny = (int)(y * c.LinFy); break;
                    case 1: nx = c.W - (int)((c.W - x) * c.LinFx); ny = (int)(y * c.LinFy); break;
                    case 2: nx = (int)(x * c.LinFx); ny = c.H - (int)((c.H - y) * c.LinFy); break;
                    case 3: nx = c.W - (int)((c.W - x) * c.LinFx); ny = c.H - (int)((c.H - y) * c.LinFy); break;
                    case 4: nx = (int)((x - c.HalfW) * c.LinFx + c.HalfW); ny = y + c.LinSy; break;
                    case 5: nx = x + c.LinSx; ny = (int)((y - c.HalfH) * c.LinFy + c.HalfH); break;
                    case 6: nx = (int)((x - c.HalfW) * c.LinFx + c.HalfW); ny = (int)((y - c.HalfH) * c.LinFy + c.HalfH); break;
                    default: nx = (int)((x - c.HalfW) / c.LinFx + c.HalfW); ny = (int)((y - c.HalfH) / c.LinFy + c.HalfH); break;
                }
                x = nx;
                y = ny;
            }

            if (p.LinearSinShake == 1 && c.LinSy != 0)
            {
                x += (int)Math.Round(Math.Sin(y * c.LinSinScaleY) * c.LinSinAmpX);
            }
            else if (p.LinearSinShake == 2 && c.LinSx != 0)
            {
                y += (int)Math.Round(Math.Sin(x * c.LinSinScaleX) * c.LinSinAmpY);
            }
        }

        private static void EvalStretchShift(float cx, float cy, float invMaxR, float amp, float rotation, bool sinShake, int sinLoops, ref int x, ref int y)
        {
            float dx = x - cx;
            float dy = y - cy;
            float r = (float)Math.Sqrt(dx * dx + dy * dy);
            if (r < 0.001f) return;

            float t = r * invMaxR;
            float rSrc = r - amp * t * t * t;
            if (rSrc < 0f) rSrc = 0f;

            float wAng = sinShake ? (float)Math.Sin(sinLoops * t * Math.PI) : t;
            float aSrc = (float)Math.Atan2(dy, dx) + wAng * rotation;

            x = (int)Math.Round(Math.Cos(aSrc) * rSrc + cx);
            y = (int)Math.Round(Math.Sin(aSrc) * rSrc + cy);
        }

        private static void EvalShiftOScope(ref WarpKernelParams p, ref PrecomputedWarp c, ref int x, ref int y)
        {
            int mx = c.ScopeMx;
            int my = c.ScopeMy;

            switch (p.ReflectionMode)
            {
                case 0: // 4-Quadrant Mirror
                {
                    bool inLeft = (x <= mx);
                    if (!inLeft) x = c.W - 1 - x;
                    if (y > my)
                        y = c.H - 1 - y;
                    else if (inLeft)
                        EvalScopeSubWarp(ref p, ref c, ref x, ref y);
                    break;
                }
                case 1: // 4-Triangle Diagonal Kaleidoscope
                {
                    long wy = (long)c.W * y;
                    long hx = (long)c.H * x;
                    long hInvX = (long)c.H * (c.W - x);
                    bool aboveMain = wy < hx;
                    bool aboveAnti = wy < hInvX;

                    if (aboveMain && aboveAnti)
                    {
                        int tx = (int)(y * c.W * c.InvH);
                        int ty = (int)(x * c.H * c.InvW);
                        x = tx;
                        y = ty;
                    }
                    else if (!aboveMain && !aboveAnti)
                    {
                        int my2 = c.H - 1 - y;
                        int tx = (int)(my2 * c.W * c.InvH);
                        int ty = (int)(x * c.H * c.InvW);
                        x = tx;
                        y = ty;
                    }
                    else if (aboveMain && !aboveAnti)
                    {
                        x = c.W - 1 - x;
                    }
                    else
                    {
                        EvalScopeSubWarp(ref p, ref c, ref x, ref y);
                    }
                    break;
                }
                case 2: // Circular Disk Mirror
                {
                    float dx = x - mx;
                    float dy = y - my;
                    float r = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (r >= c.ScopeDiskR && r > 0.001f)
                    {
                        float rSrc = 2f * c.ScopeDiskR - r;
                        if (rSrc < 0f) rSrc = -rSrc;
                        float scale = rSrc / r;
                        x = (int)Math.Round(mx + dx * scale);
                        y = (int)Math.Round(my + dy * scale);
                    }
                    else
                    {
                        bool inLeft = (x <= mx);
                        if (!inLeft) x = c.W - 1 - x;
                        if (y > my) y = c.H - 1 - y;
                        else if (inLeft) EvalScopeSubWarp(ref p, ref c, ref x, ref y);
                    }
                    break;
                }
                case 3: // Center Circle + Tiled Mosaic
                {
                    float dx = x - mx;
                    float dy = y - my;
                    float r = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (r <= c.ScopeCenterR)
                    {
                        EvalScopeSubWarp(ref p, ref c, ref x, ref y);
                    }
                    else
                    {
                        float u = (x % c.ScopeTileW) * c.ScopeInvTileW;
                        float v = (y % c.ScopeTileH) * c.ScopeInvTileH;
                        x = (int)(mx - c.ScopeCenterR + u * (2f * c.ScopeCenterR));
                        y = (int)(my - c.ScopeCenterR + v * (2f * c.ScopeCenterR));
                    }
                    break;
                }
                default: // Mode 4: Checkerboard Subwarp
                {
                    if ((((x / c.ScopeCheckerG) & 1) == 0) && (((y / c.ScopeCheckerG) & 1) == 0))
                    {
                        EvalScopeSubWarp(ref p, ref c, ref x, ref y);
                    }
                    break;
                }
            }
        }

        private static void EvalScopeSubWarp(ref WarpKernelParams p, ref PrecomputedWarp c, ref int x, ref int y)
        {
            switch (p.SubWarpMode & 3)
            {
                case 0: // Pure Spin around center
                {
                    float dx = x - c.HalfW;
                    float dy = y - c.HalfH;
                    float r = (float)Math.Sqrt(dx * dx + dy * dy);
                    float a = (float)Math.Atan2(dy, dx) + p.SpinFactor;
                    float rSrc = r * 0.992f;
                    x = (int)Math.Round(c.HalfW + Math.Cos(a) * rSrc);
                    y = (int)Math.Round(c.HalfH + Math.Sin(a) * rSrc);
                    break;
                }
                case 1:
                    EvalStretchShift(c.HalfW, c.HalfH, c.ScopeCenterInvMaxR, c.ScopeSubAmp, p.Rotation, p.StretchSinShake, p.StretchSinLoops, ref x, ref y);
                    break;
                case 2:
                    EvalLinearShift(ref p, ref c, ref x, ref y);
                    break;
                default:
                    EvalCombShear(c.CombBand, c.CombSpeed, c.CombPeriod, p.Vertical, c.W, ref x, ref y);
                    break;
            }
        }

        // Psychedelic Kernel 1: True 6-fold dihedral stained-glass mandala (60-degree wedge fold + gentle swirl/pull).
        private static void EvalKaleidoHex(ref WarpKernelParams p, ref PrecomputedWarp c, ref int x, ref int y)
        {
            const double TwoPi = Math.PI * 2.0;
            const double Wedge = Math.PI / 3.0;     // 60 degrees
            const double HalfWedge = Math.PI / 6.0; // 30 degrees

            float dx = x - c.HalfW;
            float dy = y - c.HalfH;
            float r = (float)Math.Sqrt(dx * dx + dy * dy);
            if (r < 0.001f) return;

            double a = Math.Atan2(dy, dx);
            if (a < 0.0) a += TwoPi;

            // Dihedral 6-fold reflection into [0, 30 deg] so every petal mirrors seamlessly with zero seam!
            double sec = a % Wedge;
            if (sec > HalfWedge) sec = Wedge - sec;

            float t = r * c.ScopeCenterInvMaxR;
            float rSrc = r - c.HexPullAmp * (0.20f * t + 0.80f * t * t);
            if (rSrc < 0f) rSrc = 0f;

            // Smooth circular outer mirror when rSrc exceeds the inscribed radius so corners never show jagged notches
            float maxWedgeR = Math.Min(c.HalfW, c.HalfH) * 0.96f;
            if (rSrc > maxWedgeR)
            {
                rSrc = 2f * maxWedgeR - rSrc;
                if (rSrc < 0f) rSrc = 0f;
            }

            double aSrc = sec + p.HexWedgePhase + p.HexRotation * (0.4f + 0.6f * t);
            x = (int)Math.Round(c.HalfW + Math.Cos(aSrc) * rSrc);
            y = (int)Math.Round(c.HalfH + Math.Sin(aSrc) * rSrc);
        }

        // Psychedelic Kernel 2: Logarithmic spiral vortex tunnel with organic pole drift.
        private static void EvalSpiralTunnel(ref WarpKernelParams p, ref PrecomputedWarp c, ref int x, ref int y)
        {
            float dx = x - c.SpiralCx;
            float dy = y - c.SpiralCy;
            float r = (float)Math.Sqrt(dx * dx + dy * dy);
            if (r < 0.001f) return;

            float t = r * c.SpiralInvMaxR;
            // Smooth sub-quadratic radial pull: rSrc = r - pull * t^1.75
            float tPow = t * (float)Math.Sqrt(t * Math.Sqrt(t));
            float rSrc = r - c.SpiralPullAmp * tPow;
            if (rSrc < 0f) rSrc = 0f;

            float aSrc = (float)Math.Atan2(dy, dx) + p.SpiralTwist * (0.30f + 0.70f * (1.0f - t));
            x = (int)Math.Round(c.SpiralCx + Math.Cos(aSrc) * rSrc);
            y = (int)Math.Round(c.SpiralCy + Math.Sin(aSrc) * rSrc);
        }

        // Psychedelic Kernel 3: Dual-axis sinusoidal standing-wave liquid-oil refraction field (70s oil projector).
        private static void EvalLiquidOil(ref WarpKernelParams p, ref PrecomputedWarp c, ref int x, ref int y)
        {
            double nx = x * c.InvW;
            double ny = y * c.InvH;

            double ox = Math.Sin(y * c.OilFreqYRad + p.OilPhaseX) * c.OilAmpXPx
                      + Math.Cos((nx + ny) * c.OilDiagXRad + p.OilPhaseY) * (c.OilAmpXPx * 0.45);
            double oy = Math.Cos(x * c.OilFreqXRad + p.OilPhaseY) * c.OilAmpYPx
                      + Math.Sin((nx - ny) * c.OilDiagYRad + p.OilPhaseX) * (c.OilAmpYPx * 0.45);

            double pullX = (x - c.HalfW) * p.OilZoom;
            double pullY = (y - c.HalfH) * p.OilZoom;

            x = (int)Math.Round(x - pullX + ox);
            y = (int)Math.Round(y - pullY + oy);
        }

        // Executes LUT gather (with zero-IDIV packed-XY morphing) + exact WMP 5-tap SWAR (3*m + c) >> 2 blur.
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
                    fixed (int* pPrevXY = _prevLutXY)
                    fixed (int* pNextXY = _lutXY)
                    fixed (int* pMorphXY = _morphLutXY)
                    fixed (int* pOut = _morphLut)
                    {
                        // Zero-IDIV coordinate morph using packed (y << 16) | x
                        for (int i = 0; i < count; i++)
                        {
                            int a = pPrevXY[i];
                            int b = pNextXY[i];
                            int ax = a & 0xFFFF;
                            int ay = a >> 16;
                            int bx = b & 0xFFFF;
                            int by = b >> 16;
                            int mx = (ax * inv256 + bx * t256) >> 8;
                            int my = (ay * inv256 + by * t256) >> 8;
                            if (mx < 0) mx = 0; else if (mx > maxX) mx = maxX;
                            if (my < 0) my = 0; else if (my > maxY) my = maxY;
                            pMorphXY[i] = (my << 16) | mx;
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
                for (int i = 0; i < count; i++)
                {
                    pTmp[i] = pSrc[pLut[i]];
                }

                int lastRow = (height - 1) * width;
                for (int x = 0; x < width; x++)
                {
                    pDst[x] = 0xFF000000u;
                    pDst[lastRow + x] = 0xFF000000u;
                }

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
