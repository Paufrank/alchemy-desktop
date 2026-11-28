using System;
using System.Diagnostics;

namespace AlchemyWallpaper.Core.Alchemy
{
    // Pure open-source cross-platform C# Alchemy visualizer engine (MIT).
    // Zero Win32, GDI, or System.Drawing dependencies — compiles identically on .NET 4.x (C# 5.0) and .NET 8.0 (Linux/macOS/Windows).
    public sealed class ManagedAlchemyBackend : IVisualizerBackend
    {
        private struct PresetDef
        {
            public string Name;
            public AlchemyEffectKind Effect;
            public AlchemyKernelKind Kernel;
            public int Decay256;
            public int KernelVariant;
        }

        private static readonly PresetDef[] _presets = new PresetDef[]
        {
            new PresetDef { Name = "Atom Balls · Comb Shear",      Effect = AlchemyEffectKind.AtomBalls,   Kernel = AlchemyKernelKind.CombShear,    Decay256 = 247, KernelVariant = 0 },
            new PresetDef { Name = "Super Star · Stretch Shift",   Effect = AlchemyEffectKind.SuperStar,   Kernel = AlchemyKernelKind.StretchShift, Decay256 = 245, KernelVariant = 0 },
            new PresetDef { Name = "Wonder Wave · Vortex",         Effect = AlchemyEffectKind.WonderWave,  Kernel = AlchemyKernelKind.VortexShift,  Decay256 = 246, KernelVariant = 1 },
            new PresetDef { Name = "Bass Bounce · Linear Shift",   Effect = AlchemyEffectKind.BassBounce,  Kernel = AlchemyKernelKind.LinearShift,  Decay256 = 245, KernelVariant = 0 },
            new PresetDef { Name = "Shift-O-Scope · Kaleidoscope", Effect = AlchemyEffectKind.ShiftOScope, Kernel = AlchemyKernelKind.Kaleidoscope, Decay256 = 246, KernelVariant = 0 }
        };

        public static int PresetCount
        {
            get { return _presets.Length; }
        }

        public static string GetPresetName(int index)
        {
            int idx = ((index % _presets.Length) + _presets.Length) % _presets.Length;
            return _presets[idx].Name;
        }

        private readonly object _sync = new object();
        private readonly Random _rng = new Random();
        private readonly AlchemyPalette _palette;
        private readonly AlchemyWarpKernel _kernel = new AlchemyWarpKernel();
        private readonly IAlchemyEffect[] _effects;
        private readonly Stopwatch _clock = Stopwatch.StartNew();

        // 30-frame rolling bass history for authentic WMP Alchemy beat / bigBeat detection
        private readonly float[] _bassHist = new float[30];
        private int _bassHistPos;
        private int _framesSinceBeat;
        private int _framesSinceBigBeat;

        // Ping-pong BGRA32 (0xFFRRGGBB) framebuffers
        private int _width;
        private int _height;
        private uint[] _bufA;
        private uint[] _bufB;
        private bool _ping;

        private int _presetIndex;
        private int _cycleVariant;
        private double _lastTickSec;
        private float _feedbackAccumSec;
        private float _presetElapsedSec;
        private float _presetPeriodSec = 30.0f;
        private bool _autoCycleEnabled = true;
        private bool _disposed;

        public int Width
        {
            get { return _width; }
        }

        public int Height
        {
            get { return _height; }
        }

        public int CurrentPresetIndex
        {
            get { return _presetIndex; }
        }

        public string CurrentPresetName
        {
            get { return _presets[_presetIndex].Name; }
        }

        public bool AutoCycleEnabled
        {
            get { return _autoCycleEnabled; }
            set { _autoCycleEnabled = value; }
        }

        public float AutoCycleSeconds
        {
            get { return _presetPeriodSec; }
            set { _presetPeriodSec = Math.Max(5.0f, Math.Min(300.0f, value)); }
        }

        public uint[] CurrentFrameBuffer
        {
            get { return _ping ? _bufB : _bufA; }
        }

        public ManagedAlchemyBackend(int width, int height)
            : this(width, height, 0)
        {
        }

        public ManagedAlchemyBackend(int width, int height, int initialPresetIndex)
        {
            _palette = new AlchemyPalette(_rng);
            _effects = new IAlchemyEffect[]
            {
                new AtomBallsEffect(),
                new SuperStarEffect(),
                new WonderWaveEffect(),
                new BassBounceEffect(),
                new ShiftOScopeEffect()
            };

            _presetIndex = ((initialPresetIndex % _presets.Length) + _presets.Length) % _presets.Length;
            _lastTickSec = _clock.Elapsed.TotalSeconds;

            Resize(width, height);
            ApplyPresetInternal(_presetIndex, false);
        }

        public void Resize(int width, int height)
        {
            int w = Math.Max(64, Math.Min(3840, width));
            int h = Math.Max(64, Math.Min(2160, height));

            lock (_sync)
            {
                if (_disposed) return;
                if (w == _width && h == _height && _bufA != null && _bufB != null) return;

                _width = w;
                _height = h;
                int count = w * h;
                _bufA = new uint[count];
                _bufB = new uint[count];
                for (int i = 0; i < count; i++)
                {
                    _bufA[i] = AlchemyColor.Black;
                    _bufB[i] = AlchemyColor.Black;
                }
                _ping = false;

                PresetDef def = _presets[_presetIndex];
                _kernel.Configure(_width, _height, def.Kernel, def.KernelVariant + _cycleVariant);
                for (int i = 0; i < _effects.Length; i++)
                    _effects[i].Reset(_width, _height, _rng);
            }
        }

        public void NextPreset()
        {
            lock (_sync)
            {
                if (_disposed) return;
                int next = (_presetIndex + 1) % _presets.Length;
                if (next == 0) _cycleVariant++;
                ApplyPresetInternal(next, false);
            }
        }

        public void SelectPreset(int index, bool clearBuffer)
        {
            lock (_sync)
            {
                if (_disposed) return;
                int idx = ((index % _presets.Length) + _presets.Length) % _presets.Length;
                ApplyPresetInternal(idx, clearBuffer);
            }
        }

        private void ApplyPresetInternal(int index, bool clearBuffer)
        {
            _presetIndex = index;
            _presetElapsedSec = 0f;
            PresetDef def = _presets[_presetIndex];

            _palette.SetTheme(_presetIndex + _cycleVariant, _rng);
            if (_width > 0 && _height > 0)
            {
                _kernel.Configure(_width, _height, def.Kernel, def.KernelVariant + _cycleVariant);
                _effects[(int)def.Effect].Reset(_width, _height, _rng);

                if (clearBuffer && _bufA != null && _bufB != null)
                {
                    int count = _width * _height;
                    for (int i = 0; i < count; i++)
                    {
                        _bufA[i] = AlchemyColor.Black;
                        _bufB[i] = AlchemyColor.Black;
                    }
                }
            }
        }

        // IVisualizerBackend implementation: renderSurfaceHandle is a BGRA32 pixel buffer pointer (e.g. DIB bits).
        public void Draw(IntPtr renderSurfaceHandle, ref AimpVisualData data)
        {
            DrawToBgra(renderSurfaceHandle, _width, _height, ref data);
        }

        public unsafe void DrawToBgra(IntPtr bgraPtr, int width, int height, ref AimpVisualData data)
        {
            lock (_sync)
            {
                if (_disposed) return;
                if (width != _width || height != _height)
                    Resize(width, height);

                uint[] result = RenderFrameInternal(ref data);

                if (bgraPtr != IntPtr.Zero && result != null)
                {
                    int count = _width * _height;
                    fixed (uint* pSrc = result)
                    {
                        // Fast 64-bit copy loop (strict .NET 4.0 C# 5.0 + .NET 8.0 Linux compatible)
                        ulong* src64 = (ulong*)pSrc;
                        ulong* dst64 = (ulong*)bgraPtr.ToPointer();
                        int pairs = count >> 1;
                        for (int i = 0; i < pairs; i++)
                            dst64[i] = src64[i];
                        if ((count & 1) != 0)
                            ((uint*)bgraPtr.ToPointer())[count - 1] = pSrc[count - 1];
                    }
                }
            }
        }

        public uint[] RenderFrame(ref AimpVisualData data)
        {
            lock (_sync)
            {
                if (_disposed) return null;
                return RenderFrameInternal(ref data);
            }
        }

        private unsafe uint[] RenderFrameInternal(ref AimpVisualData vd)
        {
            double nowSec = _clock.Elapsed.TotalSeconds;
            double rawDt = nowSec - _lastTickSec;
            _lastTickSec = nowSec;

            // If called in a tight headless loop (< 2ms between calls, e.g. --self-test / --capture-presets),
            // advance at nominal 60 FPS so animations and trails develop authentically.
            float dtSec;
            if (rawDt < 0.002)
                dtSec = 1.0f / 60.0f;
            else if (rawDt > 0.05)
                dtSec = 0.05f;
            else
                dtSec = (float)rawDt;

            float dtFrames = dtSec * 60.0f;

            // Automatic timed preset cycling (classic Alchemy Random feel)
            if (_autoCycleEnabled)
            {
                _presetElapsedSec += dtSec;
                if (_presetElapsedSec >= _presetPeriodSec)
                {
                    int next = (_presetIndex + 1) % _presets.Length;
                    if (next == 0) _cycleVariant++;
                    ApplyPresetInternal(next, false);
                }
            }

            AlchemyAudioMetrics m = AnalyzeAudio(ref vd);
            _palette.Update(dtFrames, m.Beat, m.BigBeat, _rng);

            PresetDef def = _presets[_presetIndex];

            // Fixed ~60 Hz accumulator for feedback warp+blur so 165 Hz monitors keep lush long trails
            _feedbackAccumSec += dtSec;
            bool runFeedback = false;
            const float feedbackStep = 1.0f / 65.0f;
            if (_feedbackAccumSec >= feedbackStep)
            {
                runFeedback = true;
                _feedbackAccumSec -= feedbackStep;
                if (_feedbackAccumSec > feedbackStep) _feedbackAccumSec = 0f;
            }

            uint[] src = _ping ? _bufB : _bufA;
            uint[] dst;
            if (runFeedback)
            {
                dst = _ping ? _bufA : _bufB;
                _kernel.ApplyFeedback(src, dst, _width, _height, def.Decay256);
                _ping = !_ping;
            }
            else
            {
                dst = src;
            }

            // Draw active foreground effect directly onto dst
            fixed (uint* pDst = dst)
            {
                _effects[(int)def.Effect].Render(pDst, _width, _height, ref vd, ref m, _palette, dtFrames);
            }

            return dst;
        }

        private AlchemyAudioMetrics AnalyzeAudio(ref AimpVisualData vd)
        {
            AlchemyAudioMetrics m = new AlchemyAudioMetrics();
            if (vd.Peaks != null && vd.Peaks.Length >= 2)
            {
                m.PeakL = Clamp01(vd.Peaks[0]);
                m.PeakR = Clamp01(vd.Peaks[1]);
            }

            float bassSum = 0f;
            float midSum = 0f;
            float highSum = 0f;
            if (vd.Spectrum != null && vd.Spectrum.Length >= 768)
            {
                // Average spectrum channel at offset 512
                for (int i = 1; i <= 12; i++) bassSum += vd.Spectrum[512 + i];
                for (int i = 16; i < 96; i++) midSum += vd.Spectrum[512 + i];
                for (int i = 96; i < 200; i++) highSum += vd.Spectrum[512 + i];
                m.Bass = Clamp01((bassSum / 12f) * 1.15f);
                m.Mid = Clamp01((midSum / 80f) * 1.35f);
                m.High = Clamp01((highSum / 104f) * 1.65f);
            }

            m.Energy = Clamp01(0.45f * m.Bass + 0.30f * m.Mid + 0.25f * (0.5f * (m.PeakL + m.PeakR)));

            // 30-frame rolling bass average for beat / bigBeat detection
            _bassHist[_bassHistPos] = m.Bass;
            _bassHistPos = (_bassHistPos + 1) % _bassHist.Length;
            float histSum = 0f;
            for (int i = 0; i < _bassHist.Length; i++) histSum += _bassHist[i];
            float mean = histSum / _bassHist.Length;

            _framesSinceBeat++;
            _framesSinceBigBeat++;

            if (_framesSinceBeat > 9 && m.Bass > 0.22f && m.Bass > mean * 1.10f)
            {
                m.Beat = true;
                _framesSinceBeat = 0;
                if (_framesSinceBigBeat > 22 && m.Bass > 0.55f && m.Bass > mean * 1.18f)
                {
                    m.BigBeat = true;
                    _framesSinceBigBeat = 0;
                }
            }

            return m;
        }

        private static float Clamp01(float v)
        {
            if (v < 0f) return 0f;
            if (v > 1f) return 1f;
            return v;
        }

        public void Dispose()
        {
            lock (_sync)
            {
                _disposed = true;
                _bufA = null;
                _bufB = null;
            }
        }
    }
}
