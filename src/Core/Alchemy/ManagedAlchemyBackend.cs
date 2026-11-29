using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace AlchemyWallpaper.Core.Alchemy
{
    // Authentic 1-to-1 MIT WMP Alchemy Engine + Psychedelic Flow & Deep Trance modes (zero Win32 / GDI deps).
    // Features:
    //  - ClassicWmp: exact 32 Hz sim step + 165 Hz SWAR silk interpolation, classic pools, ChromaticPulse == 0f
    //  - PsychedelicFlow: 32 Hz sim + KaleidoHex / SpiralTunnel / LiquidOil + SilkLissajous + Kick Chromatic Breath
    //  - DeepTrance: viscous 20 Hz sim + 165 Hz silk interpolation + dreamy LiquidOil / SpiralTunnel / KaleidoHex
    //  - Display-rate (165 Hz) 3-Band Spectral Flux Onset Detector with inter-tick onset latching
    public sealed class ManagedAlchemyBackend : IVisualizerBackend
    {
        private const float ClassicSimStepSec = 1.0f / 32.0f; // Authentic 32 Hz WMP Alchemy pace
        private const float TranceSimStepSec = 1.0f / 20.0f;  // Viscous hypnotic 20 Hz Deep Trance pace

        private static readonly string[] _showcaseNames = new string[]
        {
            "Atom Balls · Comb Shear",
            "Super Star · Stretch Shift",
            "Wonder Wave · Shift O' Scope",
            "Alchemy Classic · Linear Shift",
            "Kaleidoscope · Stretch Shift",
            "Silk Lissajous · Hex Kaleidoscope",
            "Atom Balls · Spiral Tunnel",
            "Wonder Wave · Liquid Oil"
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

        // Display-rate (165 Hz) 3-Band Spectral Flux Onset Detector + inter-tick latching
        private float _prevSubBass;
        private float _prevMidSnare;
        private float _prevHighHat;
        private float _avgFluxKick = 0.03f;
        private float _avgFluxSnare = 0.025f;
        private float _avgFluxHigh = 0.02f;
        private float _kickCooldownSec;
        private float _snareCooldownSec;
        private float _highCooldownSec;
        private bool _fluxPrimed;
        private bool _pendingKick;
        private bool _pendingSnare;
        private bool _pendingHigh;

        // 3-buffer rotation for zero-copy 32/20 Hz sim + 165 Hz temporal interpolation
        private int _width;
        private int _height;
        private uint[] _prevSim;
        private uint[] _currSim;
        private uint[] _workSim;

        // Asynchronous multi-slot state (measured in sim ticks)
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

        private AlchemyStyle _style = AlchemyStyle.ClassicWmp;
        private volatile float _chromaticPulse;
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

        public float ChromaticPulse
        {
            get { return _chromaticPulse; }
        }

        public float BassBounceZoom
        {
            get { return _bassBounce.Zoom; }
        }

        public AlchemyStyle Style
        {
            get { return _style; }
            set
            {
                lock (_sync)
                {
                    if (_disposed) return;
                    if (_style == value) return;
                    _style = value;
                    if (_style == AlchemyStyle.ClassicWmp)
                        _chromaticPulse = 0f;
                    if (_initialized && _autoCycleEnabled)
                        RerollAllSlotsSmooth();
                }
            }
        }

        public bool AutoCycleEnabled
        {
            get { return _autoCycleEnabled; }
            set { _autoCycleEnabled = value; }
        }

        // When true (used by --self-test, --capture-presets, --capture-ui, and SmokeTest),
        // each DrawToBgra call advances exactly one sim tick regardless of wall-clock speed.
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
                new WonderWaveEffect(_rng),
                new SilkLissajousEffect(_rng)
            };
            _slot6Effects = new IAlchemyDrawEffect[]
            {
                new AtomBallsEffect(_ballCache, _rng),
                new SuperStarEffect(_rng),
                new WonderWaveEffect(_rng),
                new SilkLissajousEffect(_rng)
            };

            _presetIndex = ((initialPresetIndex % _showcaseNames.Length) + _showcaseNames.Length) % _showcaseNames.Length;
            _lastTickSec = _clock.Elapsed.TotalSeconds;

            Resize(width, height);
            InitRandomCombo(_presetIndex, false);
            _initialized = true;
        }

        private float ActiveSimStepSec
        {
            get { return _style == AlchemyStyle.DeepTrance ? TranceSimStepSec : ClassicSimStepSec; }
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

        // Deterministic seeded showcase presets:
        //  0..4: Classic WMP Alchemy (100% authentic & unchanged!)
        //  5..7: Psychedelic modes (KaleidoHex + SilkLissajous, SpiralTunnel + AtomBalls, LiquidOil + WonderWave)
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
                    _chromaticPulse = 0f;
                    _fluxPrimed = false;
                }

                WarpKernelParams kp;
                switch (idx)
                {
                    case 0: // Atom Balls · Comb Shear (Classic WMP)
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

                    case 1: // Super Star · Stretch Shift (Classic WMP)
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

                    case 2: // Wonder Wave · Shift O' Scope (Classic WMP)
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

                    case 3: // Alchemy Classic · Linear Shift (Classic WMP)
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

                    case 4: // Kaleidoscope · Stretch Shift (Classic WMP)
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

                    case 5: // Silk Lissajous · Hex Kaleidoscope (Psychedelic Flow)
                        kp = WarpKernelParams.CreateRandom(_rng, AlchemyKernelKind.KaleidoHex, true);
                        kp.HexPull = 0.065f;
                        kp.HexRotation = 0.024f;
                        kp.HexWedgePhase = 0.18f;
                        kp.ChainEnabled = false;
                        _kernel.SetKernel(_width, _height, kp, !clearBuffer);
                        _slot2Idx = (int)AlchemyEffectKind.SilkLissajous;
                        _slot2Effects[_slot2Idx].Randomize(_width, _height, _rng, true, 5);
                        _slot6Active = false;
                        _bassBounceActive = false;
                        break;

                    case 6: // Atom Balls · Spiral Tunnel (Psychedelic Flow)
                        kp = WarpKernelParams.CreateRandom(_rng, AlchemyKernelKind.SpiralTunnel, true);
                        kp.SpiralPull = 0.095f;
                        kp.SpiralTwist = 0.088f;
                        kp.SpiralPoleX = 0.50f;
                        kp.SpiralPoleY = 0.50f;
                        kp.ChainEnabled = false;
                        _kernel.SetKernel(_width, _height, kp, !clearBuffer);
                        _slot2Idx = (int)AlchemyEffectKind.AtomBalls;
                        _slot2Effects[_slot2Idx].Randomize(_width, _height, _rng, true, 6);
                        _slot6Active = false;
                        _bassBounceActive = true;
                        _bassBounce.Randomize(_rng);
                        break;

                    default: // 7: Wonder Wave · Liquid Oil (Psychedelic Flow / Deep Trance)
                        kp = WarpKernelParams.CreateRandom(_rng, AlchemyKernelKind.LiquidOil, true);
                        kp.OilFreqX = 3.2f;
                        kp.OilFreqY = 2.6f;
                        kp.OilAmpX = 4.4f;
                        kp.OilAmpY = 4.0f;
                        kp.OilPhaseX = 0.7f;
                        kp.OilPhaseY = 2.1f;
                        kp.OilZoom = 0.008f;
                        kp.ChainEnabled = false;
                        _kernel.SetKernel(_width, _height, kp, !clearBuffer);
                        _slot2Idx = (int)AlchemyEffectKind.WonderWave;
                        ((WonderWaveEffect)_slot2Effects[_slot2Idx]).ConfigureLiquidWave(_rng, 7);
                        _slot6Active = false;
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
            WarpKernelParams kp;
            if (_style == AlchemyStyle.ClassicWmp)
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
                kp = WarpKernelParams.CreateRandom(_rng, openK, true);
                if (openK == AlchemyKernelKind.ShiftOScope) kp.ReflectionMode = 0;
            }
            else
            {
                kp = WarpKernelParams.CreateRandomForStyle(_rng, _style);
            }
            _kernel.SetKernel(_width, _height, kp, smoothMorph);
            _shiftTicksLeft = 180 + _rng.Next(240);

            _slot2Idx = PickWeightedEffect(_rng, -1, _style);
            _slot2Effects[_slot2Idx].Randomize(_width, _height, _rng, true, seedHint);
            _slot2Fade = 22;
            _slot2Age = smoothMorph ? 0 : _slot2Fade;
            _slot2Life = 150 + _rng.Next(190);

            _slot6Active = true;
            _slot6Idx = PickWeightedEffect(_rng, _slot2Idx, _style);
            _slot6Effects[_slot6Idx].Randomize(_width, _height, _rng, true, (seedHint + 2) % 8);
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
            WarpKernelParams nextKp = WarpKernelParams.CreateRandomForStyle(_rng, _style);
            if (nextKp.Kind == prevKind)
            {
                if (_style == AlchemyStyle.ClassicWmp)
                {
                    AlchemyKernelKind forced = (AlchemyKernelKind)(((int)prevKind + 1 + _rng.Next(3)) % 4);
                    nextKp = WarpKernelParams.CreateRandom(_rng, forced, true);
                }
                else
                {
                    // Pick a distinct psychedelic kernel
                    AlchemyKernelKind[] psy = new AlchemyKernelKind[]
                    {
                        AlchemyKernelKind.KaleidoHex,
                        AlchemyKernelKind.SpiralTunnel,
                        AlchemyKernelKind.LiquidOil
                    };
                    AlchemyKernelKind alt = psy[0];
                    for (int i = 0; i < psy.Length; i++)
                    {
                        if (psy[i] != prevKind) { alt = psy[i]; break; }
                    }
                    nextKp = WarpKernelParams.CreateRandom(_rng, alt, true);
                }
            }
            if (_deterministicStepMode)
                _kernel.SetKernel(_width, _height, nextKp, true);
            else
                _kernel.BeginSetKernelAsync(_width, _height, nextKp);
            _shiftTicksLeft = (_style == AlchemyStyle.DeepTrance ? 220 : 180) + _rng.Next(240);

            _slot2Idx = PickWeightedEffect(_rng, _slot2Idx, _style);
            _slot2Effects[_slot2Idx].Randomize(_width, _height, _rng, false, 0);
            _slot2Fade = 18;
            _slot2Age = 0;
            _slot2Life = (_style == AlchemyStyle.DeepTrance ? 170 : 140) + _rng.Next(190);

            _slot6Active = _rng.Next(100) < 72;
            if (_slot6Active)
            {
                _slot6Idx = PickWeightedEffect(_rng, _slot2Idx, _style);
                _slot6Effects[_slot6Idx].Randomize(_width, _height, _rng, false, 0);
                _slot6Fade = 22;
                _slot6Age = 0;
                _slot6Life = (_style == AlchemyStyle.DeepTrance ? 140 : 110) + _rng.Next(170);
            }

            _bassBounceActive = _rng.Next(100) < 48;
            _bassBounce.Randomize(_rng);
            _bassBounceTicksLeft = 120 + _rng.Next(220);

            UpdateDynamicDisplayName();
        }

        private void UpdateDynamicDisplayName()
        {
            string e1 = _slot2Effects[_slot2Idx].DisplayName;
            string kName = _kernel.PendingOrCurrentDisplayName;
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

        private static int PickWeightedEffect(Random rng, int excludeIdx, AlchemyStyle style)
        {
            // ClassicWmp uses ONLY the 3 authentic classic effects (AtomBalls, SuperStar, WonderWave).
            // PsychedelicFlow & DeepTrance add SilkLissajous (index 3) alongside the classic effects.
            float[] weights;
            if (style == AlchemyStyle.ClassicWmp)
                weights = new float[] { 0.90f, 0.55f, 1.00f, 0.00f };
            else if (style == AlchemyStyle.PsychedelicFlow)
                weights = new float[] { 0.80f, 0.65f, 0.85f, 1.15f };
            else // DeepTrance
                weights = new float[] { 0.55f, 0.45f, 1.05f, 1.25f };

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

        // Deterministic fixed-dt overload for unit tests exercising sub-frame interpolation, BassBounce zoom, and onsets.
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

                if (width != _width || height != _height) return;

                int frac256 = StepSimulation(ref data, overrideDtSec);

                if (_currSim != null && _prevSim != null)
                {
                    WriteInterpolatedOutput(bgraPtr, frac256);
                }
            }
        }

        // Display-rate (165 Hz) 3-Band Spectral Flux Onset Detector.
        // Runs on EVERY DrawToBgra call so Kick impulses trigger BassBounce + ChromaticPulse on the exact frame,
        // and latches transients into _pendingKick/_pendingSnare/_pendingHigh for the next 32/20 Hz sim tick.
        private void UpdateDisplayRateOnsets(ref AimpVisualData vd, float dtSec)
        {
            if (dtSec < 0.001f) dtSec = 0.001f;
            else if (dtSec > 0.1f) dtSec = 0.1f;

            // Exponential decay of ChromaticPulse (~140 ms optical glass breath); strictly 0 in ClassicWmp
            if (_style == AlchemyStyle.ClassicWmp)
            {
                _chromaticPulse = 0f;
            }
            else if (_chromaticPulse > 0.0005f)
            {
                float decayed = _chromaticPulse * (float)Math.Exp(-dtSec * 7.5);
                _chromaticPulse = decayed < 0.001f ? 0f : decayed;
            }

            if (_kickCooldownSec > 0f) _kickCooldownSec = Math.Max(0f, _kickCooldownSec - dtSec);
            if (_snareCooldownSec > 0f) _snareCooldownSec = Math.Max(0f, _snareCooldownSec - dtSec);
            if (_highCooldownSec > 0f) _highCooldownSec = Math.Max(0f, _highCooldownSec - dtSec);

            if (vd.Spectrum == null || vd.Spectrum.Length < 768) return;

            // Band 1: Sub-Bass Kick (bins 1..6), Band 2: Mid/Snare (bins 7..32), Band 3: Hi-Hat/Sparkle (bins 33..120)
            float subSum = 0f;
            for (int i = 1; i <= 6; i++) subSum += vd.Spectrum[512 + i];
            float midSum = 0f;
            for (int i = 7; i <= 32; i++) midSum += vd.Spectrum[512 + i];
            float highSum = 0f;
            for (int i = 33; i <= 120; i++) highSum += vd.Spectrum[512 + i];

            float sub = subSum / 6f;
            float mid = midSum / 26f;
            float high = highSum / 88f;

            if (!_fluxPrimed)
            {
                _prevSubBass = sub;
                _prevMidSnare = mid;
                _prevHighHat = high;
                _fluxPrimed = true;
                return;
            }

            float fluxKick = sub > _prevSubBass ? (sub - _prevSubBass) : 0f;
            float fluxSnare = mid > _prevMidSnare ? (mid - _prevMidSnare) : 0f;
            float fluxHigh = high > _prevHighHat ? (high - _prevHighHat) : 0f;

            _prevSubBass = sub;
            _prevMidSnare = mid;
            _prevHighHat = high;

            // Short adaptive flux baseline (~0.4s time constant)
            float avgAlpha = 1f - (float)Math.Exp(-dtSec * 3.0);
            _avgFluxKick += (fluxKick - _avgFluxKick) * avgAlpha;
            _avgFluxSnare += (fluxSnare - _avgFluxSnare) * avgAlpha;
            _avgFluxHigh += (fluxHigh - _avgFluxHigh) * avgAlpha;

            bool kick = (_kickCooldownSec <= 0f && sub > 0.24f && fluxKick > Math.Max(0.055f, _avgFluxKick * 1.85f));
            bool snare = (_snareCooldownSec <= 0f && mid > 0.16f && fluxSnare > Math.Max(0.045f, _avgFluxSnare * 1.80f));
            bool hi = (_highCooldownSec <= 0f && high > 0.10f && fluxHigh > Math.Max(0.035f, _avgFluxHigh * 1.75f));

            if (kick)
            {
                _kickCooldownSec = 0.14f;
                _pendingKick = true;

                // Trigger gentle BassBounce ONLY on genuine strong low-frequency hits (sub > 0.32 & peak > 0.28)
                float peakMax = (vd.Peaks != null && vd.Peaks.Length >= 2)
                    ? Math.Max(vd.Peaks[0], vd.Peaks[1])
                    : 0f;
                if (sub > 0.32f && peakMax > 0.28f)
                {
                    float kickStrength = Clamp01((sub - 0.30f) / 0.55f) * Clamp01((peakMax - 0.25f) / 0.55f);
                    float maxZoomPct = _style == AlchemyStyle.ClassicWmp
                        ? 0.028f
                        : (_style == AlchemyStyle.DeepTrance ? 0.032f : 0.045f);
                    _bassBounce.TriggerKick(_bassBounceActive, kickStrength, maxZoomPct);
                }

                if (_style == AlchemyStyle.PsychedelicFlow)
                    _chromaticPulse = 1.0f;
                else if (_style == AlchemyStyle.DeepTrance)
                    _chromaticPulse = Math.Max(_chromaticPulse, 0.55f);
            }

            if (snare)
            {
                _snareCooldownSec = 0.12f;
                _pendingSnare = true;
            }

            if (hi)
            {
                _highCooldownSec = 0.09f;
                _pendingHigh = true;
            }

            // Smooth cushioned display-rate spring update (rests strictly at 1.0f without kicks)
            _bassBounce.UpdateDisplayRate(dtSec, _bassBounceActive);
        }

        // Returns temporal blend factor [0..256] between _prevSim (0) and _currSim (256).
        private unsafe int StepSimulation(ref AimpVisualData vd, float overrideDtSec)
        {
            float simStep = ActiveSimStepSec;
            bool runTick;
            int frac256;
            float frameDt;

            if (overrideDtSec >= 0f)
            {
                frameDt = overrideDtSec > 0.1f ? 0.1f : overrideDtSec;
                _simAccumSec += frameDt;
                if (_simAccumSec >= simStep)
                {
                    runTick = true;
                    _simAccumSec -= simStep;
                    if (_simAccumSec >= simStep) _simAccumSec = 0f;
                }
                else
                {
                    runTick = false;
                }
                frac256 = (int)((_simAccumSec / simStep) * 256f + 0.5f);
                if (frac256 < 0) frac256 = 0;
                else if (frac256 > 256) frac256 = 256;
            }
            else if (_deterministicStepMode)
            {
                frameDt = simStep;
                runTick = true;
                _simAccumSec = 0f;
                frac256 = 256;
            }
            else
            {
                double nowSec = _clock.Elapsed.TotalSeconds;
                double rawDt = nowSec - _lastTickSec;
                _lastTickSec = nowSec;
                frameDt = (float)rawDt;
                if (frameDt < 0f) frameDt = 0f;
                else if (frameDt > 0.1f) frameDt = 0.1f;

                _simAccumSec += frameDt;
                if (_simAccumSec >= simStep)
                {
                    runTick = true;
                    _simAccumSec -= simStep;
                    if (_simAccumSec >= simStep) _simAccumSec = 0f;
                }
                else
                {
                    runTick = false;
                }
                frac256 = (int)((_simAccumSec / simStep) * 256f + 0.5f);
                if (frac256 < 0) frac256 = 0;
                else if (frac256 > 256) frac256 = 256;
            }

            // Always run 165 Hz display-rate Spectral Flux onset detector before deciding whether a sim tick runs
            UpdateDisplayRateOnsets(ref vd, frameDt);

            if (!runTick) return frac256;

            AlchemyAudioMetrics m = AnalyzeAudio(ref vd);
            m.KickOnset = _pendingKick;
            m.SnareOnset = _pendingSnare;
            m.HighOnset = _pendingHigh;
            _pendingKick = false;
            _pendingSnare = false;
            _pendingHigh = false;

            if (_autoCycleEnabled)
                AdvanceAsyncScheduler();

            // 1. Run exact WMP ShiftMoveBits ONCE per sim tick: _currSim -> _workSim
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
                WarpKernelParams nextKp = WarpKernelParams.CreateRandomForStyle(_rng, _style);
                if (_deterministicStepMode)
                    _kernel.SetKernel(_width, _height, nextKp, true);
                else
                    _kernel.BeginSetKernelAsync(_width, _height, nextKp);
                _shiftTicksLeft = (_style == AlchemyStyle.DeepTrance ? 180 : 140) + _rng.Next(280);
                nameDirty = true;
            }

            _slot2Age++;
            if (_slot2Age >= _slot2Life)
            {
                int exclude = _slot6Active ? _slot6Idx : -1;
                _slot2Idx = PickWeightedEffect(_rng, exclude, _style);
                _slot2Effects[_slot2Idx].Randomize(_width, _height, _rng, false, 0);
                _slot2Fade = 18 + _rng.Next(24);
                _slot2Age = 0;
                _slot2Life = (_style == AlchemyStyle.DeepTrance ? 140 : 110) + _rng.Next(210);
                nameDirty = true;
            }

            _slot6Age++;
            if (_slot6Age >= _slot6Life)
            {
                _slot6Active = _rng.Next(100) < 70;
                if (_slot6Active)
                {
                    _slot6Idx = PickWeightedEffect(_rng, _slot2Idx, _style);
                    _slot6Effects[_slot6Idx].Randomize(_width, _height, _rng, false, 0);
                }
                _slot6Fade = 20 + _rng.Next(26);
                _slot6Age = 0;
                _slot6Life = (_style == AlchemyStyle.DeepTrance ? 130 : 100) + _rng.Next(200);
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
            bool useZoom = (zoom < 0.999f);
            bool parallel = (count >= 500000);

            fixed (uint* pPrev = _prevSim)
            fixed (uint* pCurr = _currSim)
            {
                uint* pOut = (uint*)bgraPtr.ToPointer();

                if (!useZoom)
                {
                    if (frac256 >= 254 || frac256 <= 2)
                    {
                        uint* pSrc = frac256 >= 254 ? pCurr : pPrev;
                        int pairs = count >> 1;
                        if (parallel)
                        {
                            IntPtr ipSrc = (IntPtr)pSrc;
                            IntPtr ipOut = bgraPtr;
                            const int strips = 8;
                            Parallel.For(0, strips, delegate(int strip)
                            {
                                int pStart = (int)(((long)strip * pairs) / strips);
                                int pEnd = (int)(((long)(strip + 1) * pairs) / strips);
                                ulong* s64 = (ulong*)ipSrc.ToPointer();
                                ulong* d64 = (ulong*)ipOut.ToPointer();
                                for (int i = pStart; i < pEnd; i++)
                                    d64[i] = s64[i];
                            });
                        }
                        else
                        {
                            ulong* src64 = (ulong*)pSrc;
                            ulong* dst64 = (ulong*)pOut;
                            for (int i = 0; i < pairs; i++)
                                dst64[i] = src64[i];
                        }
                        if ((count & 1) != 0)
                            pOut[count - 1] = pSrc[count - 1];
                    }
                    else
                    {
                        uint t = (uint)frac256;
                        uint inv = 256u - t;
                        if (parallel)
                        {
                            IntPtr ipPrev = (IntPtr)pPrev;
                            IntPtr ipCurr = (IntPtr)pCurr;
                            IntPtr ipOut = bgraPtr;
                            const int strips = 8;
                            Parallel.For(0, strips, delegate(int strip)
                            {
                                int start = (int)(((long)strip * count) / strips);
                                int end = (int)(((long)(strip + 1) * count) / strips);
                                uint* aPtr = (uint*)ipPrev.ToPointer();
                                uint* bPtr = (uint*)ipCurr.ToPointer();
                                uint* oPtr = (uint*)ipOut.ToPointer();
                                for (int i = start; i < end; i++)
                                {
                                    uint a = aPtr[i];
                                    uint b = bPtr[i];
                                    uint rb = (((a & 0x00FF00FFu) * inv + (b & 0x00FF00FFu) * t) >> 8) & 0x00FF00FFu;
                                    uint g = (((a & 0x0000FF00u) * inv + (b & 0x0000FF00u) * t) >> 8) & 0x0000FF00u;
                                    oPtr[i] = 0xFF000000u | rb | g;
                                }
                            });
                        }
                        else
                        {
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
                    int startY16 = (int)(top * 65536f);
                    int maxX = w - 1;
                    int maxY = h - 1;
                    uint t = (uint)frac256;
                    uint inv = 256u - t;

                    if (parallel)
                    {
                        IntPtr ipPrev = (IntPtr)pPrev;
                        IntPtr ipCurr = (IntPtr)pCurr;
                        IntPtr ipOut = bgraPtr;
                        const int strips = 8;
                        Parallel.For(0, strips, delegate(int strip)
                        {
                            int yStart = (strip * h) / strips;
                            int yEnd = ((strip + 1) * h) / strips;
                            WriteZoomRows((uint*)ipPrev.ToPointer(), (uint*)ipCurr.ToPointer(), (uint*)ipOut.ToPointer(),
                                w, yStart, yEnd, startX16, startY16, stepX16, stepY16, maxX, maxY, frac256, t, inv);
                        });
                    }
                    else
                    {
                        WriteZoomRows(pPrev, pCurr, pOut, w, 0, h, startX16, startY16, stepX16, stepY16, maxX, maxY, frac256, t, inv);
                    }
                }
            }
        }

        private static unsafe void WriteZoomRows(
            uint* pPrev, uint* pCurr, uint* pOut,
            int w, int yStart, int yEnd,
            int startX16, int startY16, int stepX16, int stepY16,
            int maxX, int maxY, int frac256, uint t, uint inv)
        {
            int curY16 = startY16 + yStart * stepY16;
            for (int y = yStart; y < yEnd; y++)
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
