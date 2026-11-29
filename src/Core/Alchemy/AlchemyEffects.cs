using System;

namespace AlchemyWallpaper.Core.Alchemy
{
    public enum AlchemyEffectKind
    {
        AtomBalls = 0,
        SuperStar = 1,
        WonderWave = 2,
        SilkLissajous = 3
    }

    public struct AlchemyAudioMetrics
    {
        public float Bass;
        public float MidHigh;
        public float PeakL;
        public float PeakR;
        public float Energy;
        public bool Beat;
        public bool BigBeat;
        public bool KickOnset;
        public bool SnareOnset;
        public bool HighOnset;
    }

    // Authentic WMP Alchemy Pen (draw.ts:221-379):
    // Pure lerp ink (NEVER additive), 1px core + 4-neighbor cross + exact 3x3 5-tap Blur5 (/5) in modes 2/3.
    internal static unsafe class AlchemyPen
    {
        // Fast exact integer /5 for sum in [0..1275]: (sum * 52429u) >> 18 == sum / 5 bit-for-bit!
        private static void Blur5(uint* px, int w, int p)
        {
            uint a = px[p - w];
            uint b = px[p + w];
            uint c = px[p - 1];
            uint d = px[p + 1];
            uint e = px[p];

            uint rSum = ((a >> 16) & 0xFFu) + ((b >> 16) & 0xFFu) + ((c >> 16) & 0xFFu) + ((d >> 16) & 0xFFu) + ((e >> 16) & 0xFFu);
            uint gSum = ((a >> 8) & 0xFFu) + ((b >> 8) & 0xFFu) + ((c >> 8) & 0xFFu) + ((d >> 8) & 0xFFu) + ((e >> 8) & 0xFFu);
            uint bSum = (a & 0xFFu) + (b & 0xFFu) + (c & 0xFFu) + (d & 0xFFu) + (e & 0xFFu);

            uint r = (rSum * 52429u) >> 18;
            uint g = (gSum * 52429u) >> 18;
            uint bl = (bSum * 52429u) >> 18;
            px[p] = 0xFF000000u | (r << 16) | (g << 8) | bl;
        }

        // Exact WMP Pen.Brush with guard band [2, w-3] x [2, h-3] and smooth effectAlpha256 fade-in/out.
        public static void Brush(uint* px, int w, int h, int x, int y, uint col, int mode, int blend256, int effectAlpha256)
        {
            if (x < 2 || y < 2 || x >= w - 2 || y >= h - 2 || effectAlpha256 <= 0) return;

            int p = y * w + x;
            if (mode == 0)
            {
                // Delicate 10% gossamer veil (scaled by effectAlpha256)
                int colWeight = (26 * effectAlpha256) >> 8;
                px[p] = AlchemyColor.Lerp256(px[p], col, colWeight);
                return;
            }

            if (effectAlpha256 >= 252)
                px[p] = col | 0xFF000000u;
            else
                px[p] = AlchemyColor.Lerp256(px[p], col, effectAlpha256);

            if (mode == 1)
            {
                // Crisp filament + 70% cross halo (blend=0.30 bg)
                int colW = (179 * effectAlpha256) >> 8;
                px[p + 1] = AlchemyColor.Lerp256(px[p + 1], col, colW);
                px[p - 1] = AlchemyColor.Lerp256(px[p - 1], col, colW);
                px[p + w] = AlchemyColor.Lerp256(px[p + w], col, colW);
                px[p - w] = AlchemyColor.Lerp256(px[p - w], col, colW);
                return;
            }

            // Mode 2 / 3: velvet neon glow (blendAmt toward bg + local 3x3 Blur5)
            int neighborColW = ((256 - blend256) * effectAlpha256) >> 8;
            px[p + 1] = AlchemyColor.Lerp256(px[p + 1], col, neighborColW);
            px[p - 1] = AlchemyColor.Lerp256(px[p - 1], col, neighborColW);
            px[p + w] = AlchemyColor.Lerp256(px[p + w], col, neighborColW);
            px[p - w] = AlchemyColor.Lerp256(px[p - w], col, neighborColW);

            // Local 3x3 5-tap Blur5 — strictly safe inside [2, w-3] x [2, h-3]
            Blur5(px, w, p - w - 1);
            Blur5(px, w, p - w);
            Blur5(px, w, p - w + 1);
            Blur5(px, w, p - 1);
            Blur5(px, w, p);
            Blur5(px, w, p + 1);
            Blur5(px, w, p + w - 1);
            Blur5(px, w, p + w);
            Blur5(px, w, p + w + 1);
        }

        public static void DrawLine(uint* px, int w, int h, int x0, int y0, int x1, int y1, uint col, int mode, int blend256, int effectAlpha256)
        {
            int dx = x1 - x0;
            int dy = y1 - y0;
            int adx = dx < 0 ? -dx : dx;
            int ady = dy < 0 ? -dy : dy;
            int steps = adx > ady ? adx : ady;
            if (steps <= 0)
            {
                Brush(px, w, h, x0, y0, col, mode, blend256, effectAlpha256);
                return;
            }
            if (steps > 4096) steps = 4096;

            float fx = x0;
            float fy = y0;
            float incX = dx / (float)steps;
            float incY = dy / (float)steps;

            for (int i = 0; i <= steps; i++)
            {
                Brush(px, w, h, (int)(fx + 0.5f), (int)(fy + 0.5f), col, mode, blend256, effectAlpha256);
                fx += incX;
                fy += incY;
            }
        }

        // Authentic WMP Pen.DrawJaggedLine (draw.ts:221-296, 326-349)
        public static void DrawJaggedLine(
            uint* px, int w, int h,
            float x0, float y0, float x1, float y1,
            float[] waveForm, int source,
            float amplitude, int maxSteps, int envelope, float loops,
            bool fold, bool mirrored,
            AlchemyColorFader rampColor, int mode, int blend256, int effectAlpha256)
        {
            if (waveForm == null || waveForm.Length < 1024 || effectAlpha256 <= 0) return;

            float dx = x1 - x0;
            float dy = y1 - y0;
            int major = (int)Math.Max(Math.Abs(dx), Math.Abs(dy));
            int nSeg = Math.Min(maxSteps, major + 1);
            if (nSeg < 2) nSeg = 2;

            double theta = Math.Atan2(dy, dx) + Math.PI * 0.5;
            float cosT = (float)Math.Cos(theta);
            float sinT = (float)Math.Sin(theta);

            // Configure rampColor period so it sweeps smoothly across nSeg vertices
            int segs = Math.Max(1, rampColor.Segments);
            rampColor.Period = Math.Max(1, nSeg / segs);
            rampColor.Tick = 0f;
            rampColor.Current = rampColor.From;

            int hf = nSeg >> 1;
            if (hf < 1) hf = 1;
            float invN = 1.0f / nSeg;

            int prevQx = 0, prevQy = 0;
            int prevRx = 0, prevRy = 0;

            for (int i = 0; i <= nSeg; i++)
            {
                int j = i;
                if (fold && i > hf)
                    j = 2 * hf - i;
                if (j < 0) j = 0;

                int wIdx = (int)((j * 511L) / Math.Max(1, fold ? hf : nSeg));
                if (wIdx < 0) wIdx = 0; else if (wIdx > 511) wIdx = 511;

                float sample;
                if (source == 0) sample = waveForm[wIdx];
                else if (source == 1) sample = waveForm[512 + wIdx];
                else sample = 0.5f * (waveForm[wIdx] + waveForm[512 + wIdx]);

                float d = amplitude * sample;
                if (envelope == 0)
                    d *= (float)Math.Abs(Math.Sin(loops * (i * invN) * Math.PI));
                else if (envelope == 1)
                    d *= (i < hf ? i : (2 * hf - i)) / (float)hf;

                float bx = x0 + dx * (i * invN);
                float by = y0 + dy * (i * invN);

                int qx = (int)Math.Round(bx + d * cosT);
                int qy = (int)Math.Round(by + d * sinT);
                uint col = rampColor.Current;

                if (i > 0)
                    DrawLine(px, w, h, prevQx, prevQy, qx, qy, col, mode, blend256, effectAlpha256);

                prevQx = qx;
                prevQy = qy;

                if (mirrored)
                {
                    int rx = (int)Math.Round(bx - d * cosT);
                    int ry = (int)Math.Round(by - d * sinT);
                    if (i > 0)
                        DrawLine(px, w, h, prevRx, prevRy, rx, ry, col, mode, blend256, effectAlpha256);
                    prevRx = rx;
                    prevRy = ry;
                }

                rampColor.StepDiscrete();
            }
        }

        public static void DrawDiameter(
            uint* px, int w, int h,
            float cx, float cy, float angle, float length,
            float[] waveForm, int source,
            float amplitude, int maxSteps, int envelope, float loops,
            bool fold, bool mirrored,
            AlchemyColorFader rampColor, int mode, int blend256, int effectAlpha256)
        {
            float half = length * 0.5f;
            float dx = (float)Math.Cos(angle) * half;
            float dy = (float)Math.Sin(angle) * half;
            DrawJaggedLine(
                px, w, h,
                cx - dx, cy - dy, cx + dx, cy + dy,
                waveForm, source, amplitude, maxSteps, envelope, loops,
                fold, mirrored, rampColor, mode, blend256, effectAlpha256);
        }
    }

    // Authentic WMP AtomBalls cached cos-table shaded sphere renderer (draw.ts:853-892, 978-993).
    // Produces luminous pearl core -> smoky dark translucent glass moat -> razor-thin +-3.14px glowing rim!
    internal sealed class BallShadeCache
    {
        private const int MaxRadius = 160;
        private readonly float[][] _bodyTables = new float[MaxRadius + 1][];
        private readonly float[][] _haloTables = new float[MaxRadius + 1][];

        private void EnsureRadius(int r)
        {
            if (_bodyTables[r] != null) return;
            int maxQ = r * r + (int)Math.Ceiling(3.2 * r) + 4;
            float[] body = new float[maxQ];
            float[] halo = new float[maxQ];
            double invR = 1.0 / r;
            double r2 = (double)r * r;

            for (int q = 0; q < maxQ; q++)
            {
                double d = (r2 - q) * invR;
                if (d >= 1.0)
                {
                    double dn = d * invR;
                    body[q] = (float)Math.Cos(dn * dn * (Math.PI * 0.5));
                }
                else
                {
                    body[q] = float.NaN;
                }

                if (d > -3.14 && d < 3.14)
                    halo[q] = (float)((Math.Cos(Math.Abs(d)) + 1.0) * 0.5);
                else
                    halo[q] = float.NaN;
            }

            _bodyTables[r] = body;
            _haloTables[r] = halo;
        }

        public unsafe void DrawBall(uint* dst, int w, int h, int cx, int cy, int radius, uint bodyCol, uint haloCol, float alpha, float effectAlpha)
        {
            if (radius < 2 || effectAlpha <= 0.01f) return;
            if (radius > MaxRadius) radius = MaxRadius;
            EnsureRadius(radius);

            float[] body = _bodyTables[radius];
            float[] halo = _haloTables[radius];
            int maxQ = body.Length;

            int ext = radius + 4;
            int minX = Math.Max(0, cx - ext);
            int maxX = Math.Min(w - 1, cx + ext);
            int minY = Math.Max(0, cy - ext);
            int maxY = Math.Min(h - 1, cy + ext);
            if (minX > maxX || minY > maxY) return;

            float bodyScale = alpha * 256f;
            float haloScale = effectAlpha * 256f;
            float effFade = 1.0f - effectAlpha; // When fading out, pull bodyCol smoothly toward bg

            for (int y = minY; y <= maxY; y++)
            {
                int dy = y - cy;
                int dy2 = dy * dy;
                int row = y * w;

                for (int x = minX; x <= maxX; x++)
                {
                    int dx = x - cx;
                    int q = dx * dx + dy2;
                    if (q >= maxQ) continue;

                    uint v = dst[row + x];
                    float f = body[q];
                    if (!float.IsNaN(f))
                    {
                        // Exact WMP order: lerp(bodyCol, bg, f * alpha)
                        // Center (d=r -> f=0): bright pearl bodyCol; approaching rim (f->1): smoky dark bg!
                        int t256 = (int)(f * bodyScale + effFade * (256f - f * bodyScale) + 0.5f);
                        v = AlchemyColor.Lerp256(bodyCol, v, t256);
                        dst[row + x] = v;
                    }

                    float g = halo[q];
                    if (!float.IsNaN(g))
                    {
                        // Exact WMP order: lerp(v, haloCol, g) -> razor-thin glowing rim ring!
                        int g256 = (int)(g * haloScale + 0.5f);
                        dst[row + x] = AlchemyColor.Lerp256(v, haloCol, g256);
                    }
                }
            }
        }
    }

    internal interface IAlchemyDrawEffect
    {
        AlchemyEffectKind Kind { get; }
        string DisplayName { get; }
        void Randomize(int width, int height, Random rng, bool useShowcaseColors, int showcaseIndex);
        void OnResize(int oldWidth, int oldHeight, int newWidth, int newHeight);
        unsafe void Render(uint* dst, int width, int height, ref AimpVisualData vd, ref AlchemyAudioMetrics m, float effectAlpha, Random rng);
    }

    // 1. Authentic WMP AtomBalls (draw.ts:738-971):
    // ONE point-reflected translucent pearl orb pair + razor-thin halo + 5-frame beat lightning bolt!
    internal sealed class AtomBallsEffect : IAlchemyDrawEffect
    {
        private readonly BallShadeCache _ballCache;
        private readonly AlchemyColorFader _colorA;
        private readonly AlchemyColorFader _colorB;
        private readonly AlchemyColorFader _ramp = new AlchemyColorFader(0xFFFFFFFFu, 0xFFFFFFFFu, 10);

        private float _x, _y, _vx, _vy;
        private float _baseR;
        private float _radius;
        private float _springV;
        private float _damping;
        private int _flashFrames;
        private bool _invertColors;
        private int _boltSegments;

        public AlchemyEffectKind Kind { get { return AlchemyEffectKind.AtomBalls; } }
        public string DisplayName { get { return "Atom Balls"; } }

        public AtomBallsEffect(BallShadeCache ballCache, Random rng)
        {
            _ballCache = ballCache;
            _colorA = new AlchemyColorFader(50, rng);
            _colorB = new AlchemyColorFader(50, rng);
            Randomize(960, 540, rng, false, 0);
        }

        public void Randomize(int width, int height, Random rng, bool useShowcaseColors, int showcaseIndex)
        {
            float resScale = Math.Max(0.85f, height / 420.0f);
            _x = width * (0.16f + (float)rng.NextDouble() * 0.24f);
            _y = height * (0.20f + (float)rng.NextDouble() * 0.60f);
            _vx = ((float)rng.NextDouble() * 4.5f + 2.0f) * resScale * (rng.Next(2) == 0 ? 1f : -1f);
            _vy = ((float)rng.NextDouble() * 4.5f + 2.0f) * resScale * (rng.Next(2) == 0 ? 1f : -1f);

            // Authentic compact WMP radius (9..30 scaled gently by resolution -> ~12..36px at 540p)
            _baseR = (9f + (float)rng.NextDouble() * 18f) * resScale;
            _radius = _baseR;
            _springV = 0f;
            _damping = 0.55f + (float)rng.NextDouble() * 0.32f;
            _flashFrames = 0;
            _invertColors = false;
            _boltSegments = 1 + rng.Next(5);

            if (useShowcaseColors)
            {
                uint cA, cB;
                AlchemyColor.GetShowcaseColors(showcaseIndex, out cA, out cB);
                _colorA.Reset(cA, AlchemyColor.RandomRgb(rng), 60, 1, rng);
                _colorB.Reset(cB, AlchemyColor.RandomRgb(rng), 75, 1, rng);
            }
            else
            {
                _colorA.Reset(AlchemyColor.RandomRgb(rng), AlchemyColor.RandomRgb(rng), 45 + rng.Next(55), 1, rng);
                _colorB.Reset(AlchemyColor.RandomRgb(rng), AlchemyColor.RandomRgb(rng), 45 + rng.Next(55), 1, rng);
            }
        }

        public void OnResize(int oldWidth, int oldHeight, int newWidth, int newHeight)
        {
            if (oldWidth > 0 && oldHeight > 0)
            {
                float sx = newWidth / (float)oldWidth;
                float sy = newHeight / (float)oldHeight;
                _x *= sx;
                _y *= sy;
                _vx *= sx;
                _vy *= sy;
                _baseR *= sy;
                _radius *= sy;
            }
            float margin = Math.Max(14f, _baseR * 1.1f);
            if (_x < margin) _x = margin;
            else if (_x > newWidth - margin) _x = Math.Max(margin, newWidth - margin);
            if (_y < margin) _y = margin;
            else if (_y > newHeight - margin) _y = Math.Max(margin, newHeight - margin);
        }

        public unsafe void Render(uint* dst, int width, int height, ref AimpVisualData vd, ref AlchemyAudioMetrics m, float effectAlpha, Random rng)
        {
            if (effectAlpha <= 0.01f) return;

            float resScale = Math.Max(0.85f, height / 420.0f);
            float bass = Math.Max(0.15f, m.Bass);

            // Authentic WMP friction = 0.8 + random bass kick on non-bounce frames
            _vx *= 0.86f;
            _vy *= 0.86f;

            float kick = (1.6f + bass * 4.2f) * resScale;
            bool bouncedX = false;
            bool bouncedY = false;

            _x += _vx;
            _y += _vy;

            float margin = Math.Max(14f, _baseR * 1.1f);
            if (_x < margin) { _x = margin; _vx = Math.Abs(_vx) + kick * 0.4f; bouncedX = true; }
            else if (_x > width - margin) { _x = width - margin; _vx = -Math.Abs(_vx) - kick * 0.4f; bouncedX = true; }

            if (_y < margin) { _y = margin; _vy = Math.Abs(_vy) + kick * 0.4f; bouncedY = true; }
            else if (_y > height - margin) { _y = height - margin; _vy = -Math.Abs(_vy) - kick * 0.4f; bouncedY = true; }

            if (!bouncedX) _vx += (rng.Next(2) == 0 ? 1f : -1f) * kick * 0.65f;
            if (!bouncedY) _vy += (rng.Next(2) == 0 ? 1f : -1f) * kick * 0.65f;

            float maxV = 12f * resScale;
            if (_vx > maxV) _vx = maxV; else if (_vx < -maxV) _vx = -maxV;
            if (_vy > maxV) _vy = maxV; else if (_vy < -maxV) _vy = -maxV;

            // Spring-damper radius driven by bass
            _springV += (_baseR - _radius) * 0.45f;
            _springV = (0.8f * bass * resScale + _springV) * _damping;
            _radius += _springV;
            if (_radius < 6f) _radius = 6f;
            else if (_radius > _baseR * 1.9f) _radius = _baseR * 1.9f;

            int rBase = Math.Max(5, (int)Math.Round(_radius * Math.Max(0.45f, 0.45f + bass * 0.55f)));
            float alpha = Math.Max(0.42f, Math.Min(1.0f, bass));

            if (m.Beat || m.KickOnset)
            {
                _flashFrames = 5;
                _invertColors = !_invertColors;
                alpha = 0.42f;
            }

            _colorA.Step(1.0f, rng);
            _colorB.Step(1.0f, rng);

            uint bodyCol = _invertColors ? AlchemyColor.InvertRgb(_colorA.Current) : _colorA.Current;
            uint haloCol = _colorB.Current;

            int bx = (int)Math.Round(_x);
            int by = (int)Math.Round(_y);
            int mx = width - 1 - bx;
            int my = height - 1 - by;

            // Authentic WMP: waveform lightning bolt fires ONLY during the 5 flash frames on beat!
            if (_flashFrames > 0)
            {
                _ramp.Reset(bodyCol, haloCol, 1, _boltSegments, rng);
                int boltAlpha = (int)(effectAlpha * 256f * (_flashFrames / 5.0f));
                AlchemyPen.DrawJaggedLine(
                    dst, width, height,
                    bx, by, mx, my,
                    vd.WaveForm, 2,
                    46f * resScale, 420, 0, 2f,
                    true, false,
                    _ramp, 1, 77, boltAlpha);
            }

            int r1 = _flashFrames > 0 ? (int)Math.Round(rBase * (1.0f + _flashFrames / 4.5f)) : rBase;
            _ballCache.DrawBall(dst, width, height, bx, by, r1, bodyCol, haloCol, alpha, effectAlpha);
            _ballCache.DrawBall(dst, width, height, mx, my, rBase, bodyCol, haloCol, alpha, effectAlpha);

            if (_flashFrames > 0) _flashFrames--;
        }
    }

    // 2. Authentic WMP SuperStar (draw.ts:525-613):
    // Pure coprime {n/k} star polygon chords via velvet Pen.DrawJaggedLine (ZERO tip balls, ZERO center ball!).
    internal sealed class SuperStarEffect : IAlchemyDrawEffect
    {
        private readonly AlchemyColorFader _colorA;
        private readonly AlchemyColorFader _colorB;
        private readonly AlchemyColorFader _ramp = new AlchemyColorFader(0xFFFFFFFFu, 0xFFFFFFFFu, 10);

        private float _scale;
        private int _divisions;
        private int _stepK;
        private float _maxSpin;
        private float _angle;
        private float _smoothR;
        private int _waveformSource;

        public AlchemyEffectKind Kind { get { return AlchemyEffectKind.SuperStar; } }
        public string DisplayName { get { return "Super Star"; } }

        public SuperStarEffect(Random rng)
        {
            _colorA = new AlchemyColorFader(90, rng);
            _colorB = new AlchemyColorFader(90, rng);
            Randomize(960, 540, rng, false, 0);
        }

        public void Randomize(int width, int height, Random rng, bool useShowcaseColors, int showcaseIndex)
        {
            _scale = 0.42f + (float)rng.NextDouble() * 0.48f;
            int r = rng.Next(12);
            int n = r + 3;
            if (n == 5 || n == 6) n += (rng.Next(3) == 0 ? 15 : 2);
            _divisions = n;
            _stepK = (n >> 1) + 1;
            if (n == 10 || n == 14) _stepK++;

            _maxSpin = ((float)rng.NextDouble() * 2f - 1f) * 0.14f;
            if (Math.Abs(_maxSpin) < 0.03f) _maxSpin = (_maxSpin >= 0f ? 0.045f : -0.045f);
            _angle = (float)(rng.NextDouble() * Math.PI * 2.0);
            _smoothR = height * 0.28f;
            _waveformSource = rng.Next(3);

            if (useShowcaseColors)
            {
                uint cA, cB;
                AlchemyColor.GetShowcaseColors(showcaseIndex, out cA, out cB);
                _colorA.Reset(cA, AlchemyColor.RandomRgb(rng), 80, 1, rng);
                _colorB.Reset(cB, AlchemyColor.RandomRgb(rng), 95, 1, rng);
            }
            else
            {
                _colorA.Reset(AlchemyColor.RandomRgb(rng), AlchemyColor.RandomRgb(rng), 65 + rng.Next(75), 1, rng);
                _colorB.Reset(AlchemyColor.RandomRgb(rng), AlchemyColor.RandomRgb(rng), 65 + rng.Next(75), 1, rng);
            }
        }

        public void SetStarShape(int divisions, float scale)
        {
            _divisions = divisions;
            _stepK = (divisions >> 1) + 1;
            if (divisions == 10 || divisions == 14) _stepK++;
            _scale = scale;
        }

        public void OnResize(int oldWidth, int oldHeight, int newWidth, int newHeight)
        {
            if (oldHeight > 0)
                _smoothR *= (newHeight / (float)oldHeight);
        }

        public unsafe void Render(uint* dst, int width, int height, ref AimpVisualData vd, ref AlchemyAudioMetrics m, float effectAlpha, Random rng)
        {
            if (effectAlpha <= 0.01f) return;

            float cx = width * 0.5f;
            float cy = height * 0.5f;
            float resScale = Math.Max(0.7f, height / 480.0f);

            float targetR = Math.Max(0.22f, m.Bass) * (height * 0.48f) * _scale;
            _smoothR += (targetR - _smoothR) * 0.28f;

            float highBoost = m.HighOnset ? 0.35f : 0f;
            _angle += (0.16f + m.MidHigh + highBoost) * _maxSpin;
            if (_angle > Math.PI * 2.0) _angle -= (float)(Math.PI * 2.0);
            else if (_angle < 0f) _angle += (float)(Math.PI * 2.0);

            _colorA.Step(1.0f, rng);
            _colorB.Step(1.0f, rng);

            float stepAng = (float)((Math.PI * 2.0 / _divisions) * _stepK);
            float amp = 36f * resScale;
            int effA = (int)(effectAlpha * 256f);

            float x0 = cx + (float)Math.Cos(_angle) * _smoothR;
            float y0 = cy + (float)Math.Sin(_angle) * _smoothR;

            for (int i = 1; i <= _divisions; i++)
            {
                float a = _angle + stepAng * i;
                float x1 = cx + (float)Math.Cos(a) * _smoothR;
                float y1 = cy + (float)Math.Sin(a) * _smoothR;

                _ramp.Reset(_colorA.Current, _colorB.Current, 1, 3, rng);
                AlchemyPen.DrawJaggedLine(
                    dst, width, height,
                    x0, y0, x1, y1,
                    vd.WaveForm, _waveformSource,
                    amp, 50, 0, 2f,
                    true, false,
                    _ramp, 3, 128, effA);

                x0 = x1;
                y0 = y1;
            }
        }
    }

    // 3. Authentic WMP WonderWave (draw.ts:616-735):
    // Delicate rotating waveform diameter(s) — zero center ball, iconic occasional straight laser-fan!
    internal sealed class WonderWaveEffect : IAlchemyDrawEffect
    {
        private readonly AlchemyColorFader _colorA;
        private readonly AlchemyColorFader _colorB;
        private readonly AlchemyColorFader _ramp = new AlchemyColorFader(0xFFFFFFFFu, 0xFFFFFFFFu, 10);

        private int _renderMode;
        private int _points;
        private int _sinLoops;
        private int _scaleMode;
        private float _scalePct;
        private float _spin;
        private int _spinMode;
        private bool _bassFlex;
        private bool _mirrored;
        private bool _crossLine;
        private int _crossMode;
        private float _crossOffset;
        private float _rotation;
        private float _rotation2;
        private int _waveSource;

        public AlchemyEffectKind Kind { get { return AlchemyEffectKind.WonderWave; } }
        public string DisplayName { get { return "Wonder Wave"; } }

        public WonderWaveEffect(Random rng)
        {
            _colorA = new AlchemyColorFader(85, rng);
            _colorB = new AlchemyColorFader(85, rng);
            Randomize(960, 540, rng, false, 0);
        }

        public void Randomize(int width, int height, Random rng, bool useShowcaseColors, int showcaseIndex)
        {
            // Prefer silky mode 1 or 2 (and occasional mode 0 gossamer)
            int rm = rng.Next(100);
            _renderMode = rm < 10 ? 0 : (rm < 55 ? 1 : 2);
            _points = 48 + rng.Next(192);
            _sinLoops = 1 + rng.Next(4);
            _scaleMode = rng.Next(100) < 65 ? 0 : (rng.Next(2) + 1);

            // 22% chance of iconic WMP thin laser-fan look (ScalePct ~ 0.025) as in ref_v2_authentic_dll.png
            if (rng.Next(100) < 22)
                _scalePct = 0.022f + (float)rng.NextDouble() * 0.015f;
            else
                _scalePct = 0.065f + (float)rng.NextDouble() * 0.165f;

            _spin = ((float)rng.NextDouble() * 2f - 1f) * 0.055f;
            if (Math.Abs(_spin) < 0.012f) _spin = (_spin >= 0f ? 0.020f : -0.020f);
            _spinMode = rng.Next(3);
            _bassFlex = rng.Next(2) == 0;
            _mirrored = rng.Next(100) < 35;
            _crossLine = rng.Next(100) < 42;
            _crossMode = rng.Next(3);
            _crossOffset = (float)(0.4 + rng.NextDouble() * 1.2);
            _rotation = (float)(rng.NextDouble() * Math.PI * 2.0);
            _rotation2 = _rotation + (float)(Math.PI * 0.5);
            _waveSource = rng.Next(3);

            if (useShowcaseColors)
            {
                uint cA, cB;
                AlchemyColor.GetShowcaseColors(showcaseIndex, out cA, out cB);
                _colorA.Reset(cA, AlchemyColor.RandomRgb(rng), 80, 1, rng);
                _colorB.Reset(cB, AlchemyColor.RandomRgb(rng), 95, 1, rng);
            }
            else
            {
                _colorA.Reset(AlchemyColor.RandomRgb(rng), AlchemyColor.RandomRgb(rng), 65 + rng.Next(75), 1, rng);
                _colorB.Reset(AlchemyColor.RandomRgb(rng), AlchemyColor.RandomRgb(rng), 65 + rng.Next(75), 1, rng);
            }
        }

        public void ConfigureClassicLaserFan(Random rng, int showcaseIndex)
        {
            _renderMode = 2;
            _points = 120;
            _sinLoops = 2;
            _scaleMode = 0;
            _scalePct = 0.032f;
            _spin = 0.032f;
            _spinMode = 1;
            _bassFlex = false;
            _mirrored = false;
            _crossLine = true;
            _crossMode = 0;
            _rotation = 0.35f;
            _rotation2 = -0.35f;
            uint cA, cB;
            AlchemyColor.GetShowcaseColors(showcaseIndex, out cA, out cB);
            _colorA.Reset(cA, AlchemyColor.RandomRgb(rng), 85, 1, rng);
            _colorB.Reset(cB, AlchemyColor.RandomRgb(rng), 95, 1, rng);
        }

        public void ConfigureLiquidWave(Random rng, int showcaseIndex)
        {
            _renderMode = 2;
            _points = 128;
            _sinLoops = 2;
            _scaleMode = 0;
            _scalePct = 0.13f;
            _spin = 0.022f;
            _spinMode = 1;
            _bassFlex = false;
            _mirrored = true;
            _crossLine = true;
            _crossMode = 0;
            _rotation = 0.40f;
            _rotation2 = 1.95f;
            uint cA, cB;
            AlchemyColor.GetShowcaseColors(showcaseIndex, out cA, out cB);
            _colorA.Reset(cA, AlchemyColor.RandomRgb(rng), 85, 1, rng);
            _colorB.Reset(cB, AlchemyColor.RandomRgb(rng), 95, 1, rng);
        }

        public void OnResize(int oldWidth, int oldHeight, int newWidth, int newHeight)
        {
            // WonderWave coordinates are computed from center & diagonal each frame; preserve colors/angles intact
        }

        public unsafe void Render(uint* dst, int width, int height, ref AimpVisualData vd, ref AlchemyAudioMetrics m, float effectAlpha, Random rng)
        {
            if (effectAlpha <= 0.01f) return;

            float cx = width * 0.5f;
            float cy = height * 0.5f;
            float diag = (float)Math.Sqrt(width * width + height * height);
            float bass = Math.Max(0.22f, m.Bass);

            _colorA.Step(1.0f, rng);
            _colorB.Step(1.0f, rng);

            float len = diag * (_bassFlex ? Math.Max(0.38f, bass) : 1.0f);
            float amp = _scalePct * height;
            int effA = (int)(effectAlpha * 256f);

            // blendAmt = 0.1f (26/256) matches authentic WMP WonderWave silky ribbon glow
            _ramp.Reset(_colorB.Current, _colorA.Current, 1, _sinLoops * 2, rng);
            AlchemyPen.DrawDiameter(
                dst, width, height,
                cx, cy, _rotation + (float)(Math.PI * 0.5), len,
                vd.WaveForm, _waveSource,
                amp, _points, _scaleMode, _sinLoops,
                true, _mirrored,
                _ramp, _renderMode, 26, effA);

            if (_crossLine)
            {
                float a2;
                if (_crossMode == 0) a2 = _rotation2 + (float)(Math.PI * 0.5);
                else if (_crossMode == 1) a2 = _rotation + _crossOffset;
                else a2 = _rotation + (float)Math.PI;

                _ramp.Reset(_colorA.Current, _colorB.Current, 1, _sinLoops * 2, rng);
                AlchemyPen.DrawDiameter(
                    dst, width, height,
                    cx, cy, a2, len * 0.96f,
                    vd.WaveForm, _waveSource == 0 ? 1 : 0,
                    amp * 0.90f, _points, _scaleMode, _sinLoops,
                    true, _mirrored,
                    _ramp, _renderMode, 26, effA);
            }

            float delta;
            if (_spinMode == 0) delta = (0.12f + bass * bass) * _spin;
            else if (_spinMode == 1) delta = (0.20f + bass) * _spin;
            else delta = _spin;

            _rotation += delta;
            _rotation2 -= delta * 0.85f;
        }
    }

    // 4. Organic WMP-aesthetic SilkLissajous (harmonograph / stereo Lissajous silk curves):
    // Uses pure-lerp AlchemyPen ink + moody AlchemyColorFader (zero neon!), gently shifting harmonic ratios on snare/hi-hat hits.
    internal sealed class SilkLissajousEffect : IAlchemyDrawEffect
    {
        private static readonly float[] _ratioA = new float[] { 3f, 4f, 5f, 7f, 5f };
        private static readonly float[] _ratioB = new float[] { 2f, 3f, 4f, 5f, 3f };

        private readonly AlchemyColorFader _colorA;
        private readonly AlchemyColorFader _colorB;
        private readonly AlchemyColorFader _ramp = new AlchemyColorFader(0xFFFFFFFFu, 0xFFFFFFFFu, 10);

        private int _ratioIdx;
        private float _curFreqA;
        private float _curFreqB;
        private float _phase;
        private float _phaseSpeed;
        private float _rotAngle;
        private float _rotSpeed;
        private float _scale;
        private int _shiftCooldown;

        public AlchemyEffectKind Kind { get { return AlchemyEffectKind.SilkLissajous; } }
        public string DisplayName { get { return "Silk Lissajous"; } }

        public SilkLissajousEffect(Random rng)
        {
            _colorA = new AlchemyColorFader(90, rng);
            _colorB = new AlchemyColorFader(90, rng);
            Randomize(960, 540, rng, false, 5);
        }

        public void Randomize(int width, int height, Random rng, bool useShowcaseColors, int showcaseIndex)
        {
            _ratioIdx = rng.Next(_ratioA.Length);
            _curFreqA = _ratioA[_ratioIdx];
            _curFreqB = _ratioB[_ratioIdx];
            _phase = (float)(rng.NextDouble() * Math.PI * 2.0);
            _phaseSpeed = (0.018f + (float)rng.NextDouble() * 0.024f) * (rng.Next(2) == 0 ? 1f : -1f);
            _rotAngle = (float)(rng.NextDouble() * Math.PI * 2.0);
            _rotSpeed = (0.006f + (float)rng.NextDouble() * 0.012f) * (rng.Next(2) == 0 ? 1f : -1f);
            _scale = 0.24f + (float)rng.NextDouble() * 0.11f;
            _shiftCooldown = 0;

            if (useShowcaseColors)
            {
                uint cA, cB;
                AlchemyColor.GetShowcaseColors(showcaseIndex, out cA, out cB);
                _colorA.Reset(cA, AlchemyColor.RandomRgb(rng), 85, 1, rng);
                _colorB.Reset(cB, AlchemyColor.RandomRgb(rng), 100, 1, rng);
            }
            else
            {
                _colorA.Reset(AlchemyColor.RandomRgb(rng), AlchemyColor.RandomRgb(rng), 70 + rng.Next(80), 1, rng);
                _colorB.Reset(AlchemyColor.RandomRgb(rng), AlchemyColor.RandomRgb(rng), 70 + rng.Next(80), 1, rng);
            }
        }

        public void OnResize(int oldWidth, int oldHeight, int newWidth, int newHeight)
        {
            // Normalized geometry scales automatically to viewport dimensions; preserve colors, phase, and ratios
        }

        public unsafe void Render(uint* dst, int width, int height, ref AimpVisualData vd, ref AlchemyAudioMetrics m, float effectAlpha, Random rng)
        {
            if (effectAlpha <= 0.01f || vd.WaveForm == null || vd.WaveForm.Length < 1024) return;

            if (_shiftCooldown > 0) _shiftCooldown--;
            if ((m.SnareOnset || m.HighOnset) && _shiftCooldown == 0)
            {
                _ratioIdx = (_ratioIdx + 1) % _ratioA.Length;
                _shiftCooldown = 18;
            }

            // Smoothly morph harmonic frequencies so the silk curve glides organically
            float targetA = _ratioA[_ratioIdx];
            float targetB = _ratioB[_ratioIdx];
            _curFreqA += (targetA - _curFreqA) * 0.06f;
            _curFreqB += (targetB - _curFreqB) * 0.06f;

            _phase += _phaseSpeed * (0.7f + 0.9f * m.Energy);
            _rotAngle += _rotSpeed * (0.6f + 1.1f * m.MidHigh);

            _colorA.Step(1.0f, rng);
            _colorB.Step(1.0f, rng);

            float cx = width * 0.5f;
            float cy = height * 0.5f;
            float minDim = Math.Min(width, height);
            float rxBase = minDim * (_scale * 1.18f) * (0.76f + 0.28f * Math.Max(0.20f, m.Bass));
            float ryBase = minDim * (_scale * 1.02f) * (0.76f + 0.28f * Math.Max(0.20f, m.Bass));
            float cosR = (float)Math.Cos(_rotAngle);
            float sinR = (float)Math.Sin(_rotAngle);

            const int steps = 128;
            const double twoPi = Math.PI * 2.0;
            int effA = (int)(effectAlpha * 195f);

            _ramp.Reset(_colorA.Current, _colorB.Current, steps, 4, rng);
            int prevX1 = 0, prevY1 = 0;

            for (int i = 0; i <= steps; i++)
            {
                double u = (i / (double)steps) * twoPi;
                int wIdx = (int)((i * 511L) / steps) & 511;
                float wl = vd.WaveForm[wIdx];
                float wr = vd.WaveForm[512 + wIdx];

                float modL = 1.0f + 0.16f * wl;
                float modR = 1.0f + 0.16f * wr;

                // Single graceful translucent harmonograph silk curve (preserves rich obsidian negative space)
                float lx = (float)Math.Sin(_curFreqA * u + _phase) * modL;
                float ly = (float)Math.Sin(_curFreqB * u) * modR;
                float px = lx * cosR - ly * sinR;
                float py = lx * sinR + ly * cosR;
                int x1 = (int)Math.Round(cx + px * rxBase);
                int y1 = (int)Math.Round(cy + py * ryBase);

                uint col = _ramp.Current;
                if (i > 0)
                {
                    AlchemyPen.DrawLine(dst, width, height, prevX1, prevY1, x1, y1, col, 2, 56, effA);
                }

                prevX1 = x1;
                prevY1 = y1;
                _ramp.StepDiscrete();
            }
        }
    }

    // Gentle, strictly kick-driven non-cumulative output zoom spring.
    // Rests strictly at 1.0f with no audio (zero unmotivated idle breathing), cushioned ~30ms attack & ~180ms release,
    // capped at a subtle 2.5%-4.5% max zoom so there is never an alarming 1-frame jump-scare.
    internal sealed class BassBounceSpring
    {
        private float _maxJump = 0.032f;
        private float _zoom = 1.0f;
        private float _zoomTarget = 1.0f;

        public float Zoom { get { return _zoom; } }

        public void Randomize(Random rng)
        {
            _maxJump = 0.025f + (float)rng.NextDouble() * 0.020f; // 2.5%..4.5% subtle max zoom
        }

        public void ResetFlat()
        {
            _zoom = 1.0f;
            _zoomTarget = 1.0f;
        }

        // Cushioned musical kick target (never teleports _zoom in 1 frame).
        public void TriggerKick(bool active, float kickStrength, float maxZoomPct)
        {
            if (!active || kickStrength <= 0f || maxZoomPct <= 0f) return;
            if (kickStrength > 1f) kickStrength = 1f;
            float cap = _maxJump < maxZoomPct ? _maxJump : maxZoomPct;
            if (cap > 0.045f) cap = 0.045f;
            float target = 1.0f - (kickStrength * cap);
            if (target < 0.955f) target = 0.955f;
            if (target < _zoomTarget) _zoomTarget = target;
        }

        // Smooth display-rate spring update (~30ms cushioned attack, ~180ms smooth release, strictly 1.0f at rest).
        public void UpdateDisplayRate(float dtSec, bool active)
        {
            if (dtSec < 0.001f) dtSec = 0.001f;
            else if (dtSec > 0.1f) dtSec = 0.1f;

            if (!active)
                _zoomTarget = 1.0f;

            // Relax target smoothly back toward 1.0f (~180ms release)
            float releaseAlpha = 1.0f - (float)Math.Exp(-dtSec * 5.5);
            _zoomTarget += (1.0f - _zoomTarget) * releaseAlpha;

            // Smooth _zoom toward _zoomTarget with cushioned ~30ms attack / ~180ms release
            float followAlpha = (_zoomTarget < _zoom)
                ? (1.0f - (float)Math.Exp(-dtSec * 32.0))
                : releaseAlpha;
            _zoom += (_zoomTarget - _zoom) * followAlpha;

            if (_zoom < 0.955f) _zoom = 0.955f;
            else if (_zoom > 1.0f) _zoom = 1.0f;

            if ((1.0f - _zoom) < 0.0004f && (1.0f - _zoomTarget) < 0.0004f)
            {
                _zoom = 1.0f;
                _zoomTarget = 1.0f;
            }
        }
    }
}
