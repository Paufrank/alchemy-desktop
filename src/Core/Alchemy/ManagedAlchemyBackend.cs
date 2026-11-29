using System;
using System.Diagnostics;

namespace AlchemyWallpaper.Core.Alchemy
{
    // Authentic 1-to-1 MIT WMP Alchemy Engine (zero Win32 / GDI / System.Drawing dependencies).
    // Features:
    //  - Authentic ~32 Hz fixed internal simulation step + 165 Hz temporal silk cross-interpolation
    //  - Asynchronous multi-slot combinatorial Random scheduler (Slot 1 Shift warp with 20-tick zero-IDIV morphing,
    //    Slot 2 Draw #1 + independent Slot 6 Draw #2 with smooth fade-in/out, Slot 8 BassBounce zoom spring)
    //  - Pure lerp ink, exact 5-tap SWAR (3*m + c) >> 2 blur, exact shaded AtomBalls, SuperStar, WonderWave,
    //    CombShear, LinearShift, StretchShift, and 5-mode ShiftOScope kaleidoscope.
    public sealed class ManagedAlchemyBackend : IVisualizerBackend
    {
        private const float SimStepSec = 1.0f / 32.0f; // Authentic ~32 Hz WMP Alchemy simulation pace

        private static readonly string[] _showcaseNames = new string[]
        {
            "Atom Balls · Comb Shear",
            "Super Star · Stretch Shift",
            "Wonder Wave · Shift O' Scope",
            "Alchemy Classic · Linear Shift",
            "Kaleidoscope · Stretch Shift"
        };

        public static int PresetCount
        {
            get { return _showcaseNames.Length; }
        }

        public static string GetPresetName(int index)
        {
            int idx = ((index % _showcaseNames.Length) + _showcaseNames.Length) % _showcaseNames.Length;
            return _showcaseNames[idx];
        }

        private readonly object _sync = new object();
        private Random _rng = new Random();
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly BallShadeCache _ballCache = new BallShadeCache();
        private readonly AlchemyWarpKernel _kernel = new AlchemyWarpKernel();
        private readonly BassBounceSpring _bassBounce = new BassBounceSpring();

        // Two independent pools of foreground effects so Slot 2 and Slot 6 never share mutable state
        private readonly IAlchemyDrawEffect[] _slot2Effects;
        private readonly IAlchemyDrawEffect[] _slot6Effects;

        // 30-frame rolling bass history for authentic WMP beat & bigBeat detection
        private readonly float[] _bassHist = new float[30];
        private int _bassHistPos;
        private int _framesSinceBeat;
        private int _framesSinceBigBeat;

        // 3-buffer rotation for zero-copy 32 Hz sim + 165 Hz temporal interpolation
        private int _width;
        private int _height;
        private uint[] _prevSim;
        private uint[] _currSim;
        private uint[] _workSim;

        // Asynchronous multi-slot state (measured in 32 Hz sim ticks)
        private int _shiftTicksLeft;
        private int _slot2Idx;
        private int _slot2Age;
        private int _slot2Life;
        private int _slot2Fade;

        private bool _slot6Active;
        private int _slot6Idx;
        private int _slot6Age;
        private int _slot6Life;
        private int _slot6Fade;

        private bool _bassBounceActive;
        private int _bassBounceTicksLeft;

        private int _presetIndex;
        private string _activeDisplayName;
        private bool _autoCycleEnabled = true;
        private bool _deterministicStepMode;
        private bool _initialized;
        private double _lastTickSec;
        private float _simAccumSec;
        private bool _disposed;

        public int Width { get { return _width; } }
        public int Height { get { return _height; } }
        public string CurrentPresetName { get { return _activeDisplayName; } }

        public bool AutoCycleEnabled
        {
            get { return _autoCycleEnabled; }
            set { _autoCycleEnabled = value; }
        }

        // When true (used by --self-test, --capture-presets, --capture-ui, and SmokeTest),
        // each DrawToBgra call advances exactly one 32 Hz simulation tick regardless of wall-clock speed.
        public bool DeterministicStepMode
        {
            get { return _deterministicStepMode; }
            set { _deterministicStepMode = value; }
        }

        public uint[] CurrentFrameBuffer
        {
            get { return _currSim; }
        }

        public ManagedAlchemyBackend(int width, int height)
            : this(width, height, 0)
        {
        }

        public ManagedAlchemyBackend(int width, int height, int initialPresetIndex)
        {
            _slot2Effects = new IAlchemyDrawEffect[]
            {
                new AtomBallsEffect(_ballCache, _rng),
                new SuperStarEffect(_rng),
                new WonderWaveEffect(_rng)
            };
            _slot6Effects = new IAlchemyDrawEffect[]
            {
                new AtomBallsEffect(_ballCache, _rng),
                new SuperStarEffect(_rng),
                new WonderWaveEffect(_rng)
            };

            _presetIndex = ((initialPresetIndex % _showcaseNames.Length) + _showcaseNames.Length) % _showcaseNames.Length;
            _lastTickSec = _clock.Elapsed.TotalSeconds;

            Resize(width, height);
            InitRandomCombo(_presetIndex, false);
            _initialized = true;
        }

        public void Resize(int width, int height)
        {
            int w = Math.Max(64, Math.Min(3840, width));
            int h = Math.Max(64, Math.Min(2160, height));

            lock (_sync)
            {
                if (_disposed) return;
                if (w == _width && h == _height && _currSim != null && _prevSim != null && _workSim != null) return;

                int oldW = _width;
                int oldH = _height;
                uint[] oldCurr = _currSim;

                _width = w;
                _height = h;
                int count = w * h;
                _prevSim = new uint[count];
                _currSim = new uint[count];
                _workSim = new uint[count];

                if (_initialized && oldCurr != null && oldW > 0 && oldH > 0)
                {
                    // Preserve active canvas smoothly across RenderScale slider drags (nearest resample)
                    ResampleBgra(oldCurr, oldW, oldH, _currSim, w, h);
                    Array.Copy(_currSim, _prevSim, count);
                    for (int i = 0; i < count; i++) _workSim[i] = AlchemyColor.Black;

                    _kernel.EnsureSize(_width, _height);
                    for (int i = 0; i < _slot2Effects.Length; i++)
                    {
                        _slot2Effects[i].OnResize(oldW, oldH, _width, _height);
                        _slot6Effects[i].OnResize(oldW, oldH, _width, _height);
                    }
                }
                else
                {
                    for (int i = 0; i < count; i++)
                    {
                        _prevSim[i] = AlchemyColor.Black;
                        _currSim[i] = AlchemyColor.Black;
                        _workSim[i] = AlchemyColor.Black;
                    }
                    _kernel.EnsureSize(_width, _height);
                }
            }
        }

        private static void ResampleBgra(uint[] src, int sw, int sh, uint[] dst, int dw, int dh)
        {
            for (int y = 0; y < dh; y++)
            {
                int sy = (int)((long)y * sh / dh);
                if (sy >= sh) sy = sh - 1;
                int sRow = sy * sw;
                int dRow = y * dw;
                for (int x = 0; x < dw; x++)
                {
                    int sx = (int)((long)x * sw / dw);
                    if (sx >= sw) sx = sw - 1;
                    dst[dRow + x] = src[sRow + sx] | 0xFF000000u;
                }
            }
        }

        public void NextPreset()
        {
            lock (_sync)
            {
                if (_disposed) return;
                _presetIndex = (_presetIndex + 1) % _showcaseNames.Length;
                RerollAllSlotsSmooth();
            }
        }

        // Deterministic seeded showcase presets (0..4) for --capture-presets and AlchemyCore.SmokeTest.
        public void SelectPreset(int index, bool clearBuffer)
        {
            lock (_sync)
            {
                if (_disposed) return;
                int idx = ((index % _showcaseNames.Length) + _showcaseNames.Length) % _showcaseNames.Length;
                _presetIndex = idx;

                _rng = new Random(20261 + idx * 7919);

                if (clearBuffer && _prevSim != null && _currSim != null && _workSim != null)
                {
                    int count = _width * _height;
                    for (int i = 0; i < count; i++)
                    {
                        _prevSim[i] = AlchemyColor.Black;
                        _currSim[i] = AlchemyColor.Black;
                        _workSim[i] = AlchemyColor.Black;
                    }
                    _simAccumSec = 0f;
                    _bassBounce.ResetFlat();
                }

                WarpKernelParams kp;
                switch (idx)
                {
                    case 0: // Atom Balls · Comb Shear
                        kp = WarpKernelParams.CreateRandom(_rng, AlchemyKernelKind.CombShear, true);
                        kp.Band = 16;
                        kp.Speed = 2;
                        kp.Vertical = true;
                        kp.ChainEnabled = false;
                        _kernel.SetKernel(_width, _height, kp, !clearBuffer);
                        _slot2Idx = (int)AlchemyEffectKind.AtomBalls;
                        _slot2Effects[_slot2Idx].Randomize(_width, _height, _rng, true, 0);
                        _slot6Active = false;
                        _bassBounceActive = false;
                        break;

                    case 1: // Super Star · Stretch Shift
                        kp = WarpKernelParams.CreateRandom(_rng, AlchemyKernelKind.StretchShift, true);
                        kp.PolePctX = 0.5f;
                        kp.PolePctY = 0.5f;
                        kp.MovePct = 0.14f;
                        kp.Rotation = 0.045f;
                        kp.StretchSinShake = false;
                        kp.ChainEnabled = false;
                        _kernel.SetKernel(_width, _height, kp, !clearBuffer);
                        _slot2Idx = (int)AlchemyEffectKind.SuperStar;
                        _slot2Effects[_slot2Idx].Randomize(_width, _height, _rng, true, 1);
                        ((SuperStarEffect)_slot2Effects[_slot2Idx]).SetStarShape(9, 0.78f);
                        _slot6Active = false;
                        _bassBounceActive = false;
                        break;

                    case 2: // Wonder Wave · Shift O' Scope
                        kp = WarpKernelParams.CreateRandom(_rng, AlchemyKernelKind.ShiftOScope, true);
                        kp.ReflectionMode = 0;
                        kp.SubWarpMode = 1;
                        kp.MovePct = 0.12f;
                        kp.Rotation = 0.03f;
                        kp.StretchSinShake = false;
                        kp.ChainEnabled = false;
                        _kernel.SetKernel(_width, _height, kp, !clearBuffer);
                        _slot2Idx = (int)AlchemyEffectKind.WonderWave;
                        ((WonderWaveEffect)_slot2Effects[_slot2Idx]).ConfigureClassicLaserFan(_rng, 2);
                        _slot6Active = true;
                        _slot6Idx = (int)AlchemyEffectKind.AtomBalls;
                        _slot6Effects[_slot6Idx].Randomize(_width, _height, _rng, true, 2);
                        _bassBounceActive = false;
                        break;

                    case 3: // Alchemy Classic · Linear Shift
                        kp = WarpKernelParams.CreateRandom(_rng, AlchemyKernelKind.LinearShift, true);
                        kp.Falloff = true;
                        kp.FallDir = 6;
                        kp.FallPctX = 0.025f;
                        kp.FallPctY = 0.025f;
                        kp.XShift = 2;
                        kp.YShift = -2;
                        kp.LinearSinShake = 1;
                        kp.LinearSinLoops = 4;
                        kp.ChainEnabled = false;
                        _kernel.SetKernel(_width, _height, kp, !clearBuffer);
                        _slot2Idx = (int)AlchemyEffectKind.WonderWave;
                        _slot2Effects[_slot2Idx].Randomize(_width, _height, _rng, true, 3);
                        _slot6Active = true;
                        _slot6Idx = (int)AlchemyEffectKind.SuperStar;
                        _slot6Effects[_slot6Idx].Randomize(_width, _height, _rng, true, 3);
                        _bassBounceActive = true;
                        _bassBounce.Randomize(_rng);
                        break;

                    default: // Kaleidoscope · Stretch Shift
                        kp = WarpKernelParams.CreateRandom(_rng, AlchemyKernelKind.ShiftOScope, true);
                        kp.ReflectionMode = 2;
                        kp.SubWarpMode = 1;
                        kp.MovePct = 0.14f;
                        kp.Rotation = -0.055f;
                        kp.StretchSinShake = true;
                        kp.StretchSinLoops = 3;
                        kp.ChainEnabled = false;
                        _kernel.SetKernel(_width, _height, kp, !clearBuffer);
                        _slot2Idx = (int)AlchemyEffectKind.SuperStar;
                        _slot2Effects[_slot2Idx].Randomize(_width, _height, _rng, true, 4);
                        ((SuperStarEffect)_slot2Effects[_slot2Idx]).SetStarShape(7, 0.72f);
                        _slot6Active = true;
                        _slot6Idx = (int)AlchemyEffectKind.AtomBalls;
                        _slot6Effects[_slot6Idx].Randomize(_width, _height, _rng, true, 4);
                        _bassBounceActive = false;
                        break;
                }

                _slot2Fade = 24;
                _slot2Age = _slot2Fade;
                _slot2Life = 360;
                _slot6Fade = 24;
                _slot6Age = _slot6Fade;
                _slot6Life = 360;
                _shiftTicksLeft = 360;
                _bassBounceTicksLeft = 360;
                _activeDisplayName = _showcaseNames[idx];
            }
        }

        private void InitRandomCombo(int seedHint, bool smoothMorph)
        {
            AlchemyKernelKind[] openingKernels = new AlchemyKernelKind[]
            {
                AlchemyKernelKind.ShiftOScope,
                AlchemyKernelKind.CombShear,
                AlchemyKernelKind.StretchShift,
                AlchemyKernelKind.LinearShift,
                AlchemyKernelKind.ShiftOScope
            };
            AlchemyKernelKind openK = openingKernels[((seedHint % openingKernels.Length) + openingKernels.Length) % openingKernels.Length];
            WarpKernelParams kp = WarpKernelParams.CreateRandom(_rng, openK, true);
            if (openK == AlchemyKernelKind.ShiftOScope) kp.ReflectionMode = 0;
            _kernel.SetKernel(_width, _height, kp, smoothMorph);
            _shiftTicksLeft = 180 + _rng.Next(240);

            _slot2Idx = PickWeightedEffect(_rng, -1);
            _slot2Effects[_slot2Idx].Randomize(_width, _height, _rng, true, seedHint);
            _slot2Fade = 22;
            _slot2Age = smoothMorph ? 0 : _slot2Fade;
            _slot2Life = 150 + _rng.Next(190);

            _slot6Active = true;
            _slot6Idx = PickWeightedEffect(_rng, _slot2Idx);
            _slot6Effects[_slot6Idx].Randomize(_width, _height, _rng, true, (seedHint + 2) % 5);
            _slot6Fade = 24;
            _slot6Age = smoothMorph ? 0 : _slot6Fade;
            _slot6Life = 110 + _rng.Next(150);

            _bassBounceActive = _rng.Next(2) == 0;
            _bassBounce.Randomize(_rng);
            _bassBounceTicksLeft = 140 + _rng.Next(200);

            UpdateDynamicDisplayName();
        }

        private void RerollAllSlotsSmooth()
        {
            AlchemyKernelKind prevKind = _kernel.CurrentParams.Kind;
            WarpKernelParams nextKp = WarpKernelParams.CreateRandom(_rng, AlchemyKernelKind.CombShear, false);
            if (nextKp.Kind == prevKind)
            {
                AlchemyKernelKind forced = (AlchemyKernelKind)(((int)prevKind + 1 + _rng.Next(3)) % 4);
                nextKp = WarpKernelParams.CreateRandom(_rng, forced, true);
            }
            _kernel.SetKernel(_width, _height, nextKp, true);
            _shiftTicksLeft = 180 + _rng.Next(240);

            _slot2Idx = PickWeightedEffect(_rng, _slot2Idx);
            _slot2Effects[_slot2Idx].Randomize(_width, _height, _rng, false, 0);
            _slot2Fade = 18;
            _slot2Age = 0;
            _slot2Life = 140 + _rng.Next(190);

            _slot6Active = _rng.Next(100) < 72;
            if (_slot6Active)
            {
                _slot6Idx = PickWeightedEffect(_rng, _slot2Idx);
                _slot6Effects[_slot6Idx].Randomize(_width, _height, _rng, false, 0);
                _slot6Fade = 22;
                _slot6Age = 0;
                _slot6Life = 110 + _rng.Next(170);
            }

            _bassBounceActive = _rng.Next(100) < 48;
            _bassBounce.Randomize(_rng);
            _bassBounceTicksLeft = 120 + _rng.Next(220);

            UpdateDynamicDisplayName();
        }

        private void UpdateDynamicDisplayName()
        {
            string e1 = _slot2Effects[_slot2Idx].DisplayName;
            string kName = _kernel.CurrentParams.DisplayName;
            if (_slot6Active)
            {
                string e2 = _slot6Effects[_slot6Idx].DisplayName;
                _activeDisplayName = e1 + " + " + e2 + " · " + kName;
            }
            else
            {
                _activeDisplayName = e1 + " · " + kName;
            }
        }

        private static int PickWeightedEffect(Random rng, int excludeIdx)
        {
            float[] weights = new float[] { 0.90f, 0.55f, 1.00f };
            float total = 0f;
            for (int i = 0; i < weights.Length; i++)
            {
                if (i == excludeIdx) weights[i] = 0f;
                total += weights[i];
            }
            float pick = (float)rng.NextDouble() * total;
            float acc = 0f;
            for (int i = 0; i < weights.Length; i++)
            {
                acc += weights[i];
                if (pick <= acc && weights[i] > 0f) return i;
            }
            return (excludeIdx == 0) ? 2 : 0;
        }

        private static float ComputeSlotAlpha(int age, int life, int fade)
        {
            if (fade <= 0) return 1f;
            if (age < fade) return Math.Max(0f, age / (float)fade);
            int rem = life - age;
            if (rem < fade) return Math.Max(0f, rem / (float)fade);
            return 1f;
        }

        public void Draw(IntPtr renderSurfaceHandle, ref AimpVisualData data)
        {
            DrawToBgra(renderSurfaceHandle, _width, _height, ref data);
        }

        public void DrawToBgra(IntPtr bgraPtr, int width, int height, ref AimpVisualData data)
        {
            DrawToBgraInternal(bgraPtr, width, height, ref data, -1f);
        }

        // Deterministic fixed-dt overload for unit tests exercising sub-frame interpolation & BassBounce zoom.
        public void DrawToBgraDeterministic(IntPtr bgraPtr, int width, int height, ref AimpVisualData data, float dtSec)
        {
            DrawToBgraInternal(bgraPtr, width, height, ref data, dtSec);
        }

        private void DrawToBgraInternal(IntPtr bgraPtr, int width, int height, ref AimpVisualData data, float overrideDtSec)
        {
            if (bgraPtr == IntPtr.Zero || width < 64 || height < 64) return;

            lock (_sync)
            {
                if (_disposed) return;
                if (width != _width || height != _height)
                    Resize(width, height);

                // Strict safety guard: never overrun or write mismatched stride if requested size exceeds clamped bounds
                if (width != _width || height != _height) return;

                int frac256 = StepSimulation(ref data, overrideDtSec);

                if (_currSim != null && _prevSim != null)
                {
                    WriteInterpolatedOutput(bgraPtr, frac256);
                }
            }
        }

        // Returns temporal blend factor [0..256] between _prevSim (0) and _currSim (256).
        private unsafe int StepSimulation(ref AimpVisualData vd, float overrideDtSec)
        {
            bool runTick;
            int frac256;

            if (overrideDtSec >= 0f)
            {
                float dt = overrideDtSec > 0.1f ? 0.1f : overrideDtSec;
                _simAccumSec += dt;
                if (_simAccumSec >= SimStepSec)
                {
                    runTick = true;
                    _simAccumSec -= SimStepSec;
                    if (_simAccumSec >= SimStepSec) _simAccumSec = 0f;
                }
                else
                {
                    runTick = false;
                }
                frac256 = (int)((_simAccumSec / SimStepSec) * 256f + 0.5f);
                if (frac256 < 0) frac256 = 0;
                else if (frac256 > 256) frac256 = 256;
            }
            else if (_deterministicStepMode)
            {
                runTick = true;
                _simAccumSec = 0f;
                frac256 = 256;
            }
            else
            {
                double nowSec = _clock.Elapsed.TotalSeconds;
                double rawDt = nowSec - _lastTickSec;
                _lastTickSec = nowSec;
                float dt = (float)rawDt;
                if (dt < 0f) dt = 0f;
                else if (dt > 0.1f) dt = 0.1f;

                _simAccumSec += dt;
                if (_simAccumSec >= SimStepSec)
                {
                    runTick = true;
                    _simAccumSec -= SimStepSec;
                    if (_simAccumSec >= SimStepSec) _simAccumSec = 0f;
                }
                else
                {
                    runTick = false;
                }
                frac256 = (int)((_simAccumSec / SimStepSec) * 256f + 0.5f);
                if (frac256 < 0) frac256 = 0;
                else if (frac256 > 256) frac256 = 256;
            }

            if (!runTick) return frac256;

            AlchemyAudioMetrics m = AnalyzeAudio(ref vd);

            if (_autoCycleEnabled)
                AdvanceAsyncScheduler();

            _bassBounce.Step(_bassBounceActive, m.BigBeat);

            // 1. Run exact WMP ShiftMoveBits ONCE per 32 Hz sim tick: _currSim -> _workSim
            _kernel.ApplyFeedback(_currSim, _workSim, _width, _height);

            // 2. Draw active foreground effects (Slot 2 + independent Slot 6) ONCE onto _workSim
            float a2 = _autoCycleEnabled ? ComputeSlotAlpha(_slot2Age, _slot2Life, _slot2Fade) : 1.0f;
            float a6 = _slot6Active ? (_autoCycleEnabled ? ComputeSlotAlpha(_slot6Age, _slot6Life, _slot6Fade) : 1.0f) : 0.0f;

            fixed (uint* pWork = _workSim)
            {
                if (a2 > 0.01f)
                    _slot2Effects[_slot2Idx].Render(pWork, _width, _height, ref vd, ref m, a2, _rng);
                if (_slot6Active && a6 > 0.01f)
                    _slot6Effects[_slot6Idx].Render(pWork, _width, _height, ref vd, ref m, a6, _rng);
            }

            // 3. Zero-copy 3-buffer rotation: _prevSim <- _currSim <- _workSim <- old _prevSim
            uint[] oldPrev = _prevSim;
            _prevSim = _currSim;
            _currSim = _workSim;
            _workSim = oldPrev;

            return frac256;
        }

        private void AdvanceAsyncScheduler()
        {
            bool nameDirty = false;

            _shiftTicksLeft--;
            if (_shiftTicksLeft <= 0)
            {
                WarpKernelParams nextKp = WarpKernelParams.CreateRandom(_rng, AlchemyKernelKind.CombShear, false);
                _kernel.SetKernel(_width, _height, nextKp, true);
                _shiftTicksLeft = 140 + _rng.Next(280);
                nameDirty = true;
            }

            _slot2Age++;
            if (_slot2Age >= _slot2Life)
            {
                int exclude = _slot6Active ? _slot6Idx : -1;
                _slot2Idx = PickWeightedEffect(_rng, exclude);
                _slot2Effects[_slot2Idx].Randomize(_width, _height, _rng, false, 0);
                _slot2Fade = 18 + _rng.Next(24);
                _slot2Age = 0;
                _slot2Life = 110 + _rng.Next(210);
                nameDirty = true;
            }

            _slot6Age++;
            if (_slot6Age >= _slot6Life)
            {
                _slot6Active = _rng.Next(100) < 70;
                if (_slot6Active)
                {
                    _slot6Idx = PickWeightedEffect(_rng, _slot2Idx);
                    _slot6Effects[_slot6Idx].Randomize(_width, _height, _rng, false, 0);
                }
                _slot6Fade = 20 + _rng.Next(26);
                _slot6Age = 0;
                _slot6Life = 100 + _rng.Next(200);
                nameDirty = true;
            }

            _bassBounceTicksLeft--;
            if (_bassBounceTicksLeft <= 0)
            {
                _bassBounceActive = _rng.Next(100) < 50;
                _bassBounce.Randomize(_rng);
                _bassBounceTicksLeft = 100 + _rng.Next(240);
            }

            if (nameDirty) UpdateDynamicDisplayName();
        }

        private unsafe void WriteInterpolatedOutput(IntPtr bgraPtr, int frac256)
        {
            int w = _width;
            int h = _height;
            int count = w * h;
            float zoom = _bassBounce.Zoom;
            bool useZoom = (zoom < 0.996f);

            fixed (uint* pPrev = _prevSim)
            fixed (uint* pCurr = _currSim)
            {
                uint* pOut = (uint*)bgraPtr.ToPointer();

                if (!useZoom)
                {
                    if (frac256 >= 254)
                    {
                        ulong* src64 = (ulong*)pCurr;
                        ulong* dst64 = (ulong*)pOut;
                        int pairs = count >> 1;
                        for (int i = 0; i < pairs; i++)
                            dst64[i] = src64[i];
                        if ((count & 1) != 0)
                            pOut[count - 1] = pCurr[count - 1];
                    }
                    else if (frac256 <= 2)
                    {
                        ulong* src64 = (ulong*)pPrev;
                        ulong* dst64 = (ulong*)pOut;
                        int pairs = count >> 1;
                        for (int i = 0; i < pairs; i++)
                            dst64[i] = src64[i];
                        if ((count & 1) != 0)
                            pOut[count - 1] = pPrev[count - 1];
                    }
                    else
                    {
                        uint t = (uint)frac256;
                        uint inv = 256u - t;
                        for (int i = 0; i < count; i++)
                        {
                            uint a = pPrev[i];
                            uint b = pCurr[i];
                            uint rb = (((a & 0x00FF00FFu) * inv + (b & 0x00FF00FFu) * t) >> 8) & 0x00FF00FFu;
                            uint g = (((a & 0x0000FF00u) * inv + (b & 0x0000FF00u) * t) >> 8) & 0x0000FF00u;
                            pOut[i] = 0xFF000000u | rb | g;
                        }
                    }
                }
                else
                {
                    float srcW = w * zoom;
                    float srcH = h * zoom;
                    float left = (w - srcW) * 0.5f;
                    float top = (h - srcH) * 0.5f;
                    int stepX16 = (int)((srcW / w) * 65536f);
                    int stepY16 = (int)((srcH / h) * 65536f);
                    int startX16 = (int)(left * 65536f);
                    int curY16 = (int)(top * 65536f);
                    int maxX = w - 1;
                    int maxY = h - 1;

                    uint t = (uint)frac256;
                    uint inv = 256u - t;

                    for (int y = 0; y < h; y++)
                    {
                        int sy = curY16 >> 16;
                        if (sy < 0) sy = 0; else if (sy > maxY) sy = maxY;
                        int srcRow = sy * w;
                        int dstRow = y * w;
                        int curX16 = startX16;

                        if (frac256 >= 254)
                        {
                            for (int x = 0; x < w; x++)
                            {
                                int sx = curX16 >> 16;
                                if (sx < 0) sx = 0; else if (sx > maxX) sx = maxX;
                                pOut[dstRow + x] = pCurr[srcRow + sx];
                                curX16 += stepX16;
                            }
                        }
                        else
                        {
                            for (int x = 0; x < w; x++)
                            {
                                int sx = curX16 >> 16;
                                if (sx < 0) sx = 0; else if (sx > maxX) sx = maxX;
                                int sIdx = srcRow + sx;
                                uint a = pPrev[sIdx];
                                uint b = pCurr[sIdx];
                                uint rb = (((a & 0x00FF00FFu) * inv + (b & 0x00FF00FFu) * t) >> 8) & 0x00FF00FFu;
                                uint g = (((a & 0x0000FF00u) * inv + (b & 0x0000FF00u) * t) >> 8) & 0x0000FF00u;
                                pOut[dstRow + x] = 0xFF000000u | rb | g;
                                curX16 += stepX16;
                            }
                        }
                        curY16 += stepY16;
                    }
                }
            }
        }

        private AlchemyAudioMetrics AnalyzeAudio(ref AimpVisualData vd)
        {
            AlchemyAudioMetrics m = new AlchemyAudioMetrics();
            if (vd.Peaks != null && vd.Peaks.Length >= 2)
            {
                m.PeakL = Clamp01(vd.Peaks[0]);
                m.PeakR = Clamp01(vd.Peaks[1]);
            }

            if (vd.Spectrum != null && vd.Spectrum.Length >= 768)
            {
                float bassSum = 0f;
                for (int i = 1; i <= 8; i++) bassSum += vd.Spectrum[512 + i];
                float midHighSum = 0f;
                for (int i = 16; i < 160; i++) midHighSum += vd.Spectrum[512 + i];

                m.Bass = Clamp01((bassSum / 8f) * 1.25f);
                m.MidHigh = Clamp01((midHighSum / 144f) * 1.65f);
            }

            m.Energy = Clamp01(0.55f * m.Bass + 0.25f * m.MidHigh + 0.20f * (0.5f * (m.PeakL + m.PeakR)));

            _bassHist[_bassHistPos] = m.Bass;
            _bassHistPos = (_bassHistPos + 1) % _bassHist.Length;
            float sum = 0f;
            for (int i = 0; i < _bassHist.Length; i++) sum += _bassHist[i];
            float mean = sum / _bassHist.Length;

            _framesSinceBeat++;
            _framesSinceBigBeat++;

            if (_framesSinceBeat > 9 && m.Bass > 0.24f && m.Bass > mean * 1.08f)
            {
                m.Beat = true;
                _framesSinceBeat = 0;
                if (_framesSinceBigBeat > 20 && m.Bass > 0.58f && m.Bass > mean * 1.16f)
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
                _prevSim = null;
                _currSim = null;
                _workSim = null;
            }
        }
    }
}
