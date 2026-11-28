using System;

namespace AlchemyWallpaper.Core.Alchemy
{
    public enum AlchemyEffectKind
    {
        AtomBalls = 0,
        SuperStar = 1,
        WonderWave = 2,
        BassBounce = 3,
        ShiftOScope = 4
    }

    public struct AlchemyAudioMetrics
    {
        public float Bass;
        public float Mid;
        public float High;
        public float PeakL;
        public float PeakR;
        public float Energy;
        public bool Beat;
        public bool BigBeat;
    }

    // Fast unsafe BGRA32 drawing primitives (velvet glowing brushes, waveform ribbons, shaded Alchemy orbs).
    // Strictly guard-banded to [2, w-3] x [2, h-3] — zero out-of-bounds memory writes across all resolutions.
    internal static unsafe class AlchemyPen
    {
        public static void Brush(uint* dst, int w, int h, int x, int y, uint col, int mode, int blend256)
        {
            if (x < 2 || x >= w - 2 || y < 2 || y >= h - 2) return;

            int idx = y * w + x;
            dst[idx] = AlchemyColor.LuminousBlend(dst[idx], col, Math.Min(256, blend256 + 48));

            int crossA = (blend256 * 175) >> 8;
            dst[idx - 1] = AlchemyColor.LuminousBlend(dst[idx - 1], col, crossA);
            dst[idx + 1] = AlchemyColor.LuminousBlend(dst[idx + 1], col, crossA);
            dst[idx - w] = AlchemyColor.LuminousBlend(dst[idx - w], col, crossA);
            dst[idx + w] = AlchemyColor.LuminousBlend(dst[idx + w], col, crossA);

            if (mode >= 2)
            {
                int diagA = (blend256 * 105) >> 8;
                dst[idx - w - 1] = AlchemyColor.LuminousBlend(dst[idx - w - 1], col, diagA);
                dst[idx - w + 1] = AlchemyColor.LuminousBlend(dst[idx - w + 1], col, diagA);
                dst[idx + w - 1] = AlchemyColor.LuminousBlend(dst[idx + w - 1], col, diagA);
                dst[idx + w + 1] = AlchemyColor.LuminousBlend(dst[idx + w + 1], col, diagA);

                if (mode >= 3)
                {
                    int outerA = (blend256 * 55) >> 8;
                    dst[idx - 2] = AlchemyColor.LuminousBlend(dst[idx - 2], col, outerA);
                    dst[idx + 2] = AlchemyColor.LuminousBlend(dst[idx + 2], col, outerA);
                    dst[idx - w - w] = AlchemyColor.LuminousBlend(dst[idx - w - w], col, outerA);
                    dst[idx + w + w] = AlchemyColor.LuminousBlend(dst[idx + w + w], col, outerA);
                }
            }
        }

        public static void DrawLine(uint* dst, int w, int h, int x0, int y0, int x1, int y1, uint colA, uint colB, int mode, int blend256)
        {
            int dx = Math.Abs(x1 - x0);
            int dy = Math.Abs(y1 - y0);
            int steps = dx > dy ? dx : dy;
            if (steps <= 0)
            {
                Brush(dst, w, h, x0, y0, colA, mode, blend256);
                return;
            }
            if (steps > 4096) steps = 4096;

            float fx = x0;
            float fy = y0;
            float incX = (x1 - x0) / (float)steps;
            float incY = (y1 - y0) / (float)steps;
            float invSteps = 256f / steps;

            // Step by 1px for razor-crisp ribbons
            for (int s = 0; s <= steps; s++)
            {
                uint c = AlchemyColor.Lerp256(colA, colB, (int)(s * invSteps));
                Brush(dst, w, h, (int)fx, (int)fy, c, mode, blend256);
                fx += incX;
                fy += incY;
            }
        }

        // Authentic WMP Alchemy DrawJaggedLine: audio-modulated perpendicular waveform displacement along chord
        public static void DrawJaggedLine(
            uint* dst, int w, int h,
            float x0, float y0, float x1, float y1,
            float[] waveForm, int waveOffset,
            float amplitude, int segments, float loops,
            bool mirrored, uint colA, uint colB, int mode, int blend256)
        {
            if (segments < 8) segments = 8;
            if (segments > 256) segments = 256;

            float dx = x1 - x0;
            float dy = y1 - y0;
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len < 2f) return;

            // Unit perpendicular vector
            float nx = -dy / len;
            float ny = dx / len;

            int prevXp = 0, prevYp = 0;
            int prevXm = 0, prevYm = 0;
            float invSeg = 1f / segments;

            for (int i = 0; i <= segments; i++)
            {
                float t = i * invSeg;
                float bx = x0 + dx * t;
                float by = y0 + dy * t;

                // Folded symmetric waveform index (classic Alchemy symmetry)
                float fold = t <= 0.5f ? (t * 2f) : ((1f - t) * 2f);
                int wIdx = waveOffset + ((int)(fold * 511f) & 511);
                float sample = waveForm[wIdx];

                float env = (float)Math.Abs(Math.Sin(loops * t * Math.PI));
                float disp = amplitude * sample * env;

                int xp = (int)(bx + nx * disp);
                int yp = (int)(by + ny * disp);
                uint segCol = AlchemyColor.Lerp256(colA, colB, (int)(t * 256f));

                if (i > 0)
                {
                    uint prevCol = AlchemyColor.Lerp256(colA, colB, (int)((i - 1) * invSeg * 256f));
                    DrawLine(dst, w, h, prevXp, prevYp, xp, yp, prevCol, segCol, mode, blend256);
                }
                prevXp = xp;
                prevYp = yp;

                if (mirrored)
                {
                    int xm = (int)(bx - nx * disp);
                    int ym = (int)(by - ny * disp);
                    if (i > 0)
                    {
                        uint prevCol = AlchemyColor.Lerp256(colB, colA, (int)((i - 1) * invSeg * 256f));
                        uint curCol = AlchemyColor.Lerp256(colB, colA, (int)(t * 256f));
                        DrawLine(dst, w, h, prevXm, prevYm, xm, ym, prevCol, curCol, mode, blend256);
                    }
                    prevXm = xm;
                    prevYm = ym;
                }
            }
        }

        // Authentic WMP Alchemy shaded translucent glowing orb (drawBall)
        public static void DrawShadedOrb(uint* dst, int w, int h, float cx, float cy, float radius, uint bodyCol, uint haloCol)
        {
            if (radius < 2f) return;
            if (radius > 220f) radius = 220f;

            float haloExt = Math.Max(3.2f, radius * 0.18f);
            float outerR = radius + haloExt;
            int minX = Math.Max(2, (int)Math.Floor(cx - outerR));
            int maxX = Math.Min(w - 3, (int)Math.Ceiling(cx + outerR));
            int minY = Math.Max(2, (int)Math.Floor(cy - outerR));
            int maxY = Math.Min(h - 3, (int)Math.Ceiling(cy + outerR));
            if (minX > maxX || minY > maxY) return;

            float r2 = radius * radius;
            float invR = 1f / radius;
            float invHalo = (float)(Math.PI / haloExt);

            // Offset specular highlight (upper-left classic glass orb sheen)
            float specX = cx - radius * 0.30f;
            float specY = cy - radius * 0.32f;
            float specInvR2 = 1f / Math.Max(4f, (radius * 0.38f) * (radius * 0.38f));

            for (int y = minY; y <= maxY; y++)
            {
                float dy = y - cy;
                float dy2 = dy * dy;
                int row = y * w;

                for (int x = minX; x <= maxX; x++)
                {
                    float dx = x - cx;
                    float dist2 = dx * dx + dy2;

                    // Authentic signed depth d = (r^2 - dist^2) / r
                    float d = (r2 - dist2) * invR;
                    if (d <= -haloExt) continue;

                    uint cur = dst[row + x];

                    if (d >= 0.5f)
                    {
                        float dn = d * invR;
                        if (dn > 1f) dn = 1f;
                        // Translucent core: brighter near rim, deeper translucent sapphire/body inside
                        float rimFactor = (float)Math.Cos(dn * dn * (Math.PI * 0.46));
                        int bodyAlpha = (int)(75f + 145f * rimFactor);
                        cur = AlchemyColor.LuminousBlend(cur, bodyCol, bodyAlpha);

                        // Subtle glass orb specular core
                        float sdx = x - specX;
                        float sdy = y - specY;
                        float sd2 = (sdx * sdx + sdy * sdy) * specInvR2;
                        if (sd2 < 1f)
                        {
                            float sp = (1f - sd2);
                            int specA = (int)(sp * sp * 165f);
                            cur = AlchemyColor.LuminousBlend(cur, 0xFFF2FBFFu, specA);
                        }
                    }

                    // Glowing rim halo ring where |d| < haloExt
                    float ad = Math.Abs(d);
                    if (ad < haloExt)
                    {
                        float g = 0.5f * ((float)Math.Cos(ad * invHalo) + 1f);
                        int haloA = (int)(g * 230f);
                        cur = AlchemyColor.LuminousBlend(cur, haloCol, haloA);
                    }

                    dst[row + x] = cur | 0xFF000000u;
                }
            }
        }
    }

    // Base interface for pure-C# foreground audio-reactive effects.
    internal interface IAlchemyEffect
    {
        void Reset(int width, int height, Random rng);
        unsafe void Render(uint* dst, int width, int height, ref AimpVisualData vd, ref AlchemyAudioMetrics m, AlchemyPalette palette, float dtFrames);
    }

    // 1. AtomBalls: Bouncing point-reflected luminous glass orbs connected by stereo waveform lightning!
    internal sealed class AtomBallsEffect : IAlchemyEffect
    {
        private float _x1, _y1, _vx1, _vy1;
        private float _x2, _y2, _vx2, _vy2;
        private float _radius1;
        private float _radius2;
        private float _flashFrames;
        private bool _invertColors;
        private float _phase;
        private Random _rng = new Random(1337);

        public void Reset(int width, int height, Random rng)
        {
            _rng = rng;
            _x1 = width * (0.24f + (float)rng.NextDouble() * 0.16f);
            _y1 = height * (0.28f + (float)rng.NextDouble() * 0.20f);
            _vx1 = (width * 0.0055f) * (rng.Next(2) == 0 ? 1f : -1f);
            _vy1 = (height * 0.0062f) * (rng.Next(2) == 0 ? 1f : -1f);

            _x2 = width * (0.34f + (float)rng.NextDouble() * 0.16f);
            _y2 = height * (0.62f + (float)rng.NextDouble() * 0.16f);
            _vx2 = (width * 0.0042f) * (rng.Next(2) == 0 ? 1f : -1f);
            _vy2 = (height * 0.0050f) * (rng.Next(2) == 0 ? 1f : -1f);

            _radius1 = height * 0.075f;
            _radius2 = height * 0.050f;
            _flashFrames = 0f;
            _invertColors = false;
            _phase = 0f;
        }

        public unsafe void Render(uint* dst, int width, int height, ref AimpVisualData vd, ref AlchemyAudioMetrics m, AlchemyPalette palette, float dtFrames)
        {
            _phase += 0.045f * dtFrames;

            float padX = width * 0.10f;
            float padY = height * 0.12f;
            float kickScale = width * 0.0045f;

            // Bass-driven kicks with gentle orbital drift + friction
            float energyDrive = 0.25f + m.Bass * 1.15f;
            _vx1 += ((float)Math.Cos(_phase * 1.17f) * 0.45f + (m.Beat ? ((float)_rng.NextDouble() - 0.5f) * 2.2f : 0f)) * kickScale * energyDrive * dtFrames;
            _vy1 += ((float)Math.Sin(_phase * 0.89f) * 0.45f + (m.Beat ? ((float)_rng.NextDouble() - 0.5f) * 2.2f : 0f)) * kickScale * energyDrive * dtFrames;

            _vx2 += ((float)Math.Sin(_phase * 0.73f) * 0.40f) * kickScale * energyDrive * dtFrames;
            _vy2 += ((float)Math.Cos(_phase * 1.31f) * 0.40f) * kickScale * energyDrive * dtFrames;

            float damp = (float)Math.Pow(0.965, dtFrames);
            _vx1 *= damp; _vy1 *= damp;
            _vx2 *= damp; _vy2 *= damp;

            // Clamp velocity so orbs glide gracefully
            float maxV = width * 0.015f;
            _vx1 = Clamp(_vx1, -maxV, maxV);
            _vy1 = Clamp(_vy1, -maxV, maxV);
            _vx2 = Clamp(_vx2, -maxV, maxV);
            _vy2 = Clamp(_vy2, -maxV, maxV);

            _x1 += _vx1 * dtFrames;
            _y1 += _vy1 * dtFrames;
            _x2 += _vx2 * dtFrames;
            _y2 += _vy2 * dtFrames;

            Bounce(ref _x1, ref _vx1, padX, width - padX);
            Bounce(ref _y1, ref _vy1, padY, height - padY);
            Bounce(ref _x2, ref _vx2, padX, width - padX);
            Bounce(ref _y2, ref _vy2, padY, height - padY);

            if (m.Beat)
            {
                _flashFrames = 6.0f;
                if (m.BigBeat) _invertColors = !_invertColors;
            }
            else if (_flashFrames > 0f)
            {
                _flashFrames = Math.Max(0f, _flashFrames - dtFrames);
            }

            float targetR1 = height * (0.055f + 0.068f * m.Bass + (_flashFrames > 0f ? 0.028f * (_flashFrames / 6f) : 0f));
            float targetR2 = height * (0.036f + 0.045f * m.Mid);
            float spring = Math.Min(1f, 0.22f * dtFrames);
            _radius1 += (targetR1 - _radius1) * spring;
            _radius2 += (targetR2 - _radius2) * spring;

            float mx1 = width - _x1;
            float my1 = height - _y1;
            float mx2 = width - _x2;
            float my2 = height - _y2;

            uint cA = _invertColors ? palette.ColorB : palette.ColorA;
            uint cB = _invertColors ? palette.ColorA : palette.ColorB;
            uint cAcc = palette.AccentColor;

            // Connecting stereo waveform lightning bolts between mirrored orbs
            float amp1 = height * (0.065f + 0.095f * (m.Energy + (_flashFrames > 0f ? 0.35f : 0f)));
            AlchemyPen.DrawJaggedLine(dst, width, height, _x1, _y1, mx1, my1, vd.WaveForm, 0, amp1, 64, 2f, true, cA, cB, 2, 185);

            // Secondary orbital ribbon linking pair 2
            float amp2 = height * (0.045f + 0.065f * m.Mid);
            AlchemyPen.DrawJaggedLine(dst, width, height, _x2, _y2, mx2, my2, vd.WaveForm, 512, amp2, 48, 3f, false, cB, cAcc, 1, 165);

            // Cross lightning flash on beat!
            if (_flashFrames > 0.5f)
            {
                AlchemyPen.DrawJaggedLine(dst, width, height, _x1, _y1, _x2, _y2, vd.WaveForm, 0, amp2 * 0.9f, 36, 2f, false, 0xFFE8FAFFu, cAcc, 1, 210);
                AlchemyPen.DrawJaggedLine(dst, width, height, mx1, my1, mx2, my2, vd.WaveForm, 512, amp2 * 0.9f, 36, 2f, false, 0xFFE8FAFFu, cA, 1, 210);
            }

            // Classic WMP Alchemy shaded glowing twin orbs
            AlchemyPen.DrawShadedOrb(dst, width, height, _x1, _y1, _radius1, cA, cB);
            AlchemyPen.DrawShadedOrb(dst, width, height, mx1, my1, _radius1, cB, cA);
            AlchemyPen.DrawShadedOrb(dst, width, height, _x2, _y2, _radius2, cAcc, cA);
            AlchemyPen.DrawShadedOrb(dst, width, height, mx2, my2, _radius2, cB, cAcc);
        }

        private static void Bounce(ref float pos, ref float vel, float min, float max)
        {
            if (pos < min) { pos = min; vel = Math.Abs(vel) * 0.92f + 0.5f; }
            else if (pos > max) { pos = max; vel = -Math.Abs(vel) * 0.92f - 0.5f; }
        }

        private static float Clamp(float v, float min, float max) { return v < min ? min : (v > max ? max : v); }
    }

    // 2. SuperStar: Layered rotating star polygons driven by bass radius + mid-high spin + jagged waveform edges!
    internal sealed class SuperStarEffect : IAlchemyEffect
    {
        private float _angleOuter;
        private float _angleInner;
        private float _smoothR;
        private int _points;
        private int _stepK;

        public void Reset(int width, int height, Random rng)
        {
            _angleOuter = (float)(rng.NextDouble() * Math.PI * 2.0);
            _angleInner = -_angleOuter * 0.5f;
            _smoothR = height * 0.30f;

            // Classic coprime star configurations: 5/2, 7/3, 7/4, 9/4, 11/5
            int[] choices = new int[] { 5, 7, 9, 11 };
            _points = choices[rng.Next(choices.Length)];
            _stepK = (_points >> 1) + 1;
            if (_points == 10 || _points == 14) _stepK++;
        }

        public unsafe void Render(uint* dst, int width, int height, ref AimpVisualData vd, ref AlchemyAudioMetrics m, AlchemyPalette palette, float dtFrames)
        {
            float cx = width * 0.5f;
            float cy = height * 0.5f;
            float minDim = Math.Min(width, height);

            // Spin accelerated by mid-high frequency energy
            _angleOuter += (0.011f + m.Mid * 0.030f + m.High * 0.022f) * dtFrames;
            _angleInner -= (0.016f + m.Bass * 0.026f) * dtFrames;

            if (m.BigBeat)
            {
                int[] choices = new int[] { 5, 7, 8, 9, 11 };
                _points = choices[(_points + 1) % choices.Length];
                _stepK = (_points == 8) ? 3 : ((_points >> 1) + 1);
            }

            float targetR = minDim * (0.24f + 0.22f * m.Bass + 0.08f * m.PeakL);
            _smoothR += (targetR - _smoothR) * Math.Min(1f, 0.24f * dtFrames);

            uint cA = palette.ColorA;
            uint cB = palette.ColorB;
            uint cAcc = palette.AccentColor;

            // Primary outer star polygon with jagged velvet waveform chords
            float stepAng = (float)(Math.PI * 2.0 / _points) * _stepK;
            float amp = minDim * (0.045f + 0.065f * m.Energy);

            float prevX = cx + (float)Math.Cos(_angleOuter) * _smoothR;
            float prevY = cy + (float)Math.Sin(_angleOuter) * _smoothR;

            for (int i = 1; i <= _points; i++)
            {
                float a = _angleOuter + stepAng * i;
                int specIdx = (i * 19) & 255;
                float rMod = _smoothR * (0.90f + 0.24f * vd.Spectrum[512 + specIdx]);
                float nx = cx + (float)Math.Cos(a) * rMod;
                float ny = cy + (float)Math.Sin(a) * rMod;

                uint col1 = palette.Sample((i - 1) / (float)_points);
                uint col2 = palette.Sample(i / (float)_points);
                AlchemyPen.DrawJaggedLine(dst, width, height, prevX, prevY, nx, ny, vd.WaveForm, (i & 1) == 0 ? 0 : 512, amp, 32, 2f, false, col1, col2, 3, 195);

                // Luminous star tip node
                AlchemyPen.DrawShadedOrb(dst, width, height, nx, ny, minDim * (0.016f + 0.012f * m.Bass), col2, cAcc);

                prevX = nx;
                prevY = ny;
            }

            // Secondary counter-rotating inner star
            int innerPts = 5;
            float innerR = _smoothR * 0.54f;
            float innerStep = (float)(Math.PI * 2.0 / innerPts) * 2f;
            float ix0 = cx + (float)Math.Cos(_angleInner) * innerR;
            float iy0 = cy + (float)Math.Sin(_angleInner) * innerR;
            for (int i = 1; i <= innerPts; i++)
            {
                float a = _angleInner + innerStep * i;
                float ix1 = cx + (float)Math.Cos(a) * innerR;
                float iy1 = cy + (float)Math.Sin(a) * innerR;
                AlchemyPen.DrawJaggedLine(dst, width, height, ix0, iy0, ix1, iy1, vd.WaveForm, 512, amp * 0.65f, 24, 1f, false, cB, cAcc, 2, 175);
                ix0 = ix1;
                iy0 = iy1;
            }

            // Glowing central plasma core
            AlchemyPen.DrawShadedOrb(dst, width, height, cx, cy, minDim * (0.032f + 0.036f * m.Bass), cA, cAcc);
        }
    }

    // 3. WonderWave: Iconic full-canvas rotating mirrored stereo oscilloscope ribbons (WMP 9 intended full amplitude!)
    internal sealed class WonderWaveEffect : IAlchemyEffect
    {
        private float _angleA;
        private float _angleB;
        private float _loops;

        public void Reset(int width, int height, Random rng)
        {
            _angleA = (float)(rng.NextDouble() * Math.PI);
            _angleB = _angleA + (float)(Math.PI * 0.5);
            _loops = 2.0f + rng.Next(2);
        }

        public unsafe void Render(uint* dst, int width, int height, ref AimpVisualData vd, ref AlchemyAudioMetrics m, AlchemyPalette palette, float dtFrames)
        {
            float cx = width * 0.5f;
            float cy = height * 0.5f;
            float diagHalf = (float)Math.Sqrt(cx * cx + cy * cy) * 0.94f;

            // Classic WonderWave spin proportional to bass^2 + smooth baseline glide
            float spinA = (0.008f + m.Bass * m.Bass * 0.045f + m.Mid * 0.012f) * dtFrames;
            float spinB = -(0.006f + m.Mid * m.Mid * 0.035f + m.High * 0.014f) * dtFrames;
            _angleA += spinA;
            _angleB += spinB;

            if (m.BigBeat)
                _loops = (_loops >= 3.5f) ? 2.0f : (_loops + 1.0f);

            float cosA = (float)Math.Cos(_angleA);
            float sinA = (float)Math.Sin(_angleA);
            float ax0 = cx - cosA * diagHalf;
            float ay0 = cy - sinA * diagHalf;
            float ax1 = cx + cosA * diagHalf;
            float ay1 = cy + sinA * diagHalf;

            float ampPrimary = height * (0.14f + 0.16f * m.Energy);
            AlchemyPen.DrawJaggedLine(dst, width, height, ax0, ay0, ax1, ay1, vd.WaveForm, 0, ampPrimary, 96, _loops, true, palette.ColorA, palette.ColorB, 3, 200);

            // CrossLine orthogonal / counter-rotating stereo right-channel ribbon
            float cosB = (float)Math.Cos(_angleB);
            float sinB = (float)Math.Sin(_angleB);
            float bx0 = cx - cosB * (diagHalf * 0.86f);
            float by0 = cy - sinB * (diagHalf * 0.86f);
            float bx1 = cx + cosB * (diagHalf * 0.86f);
            float by1 = cy + sinB * (diagHalf * 0.86f);

            float ampSecondary = height * (0.10f + 0.12f * m.Mid);
            AlchemyPen.DrawJaggedLine(dst, width, height, bx0, by0, bx1, by1, vd.WaveForm, 512, ampSecondary, 72, Math.Max(1f, _loops - 1f), true, palette.ColorB, palette.AccentColor, 2, 175);

            // Soft luminous node where the two chords cross
            float coreR = Math.Min(width, height) * (0.024f + 0.032f * m.Bass);
            AlchemyPen.DrawShadedOrb(dst, width, height, cx, cy, coreR, palette.ColorA, palette.AccentColor);
        }
    }

    // 4. BassBounce: Expanding beat-triggered concentric energy rings + radial spectrum plasma spikes
    internal sealed class BassBounceEffect : IAlchemyEffect
    {
        private const int MaxRings = 6;
        private readonly float[] _ringR = new float[MaxRings];
        private readonly float[] _ringAlpha = new float[MaxRings];
        private readonly uint[] _ringCol = new uint[MaxRings];
        private int _nextRing;
        private float _zoomPulse;
        private float _spin;
        private float _spawnCooldown;

        public void Reset(int width, int height, Random rng)
        {
            for (int i = 0; i < MaxRings; i++)
            {
                _ringR[i] = 0f;
                _ringAlpha[i] = 0f;
                _ringCol[i] = 0xFF40D0FFu;
            }
            _nextRing = 0;
            _zoomPulse = 0.25f;
            _spin = 0f;
            _spawnCooldown = 0f;
        }

        public unsafe void Render(uint* dst, int width, int height, ref AimpVisualData vd, ref AlchemyAudioMetrics m, AlchemyPalette palette, float dtFrames)
        {
            float cx = width * 0.5f;
            float cy = height * 0.5f;
            float minDim = Math.Min(width, height);
            float maxRingR = (float)Math.Sqrt(cx * cx + cy * cy) * 0.92f;

            _spin += (0.012f + m.Mid * 0.025f) * dtFrames;
            if (_spawnCooldown > 0f) _spawnCooldown -= dtFrames;

            if (m.Beat || _spawnCooldown <= 0f)
            {
                _ringR[_nextRing] = minDim * 0.06f;
                _ringAlpha[_nextRing] = m.BigBeat ? 1.0f : 0.82f;
                _ringCol[_nextRing] = (_nextRing & 1) == 0 ? palette.ColorA : palette.ColorB;
                _nextRing = (_nextRing + 1) % MaxRings;
                _spawnCooldown = m.Beat ? 12f : 26f;
            }

            if (m.BigBeat) _zoomPulse = 1.0f;
            else _zoomPulse *= (float)Math.Pow(0.92, dtFrames);

            // 1. Expanding concentric audio-rippled rings
            float ringSpeed = minDim * (0.0085f + 0.0065f * m.Bass);
            for (int rIdx = 0; rIdx < MaxRings; rIdx++)
            {
                if (_ringAlpha[rIdx] <= 0.02f) continue;

                _ringR[rIdx] += ringSpeed * dtFrames;
                _ringAlpha[rIdx] *= (float)Math.Pow(0.972, dtFrames);
                if (_ringR[rIdx] > maxRingR)
                {
                    _ringAlpha[rIdx] = 0f;
                    continue;
                }

                float rad = _ringR[rIdx];
                int segs = 72;
                int blend = (int)(_ringAlpha[rIdx] * 215f);
                uint colRing = _ringCol[rIdx];
                uint colRim = palette.AccentColor;
                float waveAmp = minDim * (0.022f + 0.032f * m.Energy);

                int prevX = 0, prevY = 0;
                for (int s = 0; s <= segs; s++)
                {
                    float t = s / (float)segs;
                    float ang = t * (float)(Math.PI * 2.0) + _spin * ((rIdx & 1) == 0 ? 1f : -1f);
                    float wVal = vd.WaveForm[(s * 7) & 511];
                    float rr = rad + wVal * waveAmp;
                    int px = (int)(cx + Math.Cos(ang) * rr);
                    int py = (int)(cy + Math.Sin(ang) * rr);
                    if (s > 0)
                    {
                        uint c1 = AlchemyColor.Lerp256(colRing, colRim, (int)(Math.Abs(Math.Sin(t * Math.PI * 2.0)) * 180f));
                        AlchemyPen.DrawLine(dst, width, height, prevX, prevY, px, py, colRing, c1, 2, blend);
                    }
                    prevX = px;
                    prevY = py;
                }
            }

            // 2. Radial spectrum flower spikes around pulsing core
            int spokes = 48;
            float baseR = minDim * (0.12f + 0.07f * m.Bass + 0.05f * _zoomPulse);
            float maxSpike = minDim * (0.24f + 0.12f * m.Energy);
            for (int i = 0; i < spokes; i++)
            {
                float t = i / (float)spokes;
                float ang = t * (float)(Math.PI * 2.0) + _spin;
                int bin = (i * 3) & 255;
                float mag = vd.Spectrum[512 + bin];
                float r0 = baseR * 0.85f;
                float r1 = baseR + mag * maxSpike;

                float cs = (float)Math.Cos(ang);
                float sn = (float)Math.Sin(ang);
                uint cTip = palette.Sample((float)Math.Abs(Math.Sin(t * Math.PI * 2.0 + _spin)));
                AlchemyPen.DrawLine(
                    dst, width, height,
                    (int)(cx + cs * r0), (int)(cy + sn * r0),
                    (int)(cx + cs * r1), (int)(cy + sn * r1),
                    palette.ColorA, cTip, 2, 190);
            }

            // 3. Central pulsing bass orb
            AlchemyPen.DrawShadedOrb(dst, width, height, cx, cy, baseR * 0.72f, palette.ColorB, palette.AccentColor);
        }
    }

    // 5. ShiftOScope: Dual-channel stereo Lissajous / phase oscilloscope trails with bright glowing nodes!
    internal sealed class ShiftOScopeEffect : IAlchemyEffect
    {
        private float _rotPhase;
        private float _nodeTravel;

        public void Reset(int width, int height, Random rng)
        {
            _rotPhase = (float)(rng.NextDouble() * Math.PI * 2.0);
            _nodeTravel = 0f;
        }

        public unsafe void Render(uint* dst, int width, int height, ref AimpVisualData vd, ref AlchemyAudioMetrics m, AlchemyPalette palette, float dtFrames)
        {
            float cx = width * 0.5f;
            float cy = height * 0.5f;
            float scaleX = width * (0.34f + 0.08f * m.Bass);
            float scaleY = height * (0.38f + 0.08f * m.Bass);

            _rotPhase += (0.015f + m.Mid * 0.025f) * dtFrames;
            _nodeTravel += 0.022f * dtFrames;

            float cosP = (float)Math.Cos(_rotPhase);
            float sinP = (float)Math.Sin(_rotPhase);

            // Primary Lissajous stereo phase curve (WaveForm L vs R, smoothly rotated)
            const int samples = 160;
            const int step = 3; // 160 * 3 = 480 samples spanning the 512-pt buffer
            int prevX = 0, prevY = 0;

            float peakNodeX = cx, peakNodeY = cy;
            float maxDist2 = -1f;

            for (int i = 0; i < samples; i++)
            {
                int idx = (i * step) & 511;
                float wl = vd.WaveForm[idx];
                float wr = vd.WaveForm[512 + idx];

                // Blend pure stereo X/Y with subtle circular harmonic carrier so even mono audio draws hypnotic loops!
                float carrierAng = (i / (float)samples) * (float)(Math.PI * 2.0) + _rotPhase * 0.7f;
                float u = wl * 0.78f + (float)Math.Cos(carrierAng * 2f) * (0.24f + 0.16f * m.Energy);
                float v = wr * 0.78f + (float)Math.Sin(carrierAng * 3f) * (0.24f + 0.16f * m.Energy);

                // Rotate in phase plane
                float rx = u * cosP - v * sinP;
                float ry = u * sinP + v * cosP;

                int px = (int)(cx + rx * scaleX);
                int py = (int)(cy + ry * scaleY);

                float dist2 = rx * rx + ry * ry;
                if (dist2 > maxDist2)
                {
                    maxDist2 = dist2;
                    peakNodeX = px;
                    peakNodeY = py;
                }

                float t = i / (float)(samples - 1);
                uint cCur = palette.Sample(t);
                if (i > 0)
                {
                    uint cPrev = palette.Sample((i - 1) / (float)(samples - 1));
                    AlchemyPen.DrawLine(dst, width, height, prevX, prevY, px, py, cPrev, cCur, 2, 195);
                }
                prevX = px;
                prevY = py;
            }

            // Secondary mirrored horizontal oscilloscope ribbon across center
            float amp = height * (0.08f + 0.09f * m.Energy);
            AlchemyPen.DrawJaggedLine(
                dst, width, height,
                width * 0.08f, cy, width * 0.92f, cy,
                vd.WaveForm, 0, amp, 72, 2f, true,
                palette.ColorB, palette.AccentColor, 2, 165);

            // Glowing energy nodes on the peak + its mirrored twin
            float nodeR = Math.Min(width, height) * (0.028f + 0.026f * m.Bass);
            AlchemyPen.DrawShadedOrb(dst, width, height, peakNodeX, peakNodeY, nodeR, palette.ColorA, palette.AccentColor);
            AlchemyPen.DrawShadedOrb(dst, width, height, width - peakNodeX, height - peakNodeY, nodeR, palette.ColorB, palette.ColorA);
        }
    }
}
