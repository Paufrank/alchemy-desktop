using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace AlchemyWallpaper.Core
{
    // Pure-COM WASAPI Loopback capture (Windows) + 512-pt Hann radix-2 FFT + 6 cross-platform oscillation modes.
    public sealed class AudioEngine : IAudioSignalSource
    {
#if !LINUX_PORT && !NETCOREAPP
        private const int ERender = 0;
        private const int EConsole = 0;
        private const uint CLSCTX_ALL = 23;
        private const int AUDCLNT_SHAREMODE_SHARED = 0;
        private const uint AUDCLNT_STREAMFLAGS_LOOPBACK = 0x00020000;
        private const uint AUDCLNT_BUFFERFLAGS_SILENT = 0x00000002;

        private static readonly Guid CLSID_MMDeviceEnumerator = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
        private static readonly Guid IID_IAudioClient = new Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2");
        private static readonly Guid IID_IAudioCaptureClient = new Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317");
        private static readonly Guid SUBTYPE_IEEE_FLOAT = new Guid("00000003-0000-0010-8000-00AA00389B71");

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IntPtr ppDevices);
            int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            int Activate(ref Guid iid, uint dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
            int OpenPropertyStore(int stgmAccess, out IntPtr ppProperties);
            int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
        }

        [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioClient
        {
            int Initialize(int shareMode, uint streamFlags, long hnsBufferDuration, long hnsPeriodicity, IntPtr pFormat, IntPtr audioSessionGuid);
            int GetBufferSize(out uint pNumBufferFrames);
            int GetStreamLatency(out long phnsLatency);
            int GetCurrentPadding(out uint pNumPaddingFrames);
            int IsFormatSupported(int shareMode, IntPtr pFormat, out IntPtr ppClosestMatch);
            int GetMixFormat(out IntPtr ppDeviceFormat);
            int GetDevicePeriod(out long phnsDefaultDevicePeriod, out long phnsMinimumDevicePeriod);
            int Start();
            int Stop();
            int Reset();
            int SetEventHandle(IntPtr eventHandle);
            int GetService(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
        }

        [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioCaptureClient
        {
            int GetBuffer(out IntPtr ppData, out uint pNumFramesToRead, out uint pdwFlags, out ulong pu64DevicePosition, out ulong pu64QPCPosition);
            int ReleaseBuffer(uint numFramesRead);
            int GetNextPacketSize(out uint pNumFramesInNextPacket);
        }

        [DllImport("winmm.dll")]
        private static extern uint timeBeginPeriod(uint uPeriod);

        [DllImport("winmm.dll")]
        private static extern uint timeEndPeriod(uint uPeriod);

        private volatile bool _running;
        private Thread _thread;
#endif

        private readonly object _lock = new object();
        private readonly float[] _ringL = new float[512];
        private readonly float[] _ringR = new float[512];
        private int _ringPos;
        private long _lastSignalTicks;
        private volatile bool _isLiveAudioActive;

        // Reusable DSP buffers (zero per-frame allocations on the render thread)
        private readonly float[] _liveL = new float[512];
        private readonly float[] _liveR = new float[512];
        private readonly float[] _specL = new float[256];
        private readonly float[] _specR = new float[256];
        private readonly float[] _synthWaveL = new float[512];
        private readonly float[] _synthWaveR = new float[512];
        private readonly float[] _synthSpecL = new float[256];
        private readonly float[] _synthSpecR = new float[256];
        private readonly float[] _fftRe = new float[512];
        private readonly float[] _fftIm = new float[512];
        private readonly float[] _hann = new float[512];
        private readonly float[] _smoothSpecL = new float[256];
        private readonly float[] _smoothSpecR = new float[256];
        private float _smoothPeakL;
        private float _smoothPeakR;
        private volatile float _peakL;
        private volatile float _peakR;

        private float _ambientBlend = 1.0f;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private double _lastFrameSec;
        private double _oscPhase;
        private readonly AppSettings _fallbackSettings = new AppSettings();

        public bool IsLiveAudioActive
        {
            get { return _isLiveAudioActive; }
        }

        public float PeakL
        {
            get { return _peakL; }
        }

        public float PeakR
        {
            get { return _peakR; }
        }

        public AudioEngine()
            : this(true)
        {
        }

        public AudioEngine(bool startCapture)
        {
            for (int i = 0; i < 512; i++)
                _hann[i] = 0.5f * (1f - (float)Math.Cos(2.0 * Math.PI * i / 511.0));

            _lastFrameSec = _clock.Elapsed.TotalSeconds;

#if !LINUX_PORT && !NETCOREAPP
            if (startCapture)
            {
                _running = true;
                _thread = new Thread(CaptureLoop);
                _thread.IsBackground = true;
                _thread.Name = "WasapiLoopback";
                _thread.SetApartmentState(ApartmentState.MTA);
                _thread.Start();
            }
#else
            if (startCapture) { }
#endif
        }

#if !LINUX_PORT && !NETCOREAPP
        private void CaptureLoop()
        {
            bool timerBoosted = false;
            try
            {
                timerBoosted = (timeBeginPeriod(1) == 0);
            }
            catch { }

            try
            {
                while (_running)
            {
                IMMDeviceEnumerator enumerator = null;
                IMMDevice device = null;
                IAudioClient client = null;
                IAudioCaptureClient capture = null;
                IntPtr fmtPtr = IntPtr.Zero;
                try
                {
                    Type enumType = Type.GetTypeFromCLSID(CLSID_MMDeviceEnumerator);
                    enumerator = (IMMDeviceEnumerator)Activator.CreateInstance(enumType);
                    if (enumerator.GetDefaultAudioEndpoint(ERender, EConsole, out device) != 0 || device == null)
                    {
                        Thread.Sleep(1500);
                        continue;
                    }

                    string activeDeviceId = null;
                    try { device.GetId(out activeDeviceId); } catch { }

                    Guid iidClient = IID_IAudioClient;
                    object clientObj;
                    if (device.Activate(ref iidClient, CLSCTX_ALL, IntPtr.Zero, out clientObj) != 0)
                    {
                        Thread.Sleep(1500);
                        continue;
                    }
                    client = (IAudioClient)clientObj;

                    if (client.GetMixFormat(out fmtPtr) != 0 || fmtPtr == IntPtr.Zero)
                    {
                        Thread.Sleep(1500);
                        continue;
                    }

                    ushort formatTag = (ushort)Marshal.ReadInt16(fmtPtr, 0);
                    ushort channels = (ushort)Marshal.ReadInt16(fmtPtr, 2);
                    ushort blockAlign = (ushort)Marshal.ReadInt16(fmtPtr, 12);
                    ushort bitsPerSample = (ushort)Marshal.ReadInt16(fmtPtr, 14);
                    bool isFloat = formatTag == 3;
                    if (formatTag == 0xFFFE && Marshal.ReadInt16(fmtPtr, 16) >= 22)
                    {
                        byte[] g = new byte[16];
                        Marshal.Copy(IntPtr.Add(fmtPtr, 24), g, 0, 16);
                        isFloat = new Guid(g) == SUBTYPE_IEEE_FLOAT;
                    }

                    long bufDuration = 200000; // 20 ms low-latency WASAPI loopback buffer
                    if (client.Initialize(AUDCLNT_SHAREMODE_SHARED, AUDCLNT_STREAMFLAGS_LOOPBACK, bufDuration, 0, fmtPtr, IntPtr.Zero) != 0)
                    {
                        Thread.Sleep(1500);
                        continue;
                    }

                    Guid iidCap = IID_IAudioCaptureClient;
                    object capObj;
                    if (client.GetService(ref iidCap, out capObj) != 0)
                    {
                        Thread.Sleep(1500);
                        continue;
                    }
                    capture = (IAudioCaptureClient)capObj;

                    if (client.Start() != 0)
                    {
                        Thread.Sleep(1500);
                        continue;
                    }

                    byte[] tmp = new byte[65536];
                    long lastEndpointCheckTicks = _clock.ElapsedTicks;
                    while (_running)
                    {
                        uint packetFrames;
                        int hr = capture.GetNextPacketSize(out packetFrames);
                        if (hr != 0) break; // Device invalidated -> reconnect

                        if (packetFrames == 0)
                        {
                            // Detect default playback device switch (e.g. speakers -> headphones) when silent >3s
                            long nowTicks = _clock.ElapsedTicks;
                            long lastSig = Interlocked.Read(ref _lastSignalTicks);
                            double silentAge = lastSig == 0 ? 999.0 : (nowTicks - lastSig) / (double)Stopwatch.Frequency;
                            double sinceCheck = (nowTicks - lastEndpointCheckTicks) / (double)Stopwatch.Frequency;
                            if (!string.IsNullOrEmpty(activeDeviceId) && silentAge > 3.0 && sinceCheck >= 1.5)
                            {
                                lastEndpointCheckTicks = nowTicks;
                                IMMDevice checkDev = null;
                                try
                                {
                                    if (enumerator.GetDefaultAudioEndpoint(ERender, EConsole, out checkDev) == 0 && checkDev != null)
                                    {
                                        string curId;
                                        if (checkDev.GetId(out curId) == 0 && !string.IsNullOrEmpty(curId) && !string.Equals(curId, activeDeviceId, StringComparison.Ordinal))
                                            break; // Default endpoint changed -> reconnect!
                                    }
                                }
                                catch { }
                                finally
                                {
                                    if (checkDev != null)
                                    {
                                        try { Marshal.FinalReleaseComObject(checkDev); } catch { }
                                    }
                                }
                            }

                            Thread.Sleep(2);
                            continue;
                        }

                        while (packetFrames > 0 && _running)
                        {
                            IntPtr dataPtr;
                            uint framesRead;
                            uint flags;
                            ulong devPos;
                            ulong qpcPos;
                            hr = capture.GetBuffer(out dataPtr, out framesRead, out flags, out devPos, out qpcPos);
                            if (hr != 0) { packetFrames = 0; break; }

                            try
                            {
                                if (dataPtr != IntPtr.Zero && (flags & AUDCLNT_BUFFERFLAGS_SILENT) == 0)
                                {
                                    int bytes = (int)(framesRead * blockAlign);
                                    if (bytes > 0)
                                    {
                                        if (bytes > tmp.Length) tmp = new byte[bytes];
                                        Marshal.Copy(dataPtr, tmp, 0, bytes);
                                        IngestSamples(tmp, (int)framesRead, channels, bitsPerSample, blockAlign, isFloat);
                                    }
                                }
                            }
                            finally
                            {
                                capture.ReleaseBuffer(framesRead);
                            }

                            if (capture.GetNextPacketSize(out packetFrames) != 0) break;
                        }
                    }
                }
                catch
                {
                    if (_running) Thread.Sleep(1500);
                }
                finally
                {
                    if (fmtPtr != IntPtr.Zero) Marshal.FreeCoTaskMem(fmtPtr);
                    if (client != null)
                    {
                        try { client.Stop(); } catch { }
                        try { Marshal.FinalReleaseComObject(client); } catch { }
                    }
                    if (capture != null)
                    {
                        try { Marshal.FinalReleaseComObject(capture); } catch { }
                    }
                    if (device != null)
                    {
                        try { Marshal.FinalReleaseComObject(device); } catch { }
                    }
                    if (enumerator != null)
                    {
                        try { Marshal.FinalReleaseComObject(enumerator); } catch { }
                    }
                }
            }
            }
            finally
            {
                if (timerBoosted)
                {
                    try { timeEndPeriod(1); } catch { }
                }
            }
        }

        private void IngestSamples(byte[] buf, int frames, int channels, int bitsPerSample, int blockAlign, bool isFloat)
        {
            int step = bitsPerSample / 8;
            if (buf == null || channels < 1 || step < 2 || blockAlign < step) return;
            float maxAbs = 0f;
            int rightOffset = channels > 1 ? step : 0;

            lock (_lock)
            {
                for (int f = 0; f < frames; f++)
                {
                    int off = f * blockAlign;
                    if (off < 0 || off + rightOffset + step > buf.Length) break;
                    float l = ReadSample(buf, off, bitsPerSample, isFloat);
                    float r = channels > 1 ? ReadSample(buf, off + rightOffset, bitsPerSample, isFloat) : l;
                    if (l > 1f) l = 1f; else if (l < -1f) l = -1f;
                    if (r > 1f) r = 1f; else if (r < -1f) r = -1f;

                    float a = Math.Abs(l) + Math.Abs(r);
                    if (a > maxAbs) maxAbs = a;

                    _ringL[_ringPos] = l;
                    _ringR[_ringPos] = r;
                    _ringPos = (_ringPos + 1) & 511;
                }
            }

            if (maxAbs > 0.004f)
                Interlocked.Exchange(ref _lastSignalTicks, _clock.ElapsedTicks);
        }

        private static float ReadSample(byte[] buf, int off, int bits, bool isFloat)
        {
            if (isFloat && bits == 32) return BitConverter.ToSingle(buf, off);
            if (!isFloat && bits == 16) return BitConverter.ToInt16(buf, off) / 32768f;
            if (!isFloat && bits == 24)
            {
                int s = buf[off] | (buf[off + 1] << 8) | ((sbyte)buf[off + 2] << 16);
                return s / 8388608f;
            }
            if (!isFloat && bits == 32) return BitConverter.ToInt32(buf, off) / 2147483648f;
            return 0f;
        }
#endif

        // Cross-platform PCM injection entry point (usable by Linux PipeWire / macOS CoreAudio backends).
        public void PushStereoSamples(float[] left, float[] right, int count)
        {
            if (left == null || right == null || count <= 0) return;
            int n = Math.Min(count, Math.Min(left.Length, right.Length));
            float maxAbs = 0f;
            lock (_lock)
            {
                for (int i = 0; i < n; i++)
                {
                    float l = Clamp1(left[i]);
                    float r = Clamp1(right[i]);
                    float a = Math.Abs(l) + Math.Abs(r);
                    if (a > maxAbs) maxAbs = a;
                    _ringL[_ringPos] = l;
                    _ringR[_ringPos] = r;
                    _ringPos = (_ringPos + 1) & 511;
                }
            }
            if (maxAbs > 0.004f)
                Interlocked.Exchange(ref _lastSignalTicks, _clock.ElapsedTicks);
        }

        public void FillVisualData(ref AimpVisualData vd, AppSettings settings)
        {
            double nowSec = _clock.Elapsed.TotalSeconds;
            double dt = nowSec - _lastFrameSec;
            _lastFrameSec = nowSec;
            FillVisualDataCore(ref vd, settings, dt, -1.0);
        }

        // Deterministic step helper for headless tests (advances phase/smoothing cleanly without wall-clock flakiness).
        public void StepDeterministic(ref AimpVisualData vd, AppSettings settings, double dtSec)
        {
            StepDeterministic(ref vd, settings, dtSec, -1.0);
        }

        public void StepDeterministic(ref AimpVisualData vd, AppSettings settings, double dtSec, double overrideSilentSec)
        {
            FillVisualDataCore(ref vd, settings, dtSec, overrideSilentSec);
        }

        private void FillVisualDataCore(ref AimpVisualData vd, AppSettings settings, double dt, double overrideSilentSec)
        {
            AppSettings cfg = settings != null ? settings : _fallbackSettings;

            if (dt < 0.0005) dt = 0.0005;
            else if (dt > 0.1) dt = 0.1;

            float audioGain = ClampRange(cfg.AudioGain, 0.2f, 4.0f);
            float smoothing = ClampRange(cfg.Smoothing, 0.0f, 0.95f);
            float oscSpeed = ClampRange(cfg.OscSpeed, 0.2f, 3.0f);
            float oscEnergy = ClampRange(cfg.OscEnergy, 0.2f, 1.5f);
            double silenceTimeout = ClampRange(cfg.SilenceTimeoutSec, 0.5f, 10.0f);
            OscillationMode mode = cfg.OscillationMode;

            // Smooth phase integration so live speed slider changes never cause phase jumps
            _oscPhase += dt * oscSpeed;
            double t = _oscPhase;

            double silentSec;
            if (overrideSilentSec >= 0.0)
            {
                silentSec = overrideSilentSec;
            }
            else
            {
                long lastTicks = Interlocked.Read(ref _lastSignalTicks);
                silentSec = lastTicks == 0 ? 999.0 : (_clock.ElapsedTicks - lastTicks) / (double)Stopwatch.Frequency;
            }
            bool hasLiveAudio = silentSec < silenceTimeout;

            bool usesLive = (mode == OscillationMode.Auto || mode == OscillationMode.SystemOnly);
            _isLiveAudioActive = usesLive && hasLiveAudio;

            float targetAmbient;
            if (mode == OscillationMode.SystemOnly)
                targetAmbient = 0f;
            else if (mode == OscillationMode.Auto)
                targetAmbient = hasLiveAudio ? 0f : 1f;
            else
                targetAmbient = 1f;

            // Frame-rate independent blend (~0.3s transition across 15Hz..240Hz)
            float blendStep = 1f - (float)Math.Exp(-dt * 5.0);
            _ambientBlend += (targetAmbient - _ambientBlend) * blendStep;
            if (_ambientBlend < 0.0005f && targetAmbient == 0f) _ambientBlend = 0f;
            if (_ambientBlend > 0.9995f && targetAmbient == 1f) _ambientBlend = 1f;

            float amb = _ambientBlend;
            float live = 1f - amb;

            // 1. Live WASAPI waveform & FFT spectrum when active
            float peakL = 0f;
            float peakR = 0f;
            if (live > 0.001f && hasLiveAudio)
            {
                lock (_lock)
                {
                    int p = _ringPos;
                    for (int i = 0; i < 512; i++)
                    {
                        float l = Clamp1(_ringL[(p + i) & 511] * audioGain);
                        float r = Clamp1(_ringR[(p + i) & 511] * audioGain);
                        _liveL[i] = l;
                        _liveR[i] = r;
                        float al = Math.Abs(l); if (al > peakL) peakL = al;
                        float ar = Math.Abs(r); if (ar > peakR) peakR = ar;
                    }
                }
                ComputeSpectrum(_liveL, _specL);
                ComputeSpectrum(_liveR, _specR);
            }
            else
            {
                Array.Clear(_liveL, 0, 512);
                Array.Clear(_liveR, 0, 512);
                Array.Clear(_specL, 0, 256);
                Array.Clear(_specR, 0, 256);
            }

            // 2. Synthetic oscillation generator when needed
            float synthPeakL = 0f;
            float synthPeakR = 0f;
            if (amb > 0.001f)
            {
                // Normalize energy scale so default 0.80 produces 1.0x nominal amplitude
                float energyScale = oscEnergy / 0.80f;
                OscillationMode synthMode = (mode == OscillationMode.Auto || mode == OscillationMode.SystemOnly)
                    ? OscillationMode.AmbientChill
                    : mode;

                switch (synthMode)
                {
                    case OscillationMode.SynthPulse:
                        GenerateSynthPulse(t, energyScale, out synthPeakL, out synthPeakR);
                        break;
                    case OscillationMode.ElectricStorm:
                        GenerateElectricStorm(t, energyScale, out synthPeakL, out synthPeakR);
                        break;
                    case OscillationMode.HarmonicLissajous:
                        GenerateHarmonicLissajous(t, energyScale, out synthPeakL, out synthPeakR);
                        break;
                    case OscillationMode.AmbientChill:
                    default:
                        GenerateAmbientChill(t, energyScale, out synthPeakL, out synthPeakR);
                        break;
                }
            }

            // 3. Mix waveform
            for (int i = 0; i < 512; i++)
            {
                float wl = Clamp1(live * _liveL[i] + amb * _synthWaveL[i]);
                float wr = Clamp1(live * _liveR[i] + amb * _synthWaveR[i]);
                vd.WaveForm[i] = wl;
                vd.WaveForm[512 + i] = wr;
            }

            // 4. Mix & apply asymmetric fast-attack (~5-10ms) / smooth-release spectrum smoothing
            float attackAlpha = 1f - (float)Math.Exp(-dt * 45.0);
            float releaseKeep = smoothing <= 0.0001f ? 0f : (float)Math.Pow(smoothing, dt * 30.0);
            float releaseAlpha = 1f - releaseKeep;

            for (int i = 0; i < 256; i++)
            {
                float sl = Clamp01(live * _specL[i] + amb * _synthSpecL[i]);
                float sr = Clamp01(live * _specR[i] + amb * _synthSpecR[i]);

                float prevL = _smoothSpecL[i];
                float prevR = _smoothSpecR[i];
                _smoothSpecL[i] = prevL + (sl - prevL) * (sl > prevL ? attackAlpha : releaseAlpha);
                _smoothSpecR[i] = prevR + (sr - prevR) * (sr > prevR ? attackAlpha : releaseAlpha);

                vd.Spectrum[i] = _smoothSpecL[i];
                vd.Spectrum[256 + i] = _smoothSpecR[i];
                vd.Spectrum[512 + i] = 0.5f * (_smoothSpecL[i] + _smoothSpecR[i]);
            }

            // 5. Mix & apply asymmetric fast-attack / smooth-release peak tracking
            float rawPeakL = Clamp01(live * Math.Min(1f, peakL * 1.4f) + amb * synthPeakL);
            float rawPeakR = Clamp01(live * Math.Min(1f, peakR * 1.4f) + amb * synthPeakR);
            float peakReleaseAlpha = 1f - (releaseKeep * 0.65f);
            _smoothPeakL += (rawPeakL - _smoothPeakL) * (rawPeakL > _smoothPeakL ? attackAlpha : peakReleaseAlpha);
            _smoothPeakR += (rawPeakR - _smoothPeakR) * (rawPeakR > _smoothPeakR ? attackAlpha : peakReleaseAlpha);
            float outPeakL = Clamp01(_smoothPeakL);
            float outPeakR = Clamp01(_smoothPeakR);
            vd.Peaks[0] = outPeakL;
            vd.Peaks[1] = outPeakR;
            _peakL = outPeakL;
            _peakR = outPeakR;
        }

        // Mode 2 (and Auto fallback): Smooth organic chill flow
        private void GenerateAmbientChill(double t, float energy, out float peakL, out float peakR)
        {
            double beat = 0.5 + 0.5 * Math.Sin(t * 2.4 + 0.6 * Math.Sin(t * 0.53));
            double sway = 0.5 + 0.5 * Math.Cos(t * 1.17);
            double driftL = Math.Sin(t * 0.9);
            double driftR = Math.Cos(t * 0.7);

            for (int i = 0; i < 512; i++)
            {
                double x = i / 512.0;
                double wL = (0.42 * beat + 0.15) * Math.Sin(x * 14.0 + t * 3.1)
                          + 0.26 * Math.Sin(x * 37.0 - t * 4.7 + driftL)
                          + 0.16 * Math.Cos(x * 73.0 + t * 6.3);
                double wR = (0.42 * sway + 0.15) * Math.Cos(x * 13.0 + t * 2.8)
                          + 0.26 * Math.Sin(x * 33.0 + t * 4.1 + driftR)
                          + 0.16 * Math.Sin(x * 69.0 - t * 5.9);
                _synthWaveL[i] = Clamp1((float)(wL * energy));
                _synthWaveR[i] = Clamp1((float)(wR * energy));
            }

            for (int i = 0; i < 256; i++)
            {
                double decay = Math.Exp(-i / 48.0);
                double sL = decay * (0.45 + 0.45 * Math.Sin(i * 0.11 + t * 2.9) * beat);
                double sR = decay * (0.45 + 0.45 * Math.Cos(i * 0.10 - t * 2.5) * sway);
                _synthSpecL[i] = Clamp01((float)(sL * energy));
                _synthSpecR[i] = Clamp01((float)(sR * energy));
            }

            peakL = Clamp01((float)((0.48 + 0.34 * beat) * energy));
            peakR = Clamp01((float)((0.48 + 0.34 * sway) * energy));
        }

        // Mode 3: Rhythmic bass pulse & electronic beat (~120 BPM at speed=1.0)
        private void GenerateSynthPulse(double t, float energy, out float peakL, out float peakR)
        {
            double beatPos = (t * 2.0) - Math.Floor(t * 2.0);           // 2 beats/sec = 120 BPM
            double kick = Math.Pow(1.0 - beatPos, 3.2);                 // Sharp attack, smooth decay
            double offPos = (t * 2.0 + 0.5) - Math.Floor(t * 2.0 + 0.5);
            double offBeat = Math.Pow(1.0 - offPos, 4.5);
            double barPos = (t * 0.5) - Math.Floor(t * 0.5);
            double arpFreq = 18.0 + 14.0 * Math.Floor(barPos * 4.0);    // 4-step arpeggio
            double pan = 0.5 + 0.5 * Math.Sin(t * 1.57);

            for (int i = 0; i < 512; i++)
            {
                double x = i / 512.0;
                // Sub-bass kick + crisp harmonic lead + rhythmic hi-hat ripple
                double subL = (0.58 * kick + 0.12) * Math.Sin(x * 8.0 + t * 5.0);
                double subR = (0.58 * kick + 0.12) * Math.Sin(x * 8.0 + t * 5.0 + 0.35);
                double leadL = (0.28 + 0.24 * pan) * Math.Sin(x * arpFreq + t * 7.5);
                double leadR = (0.28 + 0.24 * (1.0 - pan)) * Math.Cos(x * (arpFreq + 2.0) - t * 7.2);
                double hat = 0.18 * offBeat * Math.Sin(x * 110.0 + t * 19.0);

                _synthWaveL[i] = Clamp1((float)((subL + leadL + hat) * energy));
                _synthWaveR[i] = Clamp1((float)((subR + leadR - hat) * energy));
            }

            for (int i = 0; i < 256; i++)
            {
                double bass = Math.Exp(-i / 14.0) * (0.22 + 0.78 * kick);
                double midCenter = 44.0 + 26.0 * Math.Sin(t * 1.25);
                double midDist = (i - midCenter) / 18.0;
                double mid = Math.Exp(-midDist * midDist) * (0.35 + 0.45 * offBeat);
                double highs = Math.Exp(-(i - 140.0) * (i - 140.0) / 900.0) * (0.08 + 0.48 * offBeat);

                double sL = bass + mid * (0.7 + 0.3 * pan) + highs;
                double sR = bass + mid * (0.7 + 0.3 * (1.0 - pan)) + highs * 0.9;
                _synthSpecL[i] = Clamp01((float)(sL * energy));
                _synthSpecR[i] = Clamp01((float)(sR * energy));
            }

            peakL = Clamp01((float)((0.35 + 0.60 * kick + 0.10 * offBeat) * energy));
            peakR = Clamp01((float)((0.35 + 0.55 * kick + 0.15 * offBeat) * energy));
        }

        // Mode 4: Energetic high-harmonic surges & FM lightning bursts
        private void GenerateElectricStorm(double t, float energy, out float peakL, out float peakR)
        {
            double surgeA = Math.Pow(0.5 + 0.5 * Math.Sin(t * 3.7 + 1.4 * Math.Sin(t * 1.31)), 2.2);
            double surgeB = Math.Pow(0.5 + 0.5 * Math.Cos(t * 4.3 - 1.2 * Math.Cos(t * 1.73)), 2.2);
            double flash = Math.Pow(0.5 + 0.5 * Math.Sin(t * 7.9 + 2.1 * Math.Sin(t * 2.9)), 6.0);
            double fmDepthL = 1.6 + 2.8 * surgeA;
            double fmDepthR = 1.6 + 2.8 * surgeB;

            for (int i = 0; i < 512; i++)
            {
                double x = i / 512.0;
                double wL = (0.38 + 0.34 * surgeA) * Math.Sin(x * 26.0 + t * 8.4 + fmDepthL * Math.Sin(x * 11.0 - t * 5.2))
                          + (0.22 + 0.25 * flash) * Math.Sin(x * 95.0 + t * 17.3)
                          + 0.15 * Math.Cos(x * 163.0 - t * 23.1);
                double wR = (0.38 + 0.34 * surgeB) * Math.Cos(x * 29.0 - t * 8.1 + fmDepthR * Math.Cos(x * 13.0 + t * 5.6))
                          + (0.22 + 0.25 * flash) * Math.Cos(x * 101.0 - t * 18.7)
                          + 0.15 * Math.Sin(x * 157.0 + t * 21.9);

                _synthWaveL[i] = Clamp1((float)(wL * energy));
                _synthWaveR[i] = Clamp1((float)(wR * energy));
            }

            for (int i = 0; i < 256; i++)
            {
                double rumble = Math.Exp(-i / 28.0) * (0.35 + 0.55 * surgeA);
                double arcPosL = 60.0 + 110.0 * (0.5 + 0.5 * Math.Sin(t * 2.7 + i * 0.02));
                double arcPosR = 60.0 + 110.0 * (0.5 + 0.5 * Math.Cos(t * 2.9 - i * 0.02));
                double dL = (i - arcPosL) / 22.0;
                double dR = (i - arcPosR) / 22.0;
                double sparkL = Math.Exp(-dL * dL) * (0.45 + 0.55 * flash);
                double sparkR = Math.Exp(-dR * dR) * (0.45 + 0.55 * flash);
                double highCrack = Math.Exp(-Math.Abs(i - 185.0) / 36.0) * (0.20 + 0.60 * surgeB) * (0.5 + 0.5 * Math.Sin(i * 0.45 + t * 14.0));

                _synthSpecL[i] = Clamp01((float)((rumble + sparkL + highCrack) * energy));
                _synthSpecR[i] = Clamp01((float)((rumble * 0.9 + sparkR + highCrack) * energy));
            }

            peakL = Clamp01((float)((0.45 + 0.35 * surgeA + 0.25 * flash) * energy));
            peakR = Clamp01((float)((0.45 + 0.35 * surgeB + 0.25 * flash) * energy));
        }

        // Mode 5: Phase-shifted stereo harmonic waves for symmetric Lissajous & mandala patterns
        private void GenerateHarmonicLissajous(double t, float energy, out float peakL, out float peakR)
        {
            // Slowly morph harmonic ratios (2:3 -> 3:4 -> 4:5 -> 3:2)
            double morph = 0.5 + 0.5 * Math.Sin(t * 0.35);
            double freqA = 2.0 + 2.0 * morph;
            double freqB = 3.0 + 1.5 * (1.0 - morph);
            double phaseShift = Math.PI * 0.5 + 0.65 * Math.Sin(t * 0.6);
            double breathe = 0.62 + 0.26 * Math.Sin(t * 1.4);

            for (int i = 0; i < 512; i++)
            {
                double theta = (i / 512.0) * (2.0 * Math.PI * 3.0);
                double wL = 0.60 * Math.Sin(freqA * theta + t * 2.2)
                          + 0.28 * Math.Sin(freqB * 2.0 * theta - t * 3.3);
                double wR = 0.60 * Math.Sin(freqB * theta + t * 2.2 + phaseShift)
                          + 0.28 * Math.Cos(freqA * 2.0 * theta + t * 3.3);

                _synthWaveL[i] = Clamp1((float)(wL * breathe * energy));
                _synthWaveR[i] = Clamp1((float)(wR * breathe * energy));
            }

            double bin1 = 12.0 + freqA * 8.0;
            double bin2 = 34.0 + freqB * 14.0;
            double bin3 = 96.0 + 36.0 * Math.Sin(t * 0.8);

            for (int i = 0; i < 256; i++)
            {
                double g1 = Math.Exp(-(i - bin1) * (i - bin1) / 38.0) * 0.82;
                double g2 = Math.Exp(-(i - bin2) * (i - bin2) / 55.0) * 0.68;
                double g3 = Math.Exp(-(i - bin3) * (i - bin3) / 90.0) * 0.45;
                double baseGlow = Math.Exp(-i / 64.0) * 0.22;

                double sL = (baseGlow + g1 + g2 * 0.85 + g3) * breathe;
                double sR = (baseGlow + g1 * 0.85 + g2 + g3) * breathe;
                _synthSpecL[i] = Clamp01((float)(sL * energy));
                _synthSpecR[i] = Clamp01((float)(sR * energy));
            }

            peakL = Clamp01((float)((0.50 + 0.30 * breathe) * energy));
            peakR = Clamp01((float)((0.50 + 0.30 * breathe) * energy));
        }

        private void ComputeSpectrum(float[] samples, float[] outBins)
        {
            const int n = 512;
            for (int i = 0; i < n; i++)
            {
                _fftRe[i] = samples[i] * _hann[i];
                _fftIm[i] = 0f;
            }

            // Bit-reversal permutation
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j)
                {
                    float tr = _fftRe[i];
                    _fftRe[i] = _fftRe[j];
                    _fftRe[j] = tr;
                }
            }

            // Iterative radix-2 Cooley-Tukey FFT
            for (int len = 2; len <= n; len <<= 1)
            {
                double ang = -2.0 * Math.PI / len;
                float wlenR = (float)Math.Cos(ang);
                float wlenI = (float)Math.Sin(ang);
                int half = len >> 1;
                for (int i = 0; i < n; i += len)
                {
                    float wR = 1f;
                    float wI = 0f;
                    for (int j = 0; j < half; j++)
                    {
                        int u = i + j;
                        int v = u + half;
                        float vr = _fftRe[v] * wR - _fftIm[v] * wI;
                        float vi = _fftRe[v] * wI + _fftIm[v] * wR;
                        _fftRe[v] = _fftRe[u] - vr;
                        _fftIm[v] = _fftIm[u] - vi;
                        _fftRe[u] += vr;
                        _fftIm[u] += vi;
                        float nextR = wR * wlenR - wI * wlenI;
                        wI = wR * wlenI + wI * wlenR;
                        wR = nextR;
                    }
                }
            }

            for (int i = 0; i < 256; i++)
            {
                float mag = (float)Math.Sqrt(_fftRe[i] * _fftRe[i] + _fftIm[i] * _fftIm[i]) / 64f;
                outBins[i] = Clamp01((float)Math.Log(1.0 + mag * 4.0) * 0.65f);
            }
        }

        private static float Clamp1(float v) { return v > 1f ? 1f : (v < -1f ? -1f : v); }
        private static float Clamp01(float v) { return v > 1f ? 1f : (v < 0f ? 0f : v); }
        private static float ClampRange(float v, float min, float max) { return v < min ? min : (v > max ? max : v); }

        public void Dispose()
        {
#if !LINUX_PORT && !NETCOREAPP
            _running = false;
            if (_thread != null && _thread.IsAlive)
                _thread.Join(500);
#endif
        }
    }
}
