using System;

namespace AlchemyWallpaper.Core.Alchemy
{
    // Pure-lerp BGRA32 (0xFFRRGGBB) color math & authentic WMP Alchemy uniform RGB color selection.
    // Zero additive neon lift; always preserves 0xFF opaque alpha.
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

        // Exact pure channel lerp: t in [0..256], 0 -> c0, 256 -> c1. Always returns 0xFFRRGGBB.
        public static uint Lerp256(uint c0, uint c1, int t)
        {
            if (t <= 0) return c0 | 0xFF000000u;
            if (t >= 256) return c1 | 0xFF000000u;
            int inv = 256 - t;
            uint rb = (((c0 & 0x00FF00FFu) * (uint)inv + (c1 & 0x00FF00FFu) * (uint)t) >> 8) & 0x00FF00FFu;
            uint g = (((c0 & 0x0000FF00u) * (uint)inv + (c1 & 0x0000FF00u) * (uint)t) >> 8) & 0x0000FF00u;
            return 0xFF000000u | rb | g;
        }

        // RGB complement (0xFFFFFF - rgb), matching WMP AtomBalls invertColors.
        public static uint InvertRgb(uint c)
        {
            return 0xFF000000u | (~c & 0x00FFFFFFu);
        }

        // Authentic WMP Alchemy randomRGB() (draw.ts:56-64):
        // Uniform RGB distribution naturally produces moody pearl, bronze, lavender, sage,
        // sapphire, copper, and rose tones instead of oversaturated neon synthwave.
        public static uint RandomRgb(Random rng)
        {
            for (int attempt = 0; attempt < 6; attempt++)
            {
                int r = rng.Next(256);
                int g = rng.Next(256);
                int b = rng.Next(256);
                int maxC = r > g ? (r > b ? r : b) : (g > b ? g : b);
                if (maxC >= 110)
                    return 0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | (uint)b;
            }
            return Pack(110 + rng.Next(146), 80 + rng.Next(160), 110 + rng.Next(146));
        }

        // Curated atmospheric WMP Alchemy starting pairs for deterministic showcase presets (0..4 classic, 5..7 psychedelic).
        public static void GetShowcaseColors(int presetIndex, out uint colorA, out uint colorB)
        {
            switch (((presetIndex % 8) + 8) % 8)
            {
                case 0: // Atom Balls · Comb Shear: smoky amethyst & pearl glacier
                    colorA = 0xFF9C7CB8u;
                    colorB = 0xFFD4DCE8u;
                    break;
                case 1: // Super Star · Stretch Shift: antique copper & dusty teal
                    colorA = 0xFFC89670u;
                    colorB = 0xFF6EA8B0u;
                    break;
                case 2: // Wonder Wave · Shift O' Scope: muted sage-silver & rose plum (classic DLL look)
                    colorA = 0xFFA2C4B4u;
                    colorB = 0xFFC478A8u;
                    break;
                case 3: // Alchemy Classic · Linear Shift: twilight sapphire & warm champagne
                    colorA = 0xFF648AC6u;
                    colorB = 0xFFD8B884u;
                    break;
                case 4: // Kaleidoscope · Stretch Shift: velvet plum & misty aquamarine
                    colorA = 0xFFB0689Eu;
                    colorB = 0xFF88C8CCu;
                    break;
                case 5: // Silk Lissajous · Hex Kaleidoscope: smoky indigo-amethyst & antique rose-gold
                    colorA = 0xFF7C88CCu;
                    colorB = 0xFFD8A896u;
                    break;
                case 6: // Atom Balls · Spiral Tunnel: oceanic misty teal & warm amber-pearl
                    colorA = 0xFF6AB2BAu;
                    colorB = 0xFFD8B682u;
                    break;
                default: // Wonder Wave · Liquid Oil: velvety plum-violet & muted sage-silver
                    colorA = 0xFFA672B6u;
                    colorB = 0xFF8AC4B6u;
                    break;
            }
        }
    }

    // Authentic WMP Alchemy ColorFader (draw.ts:100-143) with quarter-sine ease-out.
    public sealed class AlchemyColorFader
    {
        public uint From;
        public uint To;
        public uint Current;
        public float Tick;
        public int Period;
        public int MaxPeriod;
        public int Segments;
        public bool Ramping;
        public bool Enabled;

        public AlchemyColorFader(int maxPeriod, Random rng)
        {
            MaxPeriod = Math.Max(10, maxPeriod);
            Enabled = true;
            uint c0 = AlchemyColor.RandomRgb(rng);
            uint c1 = AlchemyColor.RandomRgb(rng);
            Reset(c0, c1, rng.Next(MaxPeriod) + 1, 1, rng);
        }

        public AlchemyColorFader(uint from, uint to, int maxPeriod)
        {
            MaxPeriod = Math.Max(10, maxPeriod);
            Enabled = true;
            From = from | 0xFF000000u;
            To = to | 0xFF000000u;
            Current = From;
            Period = MaxPeriod;
            Segments = 1;
            Ramping = false;
            Tick = 0f;
        }

        public void Reset(uint from, uint to, int period, int segments, Random rng)
        {
            Tick = 0f;
            if (period < 1)
                period = (rng != null ? rng.Next(Math.Max(1, MaxPeriod)) : 40) + 1;
            Segments = segments < 1 ? 1 : segments;
            Ramping = Segments > 1;
            Period = Ramping ? Math.Max(1, period / Segments) : period;
            From = from | 0xFF000000u;
            To = to | 0xFF000000u;
            Current = From;
        }

        // Advances smooth frame-rate-normalized random color drift (called once per sim tick).
        public void Step(float dtTicks, Random rng)
        {
            Tick += dtTicks;
            if (Tick <= Period)
            {
                float ratio = Period > 0 ? (Tick / Period) : 1f;
                if (ratio < 0f) ratio = 0f; else if (ratio > 1f) ratio = 1f;
                float t = (float)Math.Sin(ratio * (Math.PI * 0.5));
                Current = AlchemyColor.Lerp256(From, To, (int)(t * 256f + 0.5f));
            }
            else if (Enabled)
            {
                int nextPeriod = Math.Max(24, (rng != null ? rng.Next(MaxPeriod) : 40) + 16);
                Reset(Current, rng != null ? AlchemyColor.RandomRgb(rng) : To, nextPeriod, 1, rng);
            }
        }

        // Advances discrete per-vertex stroke ramp along DrawJaggedLine (ping-pongs From <-> To).
        public void StepDiscrete()
        {
            Tick += 1f;
            if (Tick <= Period)
            {
                float ratio = Period > 0 ? (Tick / Period) : 1f;
                if (ratio < 0f) ratio = 0f; else if (ratio > 1f) ratio = 1f;
                float t = (float)Math.Sin(ratio * (Math.PI * 0.5));
                Current = AlchemyColor.Lerp256(From, To, (int)(t * 256f + 0.5f));
            }
            else if (Ramping)
            {
                uint oldFrom = From;
                From = To;
                To = oldFrom;
                Tick = 0f;
                Current = From;
            }
            else
            {
                Current = To;
            }
        }
    }
}
