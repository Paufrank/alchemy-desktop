using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using AlchemyWallpaper.Core;
using AlchemyWallpaper.Core.Alchemy;
using AlchemyWallpaper.Platform.Windows;
using AlchemyWallpaper.UI;

namespace AlchemyWallpaper
{
    internal static class Autostart
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "AlchemyWallpaper";

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    object v = key != null ? key.GetValue(ValueName) : null;
                    return v != null && !string.IsNullOrEmpty(v.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        public static void SetEnabled(bool enable)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (key == null) return;
                    if (enable)
                        key.SetValue(ValueName, "\"" + Application.ExecutablePath + "\" --minimized");
                    else
                        key.DeleteValue(ValueName, false);
                }
            }
            catch
            {
            }
        }
    }

    internal sealed class WallpaperAppContext : ApplicationContext, IWallpaperController
    {
        private readonly AppSettings _settings;
        private readonly Icon _sharedIcon;
        private readonly AudioEngine _audio;
        private readonly DesktopWallpaperHost _host;
        private readonly TrayController _tray;
        private readonly EventWaitHandle _wakeupEvent;
        private readonly RegisteredWaitHandle _wakeupRegistration;
        private bool _exiting;

        public AppSettings CurrentSettings { get { return _settings; } }
        public bool IsWallpaperAttached { get { return _host.IsAttached; } }
        public string ActivePresenterInfo { get { return _host.ActivePresenterInfo; } }
        public string CurrentEffectName { get { return _host.CurrentEffectName; } }
        public bool IsLiveAudioActive { get { return _audio.IsLiveAudioActive; } }
        public int MonitorRefreshHz { get { return _host.MonitorRefreshHz; } }
        public float PeakL { get { return _audio.PeakL; } }
        public float PeakR { get { return _audio.PeakR; } }

        public bool IsPaused
        {
            get { return _host.Paused; }
            set
            {
                _host.Paused = value;
                if (_tray != null) _tray.RefreshState();
            }
        }

        public WallpaperAppContext(string legacyDllPath, AppSettings settings, bool windowedOnly, bool openSettingsOnStart, EventWaitHandle wakeupEvent)
        {
            _settings = settings;
            _sharedIcon = Native.TryExtractExeIcon();
            _audio = new AudioEngine(true);
            _host = new DesktopWallpaperHost(legacyDllPath, _audio, _settings, windowedOnly, _sharedIcon);
            _host.FormClosed += OnHostClosed;

            _host.Show();

            _tray = new TrayController(this, openSettingsOnStart, _sharedIcon);

            _wakeupEvent = wakeupEvent;
            if (_wakeupEvent != null)
            {
                _wakeupRegistration = ThreadPool.RegisterWaitForSingleObject(
                    _wakeupEvent, OnWakeupSignaled, null, -1, false);
            }
        }

        private void OnWakeupSignaled(object state, bool timedOut)
        {
            if (_exiting || _host == null || _host.IsDisposed) return;
            try
            {
                if (_host.SurfaceHandle != IntPtr.Zero)
                {
                    _host.BeginInvoke((MethodInvoker)delegate
                    {
                        if (!_exiting && _tray != null)
                            _tray.ShowSettingsWindow();
                    });
                }
            }
            catch
            {
            }
        }

        public void ApplySettings(AppSettings updated, bool save)
        {
            if (updated == null) return;
            string prevLang = _settings.Language;
            _settings.CopyFrom(updated);
            _host.ApplySettings(_settings);
            if (save) _settings.Save();
            if (_tray != null && !string.Equals(prevLang, _settings.Language, StringComparison.OrdinalIgnoreCase))
            {
                _tray.RefreshLanguage();
            }
        }

        public bool BlitLivePreview(IntPtr hdc, int width, int height)
        {
            if (_exiting || _host == null || _host.IsDisposed)
                return false;
            return _host.BlitCurrentFrameToDc(hdc, width, height);
        }

        public void RestartEffect()
        {
            _host.RestartEffect();
            if (_tray != null) _tray.RefreshState();
        }

        public void TogglePreviewWindow()
        {
            _host.TogglePreviewWindow(_sharedIcon != null ? _sharedIcon : (_tray != null ? _tray.AppIcon : null));
        }

        public bool IsAutostartEnabled()
        {
            return Autostart.IsEnabled();
        }

        public void SetAutostartEnabled(bool enabled)
        {
            Autostart.SetEnabled(enabled);
        }

        public void RequestExit()
        {
            if (_exiting) return;
            _exiting = true;
            if (_host != null && !_host.IsDisposed)
            {
                _host.Close();
            }
            else
            {
                ExitThread();
            }
        }

        private void OnHostClosed(object sender, FormClosedEventArgs e)
        {
            _exiting = true;
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _exiting = true;
                if (_wakeupRegistration != null)
                {
                    try { _wakeupRegistration.Unregister(null); } catch { }
                }
                if (_tray != null)
                {
                    try { _tray.Dispose(); } catch { }
                }
                if (_host != null && !_host.IsDisposed)
                {
                    try { _host.Dispose(); } catch { }
                }
                if (_audio != null)
                {
                    try { _audio.Dispose(); } catch { }
                }
                if (_sharedIcon != null)
                {
                    try { _sharedIcon.Dispose(); } catch { }
                }
            }
            base.Dispose(disposing);
        }
    }

    // Headless test controller backed by a real live ManagedAlchemyBackend DIB frame for --capture-ui
    internal sealed class CaptureUiController : IWallpaperController
    {
        private readonly AppSettings _settings;
        private readonly IntPtr _memDc;
        private readonly int _srcW;
        private readonly int _srcH;
        private readonly int _hz;
        private readonly float _peakL;
        private readonly float _peakR;
        private readonly string _effectName;

        public CaptureUiController(AppSettings settings, IntPtr memDc, int srcW, int srcH, int hz, float peakL, float peakR, string effectName)
        {
            _settings = settings;
            _memDc = memDc;
            _srcW = srcW;
            _srcH = srcH;
            _hz = hz;
            _peakL = peakL;
            _peakR = peakR;
            _effectName = effectName;
        }

        public AppSettings CurrentSettings { get { return _settings; } }
        public bool IsPaused { get; set; }
        public bool IsWallpaperAttached { get { return true; } }
        public string ActivePresenterInfo { get { return "DirectComposition + HLSL (HW)"; } }
        public string CurrentEffectName { get { return _effectName; } }
        public bool IsLiveAudioActive { get { return true; } }
        public int MonitorRefreshHz { get { return _hz; } }
        public float PeakL { get { return _peakL; } }
        public float PeakR { get { return _peakR; } }

        public void ApplySettings(AppSettings updated, bool save)
        {
            if (updated != null) _settings.CopyFrom(updated);
        }

        public bool BlitLivePreview(IntPtr hdc, int width, int height)
        {
            if (_memDc == IntPtr.Zero || width < 1 || height < 1) return false;
            Native.SetStretchBltMode(hdc, Native.HALFTONE);
            Native.SetBrushOrgEx(hdc, 0, 0, IntPtr.Zero);
            return Native.StretchBlt(hdc, 0, 0, width, height, _memDc, 0, 0, _srcW, _srcH, Native.SRCCOPY);
        }

        public void RestartEffect() { }
        public void TogglePreviewWindow() { }
        public bool IsAutostartEnabled() { return false; }
        public void SetAutostartEnabled(bool enabled) { }
        public void RequestExit() { }
    }

    internal static class Program
    {
        private const string MutexName = "Local\\AlchemyWallpaper_SingleInstance";
        private const string WakeupEventName = "Local\\AlchemyWallpaper_WakeupEvent";

        [STAThread]
        private static int Main(string[] args)
        {
            try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); } // PER_MONITOR_AWARE_V2
            catch { try { Native.SetProcessDPIAware(); } catch { } }

            bool windowed = false;
            bool minimized = false;
            string selfTestPng = null;
            string captureUiDir = null;
            string capturePresetsDir = null;
            string legacyDllPath = null;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--window" || a == "-w") windowed = true;
                else if (a == "--minimized" || a == "-m") minimized = true;
                else if (a == "--self-test" && i + 1 < args.Length) selfTestPng = args[++i];
                else if ((a == "--capture-ui" || a == "--screenshot-ui") && i + 1 < args.Length) captureUiDir = args[++i];
                else if (a == "--capture-presets" && i + 1 < args.Length) capturePresetsDir = args[++i];
                else if (a == "--legacy-dll" && i + 1 < args.Length) legacyDllPath = args[++i];
                else if (a == "--install-autostart") { Autostart.SetEnabled(true); return 0; }
                else if (a == "--uninstall-autostart") { Autostart.SetEnabled(false); return 0; }
            }

            if (!string.IsNullOrEmpty(legacyDllPath) && !File.Exists(legacyDllPath))
            {
                string msg = "Legacy DLL not found: " + legacyDllPath;
                Native.LogDebug("Startup error: " + msg);
                Console.Error.WriteLine("ERROR: " + msg);
                if (selfTestPng == null && capturePresetsDir == null && captureUiDir == null)
                {
                    MessageBox.Show(msg, "Alchemy Desktop", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                return 1;
            }

            if (selfTestPng != null)
                return RunSelfTest(selfTestPng, legacyDllPath);

            if (capturePresetsDir != null)
                return RunCapturePresets(capturePresetsDir);

            if (captureUiDir != null)
                return RunCaptureUi(captureUiDir);

            bool createdNew;
            using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew && !windowed)
                {
                    if (!minimized)
                    {
                        try
                        {
                            using (EventWaitHandle ev = EventWaitHandle.OpenExisting(WakeupEventName))
                            {
                                ev.Set();
                            }
                        }
                        catch
                        {
                        }
                    }
                    return 0;
                }

                EventWaitHandle wakeupEvent = null;
                if (!windowed)
                {
                    try { wakeupEvent = new EventWaitHandle(false, EventResetMode.AutoReset, WakeupEventName); }
                    catch { wakeupEvent = null; }
                }

                try
                {
                    AppSettings settings = AppSettings.Load();
                    bool openSettings = !windowed && !minimized && !settings.StartMinimized;

                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    using (WallpaperAppContext ctx = new WallpaperAppContext(legacyDllPath, settings, windowed, openSettings, wakeupEvent))
                    {
                        Application.Run(ctx);
                    }
                }
                finally
                {
                    if (wakeupEvent != null) wakeupEvent.Dispose();
                }
            }
            return 0;
        }

        private static bool CreateTestDib(int w, int h, out IntPtr memDc, out IntPtr hbmp, out IntPtr oldBmp, out IntPtr bits)
        {
            memDc = Native.CreateCompatibleDC(IntPtr.Zero);
            hbmp = IntPtr.Zero;
            oldBmp = IntPtr.Zero;
            bits = IntPtr.Zero;
            if (memDc == IntPtr.Zero) return false;

            Native.BITMAPINFOHEADER bmi = new Native.BITMAPINFOHEADER();
            bmi.biSize = (uint)Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
            bmi.biWidth = w;
            bmi.biHeight = -h;
            bmi.biPlanes = 1;
            bmi.biBitCount = 32;
            bmi.biCompression = 0;
            hbmp = Native.CreateDIBSection(memDc, ref bmi, 0, out bits, IntPtr.Zero, 0);
            if (hbmp == IntPtr.Zero || bits == IntPtr.Zero)
            {
                if (hbmp != IntPtr.Zero) Native.DeleteObject(hbmp);
                Native.DeleteDC(memDc);
                memDc = IntPtr.Zero;
                hbmp = IntPtr.Zero;
                bits = IntPtr.Zero;
                return false;
            }
            oldBmp = Native.SelectObject(memDc, hbmp);
            return true;
        }

        private static void FreeTestDib(ref IntPtr memDc, ref IntPtr hbmp, ref IntPtr oldBmp)
        {
            if (memDc != IntPtr.Zero)
            {
                if (oldBmp != IntPtr.Zero) Native.SelectObject(memDc, oldBmp);
                if (hbmp != IntPtr.Zero) Native.DeleteObject(hbmp);
                Native.DeleteDC(memDc);
            }
            oldBmp = IntPtr.Zero;
            hbmp = IntPtr.Zero;
            memDc = IntPtr.Zero;
        }

        private static int SaveBgraBufferToPng(IntPtr bits, int w, int h, string outPng, out int badAlpha)
        {
            byte[] raw = new byte[w * h * 4];
            Marshal.Copy(bits, raw, 0, raw.Length);
            int nonBlack = 0;
            badAlpha = 0;
            for (int i = 0; i < raw.Length; i += 4)
            {
                if (raw[i] != 0 || raw[i + 1] != 0 || raw[i + 2] != 0) nonBlack++;
                if (raw[i + 3] != 255) badAlpha++;
                raw[i + 3] = 255;
            }

            string dir = Path.GetDirectoryName(outPng);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                Marshal.Copy(raw, 0, bd.Scan0, raw.Length);
                bmp.UnlockBits(bd);
                bmp.Save(outPng, ImageFormat.Png);
            }
            return nonBlack;
        }

        private static int RunCapturePresets(string outDir)
        {
            const int W = 960, H = 540;
            IntPtr memDc = IntPtr.Zero, hbmp = IntPtr.Zero, old = IntPtr.Zero, bits = IntPtr.Zero;
            if (!CreateTestDib(W, H, out memDc, out hbmp, out old, out bits))
            {
                Console.WriteLine("CAPTURE_PRESETS_FAIL create_dib");
                return 1;
            }

            string[] slugs = new string[]
            {
                "preset_0_atom_balls.png",
                "preset_1_super_star.png",
                "preset_2_wonder_wave.png",
                "preset_3_bass_bounce.png",
                "preset_4_shift_o_scope.png",
                "preset_5_kaleido_hex.png",
                "preset_6_spiral_tunnel.png",
                "preset_7_liquid_oil.png"
            };
            OscillationMode[] oscForPreset = new OscillationMode[]
            {
                OscillationMode.SynthPulse,
                OscillationMode.ElectricStorm,
                OscillationMode.AmbientChill,
                OscillationMode.SynthPulse,
                OscillationMode.HarmonicLissajous,
                OscillationMode.HarmonicLissajous,
                OscillationMode.SynthPulse,
                OscillationMode.ElectricStorm
            };

            try
            {
                Directory.CreateDirectory(outDir);
                int count = ManagedAlchemyBackend.PresetCount;
                using (ManagedAlchemyBackend backend = new ManagedAlchemyBackend(W, H, 0))
                using (AudioEngine audio = new AudioEngine(false))
                {
                    backend.AutoCycleEnabled = false;
                    backend.DeterministicStepMode = true;
                    AimpVisualData vd = AimpVisualData.Create();
                    AppSettings cfg = new AppSettings();
                    cfg.OscEnergy = 1.15f;
                    cfg.OscSpeed = 1.25f;

                    for (int p = 0; p < count; p++)
                    {
                        backend.SelectPreset(p, true);
                        cfg.OscillationMode = oscForPreset[p % oscForPreset.Length];
                        for (int f = 0; f < 65; f++)
                        {
                            audio.StepDeterministic(ref vd, cfg, 1.0 / 32.0);
                            backend.DrawToBgra(bits, W, H, ref vd);
                        }

                        string file = p < slugs.Length ? slugs[p] : ("preset_" + p + ".png");
                        string path = Path.Combine(outDir, file);
                        int badAlpha;
                        int nonBlack = SaveBgraBufferToPng(bits, W, H, path, out badAlpha);
                        double pct = (100.0 * nonBlack) / (W * H);
                        Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                            "PRESET[{0}] name=\"{1}\" file={2} nonBlack={3}/{4} ({5:0.0}%) badAlpha={6}",
                            p, backend.CurrentPresetName, file, nonBlack, W * H, pct, badAlpha));
                        if (nonBlack < (W * H) / 25 || badAlpha > 0)
                        {
                            Console.WriteLine("CAPTURE_PRESETS_FAIL preset=" + p);
                            return 2;
                        }
                    }
                }

                string msg = string.Format("CAPTURE_PRESETS_OK dir={0} count={1}", outDir, ManagedAlchemyBackend.PresetCount);
                Native.LogDebug(msg);
                Console.WriteLine(msg);
                return 0;
            }
            catch (Exception ex)
            {
                string err = "CAPTURE_PRESETS_FAIL " + ex.GetType().Name + ": " + ex.Message;
                Native.LogDebug(err);
                Console.WriteLine(err);
                return 1;
            }
            finally
            {
                FreeTestDib(ref memDc, ref hbmp, ref old);
            }
        }

        private static int RunCaptureUi(string outDir)
        {
            int hz = Native.GetMonitorRefreshHz();
            const int W = 960, H = 540;
            IntPtr memDc = IntPtr.Zero, hbmp = IntPtr.Zero, old = IntPtr.Zero, bits = IntPtr.Zero;
            if (!CreateTestDib(W, H, out memDc, out hbmp, out old, out bits))
            {
                Console.WriteLine("CAPTURE_UI_FAIL create_dib");
                return 1;
            }

            Icon sharedIcon = null;
            try
            {
                Directory.CreateDirectory(outDir);
                AppSettings cfg = new AppSettings();
                cfg.OscillationMode = OscillationMode.SynthPulse;
                cfg.OscEnergy = 1.15f;

                float peakL = 0.72f;
                float peakR = 0.66f;
                string effectName;

                using (ManagedAlchemyBackend backend = new ManagedAlchemyBackend(W, H, 0))
                using (AudioEngine audio = new AudioEngine(false))
                {
                    backend.AutoCycleEnabled = false;
                    backend.DeterministicStepMode = true;
                    AimpVisualData vd = AimpVisualData.Create();
                    for (int f = 0; f < 65; f++)
                    {
                        audio.StepDeterministic(ref vd, cfg, 1.0 / 32.0);
                        backend.DrawToBgra(bits, W, H, ref vd);
                    }
                    if (audio.PeakL > 0.15f) peakL = audio.PeakL;
                    if (audio.PeakR > 0.15f) peakR = audio.PeakR;
                    effectName = backend.CurrentPresetName;
                }

                AppSettings uiSettings = new AppSettings();
                uiSettings.Language = "ru";

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                sharedIcon = Native.TryExtractExeIcon();
                CaptureUiController ctrl = new CaptureUiController(uiSettings, memDc, W, H, hz, peakL, peakR, effectName);
                using (ControlPanelForm form = new ControlPanelForm(ctrl, sharedIcon))
                {
                    form.CapturePreviewScreenshots(outDir);
                }

                string[] expected = new string[]
                {
                    "ui_ru_visuals.png",
                    "ui_ru_audio.png",
                    "ui_ru_system.png",
                    "ui_en_visuals.png"
                };
                for (int i = 0; i < expected.Length; i++)
                {
                    string path = Path.Combine(outDir, expected[i]);
                    if (!File.Exists(path) || new FileInfo(path).Length < 2048)
                    {
                        Console.WriteLine("CAPTURE_UI_FAIL missing_or_empty=" + path);
                        return 2;
                    }
                }

                string msg = string.Format(CultureInfo.InvariantCulture,
                    "CAPTURE_UI_OK dir={0} files=4 hz={1} preset=\"{2}\" peakL={3:0.00} peakR={4:0.00}",
                    outDir, hz, effectName, peakL, peakR);
                Native.LogDebug(msg);
                Console.WriteLine(msg);
                return 0;
            }
            catch (Exception ex)
            {
                string err = "CAPTURE_UI_FAIL " + ex.GetType().Name + ": " + ex.Message;
                Native.LogDebug(err);
                Console.WriteLine(err);
                return 1;
            }
            finally
            {
                if (sharedIcon != null) sharedIcon.Dispose();
                FreeTestDib(ref memDc, ref hbmp, ref old);
            }
        }

        private static int RunSelfTest(string outPng, string legacyDllPath)
        {
            int hz = Native.GetMonitorRefreshHz();
            const int W = 960, H = 540;
            IntPtr memDc = IntPtr.Zero, hbmp = IntPtr.Zero, old = IntPtr.Zero, bits = IntPtr.Zero;
            if (!CreateTestDib(W, H, out memDc, out hbmp, out old, out bits))
            {
                Console.WriteLine("SELF_TEST_FAIL create_dib");
                return 1;
            }

            NativeWindow testWin = new NativeWindow();
            DCompPresenter dcomp = null;
            DCompPresenter dcompFallback = null;
            try
            {
                CreateParams cp = new CreateParams();
                cp.Caption = "AlchemySelfTestV3";
                cp.X = -32000;
                cp.Y = -32000;
                cp.Width = W;
                cp.Height = H;
                cp.Style = unchecked((int)Native.WS_POPUP);
                cp.ExStyle = unchecked((int)(Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_NOREDIRECTIONBITMAP));
                testWin.CreateHandle(cp);

                string initInfo;
                if (!DCompPresenter.TryCreate(out dcomp, out initInfo))
                {
                    Native.LogDebug("SelfTest DComp TryCreate failed: " + initInfo);
                    Console.WriteLine("SELF_TEST_FAIL dcomp_init=" + initInfo);
                    return 3;
                }
                if (!dcomp.ShaderActive)
                {
                    Native.LogDebug("SelfTest HLSL shader failed: " + dcomp.ShaderStatus);
                    Console.WriteLine("SELF_TEST_FAIL hlsl=" + dcomp.ShaderStatus);
                    return 11;
                }

                string err;
                if (!dcomp.AttachTarget(testWin.Handle, out err))
                {
                    Native.LogDebug("SelfTest DComp AttachTarget failed: " + err);
                    Console.WriteLine("SELF_TEST_FAIL dcomp_attach=" + err);
                    return 4;
                }
                if (!dcomp.Resize(W, H, W, H, out err))
                {
                    Native.LogDebug("SelfTest DComp Resize(init) failed: " + err);
                    Console.WriteLine("SELF_TEST_FAIL dcomp_resize_init=" + err);
                    return 5;
                }

                if (!string.IsNullOrEmpty(legacyDllPath))
                {
                    using (AlchemyPluginHost legacy = new AlchemyPluginHost(legacyDllPath, W, H))
                    using (AudioEngine audio = new AudioEngine(false))
                    {
                        AimpVisualData vd = AimpVisualData.Create();
                        AppSettings cfg = new AppSettings();
                        cfg.OscillationMode = OscillationMode.SynthPulse;
                        cfg.OscEnergy = 1.1f;
                        int presented = 0;
                        int lastHr = 0;
                        for (int f = 0; f < 65; f++)
                        {
                            audio.StepDeterministic(ref vd, cfg, 1.0 / 32.0);
                            legacy.Draw(memDc, ref vd);
                            Native.GdiFlush();
                            lastHr = dcomp.Present(bits, W, H, cfg);
                            if (lastHr < 0)
                            {
                                Console.WriteLine(string.Format("SELF_TEST_FAIL legacy_present frame={0} hr=0x{1:X8}", f, lastHr));
                                return 6;
                            }
                            presented++;
                            Thread.Sleep(10);
                        }
                        int dummyBadAlpha;
                        int nonBlack = SaveBgraBufferToPng(bits, W, H, outPng, out dummyBadAlpha);
                        string msg = string.Format(CultureInfo.InvariantCulture,
                            "SELF_TEST_OK engine=LegacyDLL dcomp={0} hz={1} frames={2} lastHr=0x{3:X8} nonBlack={4}/{5} dll={6}",
                            initInfo, hz, presented, lastHr, nonBlack, W * H, legacyDllPath);
                        Native.LogDebug(msg);
                        Console.WriteLine(msg);
                        return nonBlack > 1000 ? 0 : 2;
                    }
                }

                using (ManagedAlchemyBackend backend = new ManagedAlchemyBackend(W, H, 0))
                using (AudioEngine audio = new AudioEngine(true))
                {
                    backend.AutoCycleEnabled = false;
                    backend.DeterministicStepMode = true;
                    AimpVisualData vd = AimpVisualData.Create();
                    AppSettings cfg = new AppSettings();
                    int presented = 0;
                    int lastHr = 0;
                    int presetCount = ManagedAlchemyBackend.PresetCount;

                    Stopwatch sw = Stopwatch.StartNew();
                    // Exercise ALL built-in Alchemy presets (classic + psychedelic), ALL 6 oscillation modes, and ALL 4 GPU upscale modes
                    for (int p = 0; p < presetCount; p++)
                    {
                        backend.SelectPreset(p, p == 0);
                        int framesForPreset = (p < 5) ? 12 : 14;
                        for (int f = 0; f < framesForPreset; f++)
                        {
                            int idx = presented;
                            cfg.OscillationMode = (OscillationMode)(idx % 6);
                            cfg.UpscaleMode = (UpscaleMode)(idx % 4);
                            cfg.SharpenStrength = 0.60f;
                            cfg.GlowStrength = 0.30f;
                            cfg.Brightness = 1.05f;
                            cfg.Contrast = 1.08f;
                            cfg.Saturation = 1.15f;

                            audio.StepDeterministic(ref vd, cfg, 1.0 / 32.0);
                            backend.DrawToBgra(bits, W, H, ref vd);
                            if (p < 5 && backend.ChromaticPulse != 0f)
                            {
                                Console.WriteLine("SELF_TEST_FAIL classic_chromatic_nonzero=" + backend.ChromaticPulse);
                                return 15;
                            }
                            dcomp.ChromaticShift = (p >= 5) ? Math.Max(backend.ChromaticPulse, 0.65f) : 0f;
                            lastHr = dcomp.Present(bits, W, H, cfg);
                            if (lastHr < 0)
                            {
                                Native.LogDebug(string.Format("SelfTest Present failed frame={0} preset={1} hr=0x{2:X8}", idx, p, lastHr));
                                Console.WriteLine(string.Format("SELF_TEST_FAIL dcomp_present frame={0} hr=0x{1:X8}", idx, lastHr));
                                return 6;
                            }
                            presented++;
                        }
                    }

                    // Explicitly test live PsychedelicFlow style switching + HLSL Chromatic Breath
                    backend.Style = AlchemyStyle.PsychedelicFlow;
                    cfg.OscillationMode = OscillationMode.SynthPulse;
                    cfg.UpscaleMode = UpscaleMode.BicubicSharpen;
                    for (int f = 0; f < 10; f++)
                    {
                        audio.StepDeterministic(ref vd, cfg, 1.0 / 32.0);
                        backend.DrawToBgra(bits, W, H, ref vd);
                        dcomp.ChromaticShift = Math.Max(backend.ChromaticPulse, 0.75f);
                        lastHr = dcomp.Present(bits, W, H, cfg);
                        if (lastHr < 0)
                        {
                            Console.WriteLine(string.Format("SELF_TEST_FAIL psychedelic_present hr=0x{0:X8}", lastHr));
                            return 16;
                        }
                        presented++;
                    }
                    backend.Style = AlchemyStyle.ClassicWmp;
                    dcomp.ChromaticShift = 0f;
                    sw.Stop();
                    double fps = presented / Math.Max(0.001, sw.Elapsed.TotalSeconds);

                    int badAlpha;
                    int nonBlack = SaveBgraBufferToPng(bits, W, H, outPng, out badAlpha);

                    // Dynamic resize up (src 1280x720 -> swapchain 1920x1080)
                    const int RW = 1280, RH = 720;
                    cfg.UpscaleMode = UpscaleMode.BicubicSharpen;
                    cfg.OscillationMode = OscillationMode.SynthPulse;
                    backend.Resize(RW, RH);
                    FreeTestDib(ref memDc, ref hbmp, ref old);
                    if (!CreateTestDib(RW, RH, out memDc, out hbmp, out old, out bits))
                        return 7;
                    if (!dcomp.Resize(RW, RH, 1920, 1080, out err))
                    {
                        Native.LogDebug("SelfTest Resize(1280x720->1920x1080) failed: " + err);
                        Console.WriteLine("SELF_TEST_FAIL dcomp_resize_up=" + err);
                        return 7;
                    }
                    audio.StepDeterministic(ref vd, cfg, 1.0 / 32.0);
                    backend.DrawToBgra(bits, RW, RH, ref vd);
                    lastHr = dcomp.Present(bits, RW, RH, cfg);
                    if (lastHr < 0)
                    {
                        Native.LogDebug(string.Format("SelfTest Present(resized) failed hr=0x{0:X8}", lastHr));
                        Console.WriteLine(string.Format("SELF_TEST_FAIL dcomp_present_resized hr=0x{0:X8}", lastHr));
                        return 8;
                    }
                    presented++;

                    // Dynamic resize back to 960x540 -> 960x540
                    backend.Resize(W, H);
                    FreeTestDib(ref memDc, ref hbmp, ref old);
                    if (!CreateTestDib(W, H, out memDc, out hbmp, out old, out bits))
                        return 9;
                    if (!dcomp.Resize(W, H, W, H, out err))
                    {
                        Native.LogDebug("SelfTest Resize(restore) failed: " + err);
                        Console.WriteLine("SELF_TEST_FAIL dcomp_resize_down=" + err);
                        return 9;
                    }
                    audio.StepDeterministic(ref vd, cfg, 1.0 / 32.0);
                    backend.DrawToBgra(bits, W, H, ref vd);
                    lastHr = dcomp.Present(bits, W, H, cfg);
                    if (lastHr < 0)
                    {
                        Native.LogDebug(string.Format("SelfTest Present(restored) failed hr=0x{0:X8}", lastHr));
                        Console.WriteLine(string.Format("SELF_TEST_FAIL dcomp_present_restored hr=0x{0:X8}", lastHr));
                        return 10;
                    }
                    presented++;

                    // Release HLSL DComp presenter cleanly, then verify non-HLSL fallback path (direct swapchain blit + Visual.SetTransform)
                    dcomp.Dispose();
                    dcomp = null;

                    string fbInfo;
                    if (!DCompPresenter.TryCreate(out dcompFallback, out fbInfo, true) || dcompFallback.ShaderActive)
                    {
                        Console.WriteLine("SELF_TEST_FAIL dcomp_fallback_init=" + fbInfo);
                        return 12;
                    }
                    if (!dcompFallback.AttachTarget(testWin.Handle, out err) ||
                        !dcompFallback.Resize(W, H, 1920, 1080, out err))
                    {
                        Console.WriteLine("SELF_TEST_FAIL dcomp_fallback_resize=" + err);
                        return 13;
                    }
                    int fbHr = dcompFallback.Present(bits, W, H, cfg);
                    if (fbHr < 0)
                    {
                        Console.WriteLine(string.Format("SELF_TEST_FAIL dcomp_fallback_present hr=0x{0:X8}", fbHr));
                        return 14;
                    }
                    presented++;

                    string summary = string.Format(CultureInfo.InvariantCulture,
                        "SELF_TEST_OK engine=PureCSharp presets={0} dcomp={1} fallback=OK hz={2} fps={3:0.0} upscaleModes=4 oscModes=6 frames={4} lastHr=0x{5:X8} resize=OK nonBlack={6}/{7} badAlpha={8}",
                        presetCount, initInfo, hz, fps, presented, lastHr, nonBlack, W * H, badAlpha);
                    Native.LogDebug(summary);
                    Console.WriteLine(summary);
                    return (nonBlack > 1000 && badAlpha == 0) ? 0 : 2;
                }
            }
            finally
            {
                if (dcompFallback != null) dcompFallback.Dispose();
                if (dcomp != null) dcomp.Dispose();
                if (testWin.Handle != IntPtr.Zero) testWin.DestroyHandle();
                FreeTestDib(ref memDc, ref hbmp, ref old);
            }
        }
    }
}
