using System;

namespace AlchemyWallpaper.Core.Alchemy
{
    // Fast BGRA32 (0xFFRRGGBB) color math & HSV conversion helpers (zero Win32/System.Drawing deps).
    public static class AlchemyColor
    {
        public const uint Black = 0xFF000000u;

        public static uint Pack(int r, int g, int b)
        {
            if (r < 0) r = 0; else if (r > 255) r = 255;
            if (g < 0) g = 0; else if (g > 255) g = 255;
            if (b < 0) b = 0; else if (b > 255) b = 255;
            return 0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | (uint)b;
        }

        // h in [0..360), s in [0..1], v in [0..1]
        public static uint FromHsv(float h, float s, float v)
        {
            while (h < 0f) h += 360f;
            while (h >= 360f) h -= 360f;
            if (s < 0f) s = 0f; else if (s > 1f) s = 1f;
            if (v < 0f) v = 0f; else if (v > 1f) v = 1f;

            float c = v * s;
            float sector = h / 60f;
            float x = c * (1f - Math.Abs((sector % 2f) - 1f));
            float m = v - c;

            float rf, gf, bf;
            if (sector < 1f) { rf = c; gf = x; bf = 0f; }
            else if (sector < 2f) { rf = x; gf = c; bf = 0f; }
            else if (sector < 3f) { rf = 0f; gf = c; bf = x; }
            else if (sector < 4f) { rf = 0f; gf = x; bf = c; }
            else if (sector < 5f) { rf = x; gf = 0f; bf = c; }
            else { rf = c; gf = 0f; bf = x; }

            return Pack(
                (int)((rf + m) * 255f + 0.5f),
                (int)((gf + m) * 255f + 0.5f),
                (int)((bf + m) * 255f + 0.5f));
        }

        // Fast integer lerp: t in [0..256], 0 -> a, 256 -> b. Always preserves 0xFF alpha.
        public static uint Lerp256(uint a, uint b, int t)
        {
            if (t <= 0) return a | 0xFF000000u;
            if (t >= 256) return b | 0xFF000000u;
            int inv = 256 - t;
            uint aRB = a & 0x00FF00FFu;
            uint bRB = b & 0x00FF00FFu;
            uint aG = a & 0x0000FF00u;
            uint bG = b & 0x0000FF00u;
            uint rb = ((aRB * (uint)inv + bRB * (uint)t) >> 8) & 0x00FF00FFu;
            uint g = ((aG * (uint)inv + bG * (uint)t) >> 8) & 0x0000FF00u;
            return 0xFF000000u | rb | g;
        }

        // Soft luminous blend (lifted lerp + gentle highlight boost without washing out to white).
        public static uint LuminousBlend(uint bg, uint fg, int alpha256)
        {
            if (alpha256 <= 0) return bg | 0xFF000000u;
            if (alpha256 >= 256) return fg | 0xFF000000u;

            int br = (int)((bg >> 16) & 0xFF);
            int bgc = (int)((bg >> 8) & 0xFF);
            int bb = (int)(bg & 0xFF);

            int fr = (int)((fg >> 16) & 0xFF);
            int fgc = (int)((fg >> 8) & 0xFF);
            int fb = (int)(fg & 0xFF);

            // Screen-weighted luminous mix: preserves vibrant hue on dark background and glows on overlaps
            int inv = 256 - alpha256;
            int lr = (br * inv + fr * alpha256) >> 8;
            int lg = (bgc * inv + fgc * alpha256) >> 8;
            int lb = (bb * inv + fb * alpha256) >> 8;

            // Gentle additive lift (22%) capped cleanly below white clipping
            int r = lr + ((fr * alpha256) >> 10);
            int g = lg + ((fgc * alpha256) >> 10);
            int b = lb + ((fb * alpha256) >> 10);

            if (r > 255) r = 255;
            if (g > 255) g = 255;
            if (b > 255) b = 255;
            return 0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | (uint)b;
        }

        public static uint Scale(uint c, float factor)
        {
            int r = (int)(((c >> 16) & 0xFF) * factor);
            int g = (int)(((c >> 8) & 0xFF) * factor);
            int b = (int)((c & 0xFF) * factor);
            return Pack(r, g, b);
        }
    }

    // Smooth quarter-sine HSV color fader matching classic WMP Alchemy's ColorFader.
    public sealed class AlchemyColorFader
    {
        private float _startHue;
        private float _endHue;
        private float _startSat;
        private float _endSat;
        private float _startVal;
        private float _endVal;
        private float _tick;
        private float _period;
        private uint _current;

        public uint Current
        {
            get { return _current; }
        }

        public float CurrentHue
        {
            get { return LerpHue(_startHue, _endHue, Ease()); }
        }

        public AlchemyColorFader(float initialHue, float periodFrames, Random rng)
        {
            _period = Math.Max(40f, periodFrames);
            _startHue = WrapHue(initialHue);
            _startSat = 0.88f;
            _startVal = 0.96f;
            PickNextTarget(rng, 55f, 130f);
            _tick = 0f;
            _current = AlchemyColor.FromHsv(_startHue, _startSat, _startVal);
        }

        public void Reset(float initialHue, float periodFrames, Random rng)
        {
            _period = Math.Max(40f, periodFrames);
            _startHue = WrapHue(initialHue);
            _startSat = 0.88f;
            _startVal = 0.96f;
            PickNextTarget(rng, 50f, 125f);
            _tick = 0f;
            _current = AlchemyColor.FromHsv(_startHue, _startSat, _startVal);
        }

        public void Update(float dtFrames, Random rng, float minHueStep, float maxHueStep)
        {
            _tick += dtFrames;
            if (_tick >= _period)
            {
                _tick = 0f;
                _startHue = _endHue;
                _startSat = _endSat;
                _startVal = _endVal;
                PickNextTarget(rng, minHueStep, maxHueStep);
            }

            float t = Ease();
            float h = LerpHue(_startHue, _endHue, t);
            float s = _startSat + (_endSat - _startSat) * t;
            float v = _startVal + (_endVal - _startVal) * t;
            _current = AlchemyColor.FromHsv(h, s, v);
        }

        public void NudgeHue(float degrees)
        {
            _endHue = WrapHue(_endHue + degrees);
        }

        private float Ease()
        {
            float p = _tick / _period;
            if (p < 0f) p = 0f;
            else if (p > 1f) p = 1f;
            // Quarter-sine ease matching authentic WMP ColorFader
            return (float)Math.Sin(p * (Math.PI * 0.5));
        }

        private void PickNextTarget(Random rng, float minStep, float maxStep)
        {
            float dir = rng.Next(2) == 0 ? 1f : -1f;
            float delta = minStep + (float)rng.NextDouble() * (maxStep - minStep);
            _endHue = WrapHue(_startHue + dir * delta);
            _endSat = 0.80f + (float)rng.NextDouble() * 0.20f;
            _endVal = 0.90f + (float)rng.NextDouble() * 0.10f;
        }

        private static float WrapHue(float h)
        {
            while (h < 0f) h += 360f;
            while (h >= 360f) h -= 360f;
            return h;
        }

        private static float LerpHue(float a, float b, float t)
        {
            float diff = b - a;
            if (diff > 180f) diff -= 360f;
            else if (diff < -180f) diff += 360f;
            return WrapHue(a + diff * t);
        }
    }

    // Curated iridescent WMP Alchemy palette manager (two contrasting vivid faders + bright highlight).
    public sealed class AlchemyPalette
    {
        // Classic iconic WMP Alchemy starting hue pairs (sapphire/cyan, magenta/gold, emerald/cobalt, violet/cyan, amber/rose)
        private static readonly float[] _curatedHueA = new float[] { 198f, 305f, 162f, 228f, 32f };
        private static readonly float[] _curatedHueB = new float[] { 292f, 44f, 218f, 182f, 318f };

        private readonly AlchemyColorFader _faderA;
        private readonly AlchemyColorFader _faderB;
        private readonly AlchemyColorFader _faderAccent;
        private float _beatFlash;

        public uint ColorA { get { return _faderA.Current; } }
        public uint ColorB { get { return _faderB.Current; } }
        public uint AccentColor { get { return _faderAccent.Current; } }
        public float BeatFlash { get { return _beatFlash; } }

        public AlchemyPalette(Random rng)
        {
            _faderA = new AlchemyColorFader(198f, 210f, rng);
            _faderB = new AlchemyColorFader(292f, 260f, rng);
            _faderAccent = new AlchemyColorFader(46f, 175f, rng);
        }

        public void SetTheme(int presetIndex, Random rng)
        {
            int idx = ((presetIndex % _curatedHueA.Length) + _curatedHueA.Length) % _curatedHueA.Length;
            float jitter = (float)(rng.NextDouble() * 18.0 - 9.0);
            float hA = _curatedHueA[idx] + jitter;
            float hB = _curatedHueB[idx] + jitter;
            float hAcc = (hA + 150f) % 360f;

            _faderA.Reset(hA, 200f + rng.Next(80), rng);
            _faderB.Reset(hB, 230f + rng.Next(90), rng);
            _faderAccent.Reset(hAcc, 170f + rng.Next(70), rng);
            _beatFlash = 0.25f;
        }

        public void Update(float dtFrames, bool beat, bool bigBeat, Random rng)
        {
            float speedMul = bigBeat ? 2.4f : (beat ? 1.5f : 1.0f);
            _faderA.Update(dtFrames * speedMul, rng, 45f, 110f);
            _faderB.Update(dtFrames * speedMul, rng, 55f, 125f);
            _faderAccent.Update(dtFrames * (speedMul * 1.15f), rng, 60f, 140f);

            if (bigBeat)
            {
                _faderAccent.NudgeHue(38f);
                _beatFlash = 1.0f;
            }
            else if (beat)
            {
                if (_beatFlash < 0.55f) _beatFlash = 0.55f;
            }
            else
            {
                _beatFlash *= (float)Math.Pow(0.88, dtFrames);
                if (_beatFlash < 0.005f) _beatFlash = 0f;
            }
        }

        public uint Sample(float t)
        {
            int ti = (int)(t * 256f);
            if (ti < 0) ti = 0;
            else if (ti > 256) ti = 256;
            return AlchemyColor.Lerp256(_faderA.Current, _faderB.Current, ti);
        }
    }
}
