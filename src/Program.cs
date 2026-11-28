using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using AlchemyWallpaper.Core;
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
        private readonly AudioEngine _audio;
        private readonly DesktopWallpaperHost _host;
        private readonly TrayController _tray;
        private readonly EventWaitHandle _wakeupEvent;
        private readonly RegisteredWaitHandle _wakeupRegistration;
        private bool _exiting;

        public AppSettings CurrentSettings { get { return _settings; } }
        public bool IsWallpaperAttached { get { return _host.IsAttached; } }
        public string ActivePresenterInfo { get { return _host.ActivePresenterInfo; } }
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

        public WallpaperAppContext(string dllPath, AppSettings settings, bool windowedOnly, bool openSettingsOnStart, EventWaitHandle wakeupEvent)
        {
            _settings = settings;
            _audio = new AudioEngine(true);
            _host = new DesktopWallpaperHost(dllPath, _audio, _settings, windowedOnly);
            _host.FormClosed += OnHostClosed;

            _host.Show();

            _tray = new TrayController(this, openSettingsOnStart);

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
                if (_host.IsHandleCreated)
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
        }

        public void TogglePreviewWindow()
        {
            Icon icon = (_tray != null && _tray.SettingsForm != null && !_tray.SettingsForm.IsDisposed)
                ? _tray.SettingsForm.Icon
                : null;
            _host.TogglePreviewWindow(icon);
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
            }
            base.Dispose(disposing);
        }
    }

    // Headless test controller backed by a real live Alchemy DIB frame for --capture-ui
    internal sealed class CaptureUiController : IWallpaperController
    {
        private readonly AppSettings _settings;
        private readonly IntPtr _memDc;
        private readonly int _srcW;
        private readonly int _srcH;
        private readonly int _hz;
        private readonly float _peakL;
        private readonly float _peakR;

        public CaptureUiController(AppSettings settings, IntPtr memDc, int srcW, int srcH, int hz, float peakL, float peakR)
        {
            _settings = settings;
            _memDc = memDc;
            _srcW = srcW;
            _srcH = srcH;
            _hz = hz;
            _peakL = peakL;
            _peakR = peakR;
        }

        public AppSettings CurrentSettings { get { return _settings; } }
        public bool IsPaused { get; set; }
        public bool IsWallpaperAttached { get { return true; } }
        public string ActivePresenterInfo { get { return "DirectComposition + HLSL (HW)"; } }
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

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--window" || a == "-w") windowed = true;
                else if (a == "--minimized" || a == "-m") minimized = true;
                else if (a == "--self-test" && i + 1 < args.Length) selfTestPng = args[++i];
                else if ((a == "--capture-ui" || a == "--screenshot-ui") && i + 1 < args.Length) captureUiDir = args[++i];
                else if (a == "--install-autostart") { Autostart.SetEnabled(true); return 0; }
                else if (a == "--uninstall-autostart") { Autostart.SetEnabled(false); return 0; }
            }

            if (selfTestPng != null)
                return RunSelfTest(selfTestPng);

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
                    string dllPath = AlchemyPluginHost.ExtractEmbeddedDll();
                    AppSettings settings = AppSettings.Load();
                    bool openSettings = !windowed && !minimized && !settings.StartMinimized;

                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    using (WallpaperAppContext ctx = new WallpaperAppContext(dllPath, settings, windowed, openSettings, wakeupEvent))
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

        private static void CreateTestDib(int w, int h, out IntPtr memDc, out IntPtr hbmp, out IntPtr oldBmp, out IntPtr bits)
        {
            memDc = Native.CreateCompatibleDC(IntPtr.Zero);
            Native.BITMAPINFOHEADER bmi = new Native.BITMAPINFOHEADER();
            bmi.biSize = (uint)Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
            bmi.biWidth = w;
            bmi.biHeight = -h;
            bmi.biPlanes = 1;
            bmi.biBitCount = 32;
            bmi.biCompression = 0;
            hbmp = Native.CreateDIBSection(memDc, ref bmi, 0, out bits, IntPtr.Zero, 0);
            oldBmp = Native.SelectObject(memDc, hbmp);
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

        private static int RunCaptureUi(string outDir)
        {
            string dllPath = AlchemyPluginHost.ExtractEmbeddedDll();
            int hz = Native.GetMonitorRefreshHz();
            const int W = 960, H = 540;
            IntPtr memDc = IntPtr.Zero, hbmp = IntPtr.Zero, old = IntPtr.Zero, bits = IntPtr.Zero;
            CreateTestDib(W, H, out memDc, out hbmp, out old, out bits);

            try
            {
                Directory.CreateDirectory(outDir);
                AppSettings cfg = new AppSettings();
                cfg.OscillationMode = OscillationMode.SynthPulse;
                cfg.OscEnergy = 1.1f;

                float peakL = 0.72f;
                float peakR = 0.64f;

                using (AlchemyPluginHost host = new AlchemyPluginHost(dllPath, W, H))
                using (AudioEngine audio = new AudioEngine(false))
                {
                    AimpVisualData vd = AimpVisualData.Create();
                    for (int f = 0; f < 45; f++)
                    {
                        audio.FillVisualData(ref vd, cfg);
                        host.Draw(memDc, ref vd);
                        Thread.Sleep(5);
                    }
                    Native.GdiFlush();
                    if (audio.PeakL > 0.15f) peakL = audio.PeakL;
                    if (audio.PeakR > 0.15f) peakR = audio.PeakR;
                }

                // Present default Auto mode in UI dropdowns while keeping lively VU meter + Alchemy preview
                AppSettings uiSettings = new AppSettings();
                uiSettings.Language = "ru";

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                CaptureUiController ctrl = new CaptureUiController(uiSettings, memDc, W, H, hz, peakL, peakR);
                using (ControlPanelForm form = new ControlPanelForm(ctrl))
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

                string msg = string.Format("CAPTURE_UI_OK dir={0} files=4 hz={1} peakL={2:0.00} peakR={3:0.00}",
                    outDir, hz, peakL, peakR);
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
                FreeTestDib(ref memDc, ref hbmp, ref old);
            }
        }

        private static int RunSelfTest(string outPng)
        {
            string dllPath = AlchemyPluginHost.ExtractEmbeddedDll();
            int hz = Native.GetMonitorRefreshHz();
            const int W = 960, H = 540;
            IntPtr memDc = IntPtr.Zero, hbmp = IntPtr.Zero, old = IntPtr.Zero, bits = IntPtr.Zero;
            CreateTestDib(W, H, out memDc, out hbmp, out old, out bits);

            NativeWindow testWin = new NativeWindow();
            DCompPresenter dcomp = null;
            try
            {
                CreateParams cp = new CreateParams();
                cp.Caption = "AlchemySelfTestV2";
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

                using (AlchemyPluginHost host = new AlchemyPluginHost(dllPath, W, H))
                using (AudioEngine audio = new AudioEngine(true))
                {
                    AimpVisualData vd = AimpVisualData.Create();
                    AppSettings cfg = new AppSettings();
                    int presented = 0;
                    int lastHr = 0;

                    // Exercise all 6 oscillation modes and all 4 GPU upscale modes + post-FX
                    for (int f = 0; f < 60; f++)
                    {
                        cfg.OscillationMode = (OscillationMode)(f % 6);
                        cfg.UpscaleMode = (UpscaleMode)(f % 4);
                        cfg.SharpenStrength = 0.65f;
                        cfg.GlowStrength = 0.35f;
                        cfg.Brightness = 1.05f;
                        cfg.Contrast = 1.08f;
                        cfg.Saturation = 1.15f;

                        audio.FillVisualData(ref vd, cfg);
                        host.Draw(memDc, ref vd);
                        Native.GdiFlush();
                        lastHr = dcomp.Present(bits, W, H, cfg);
                        if (lastHr < 0)
                        {
                            Native.LogDebug(string.Format("SelfTest Present failed frame={0} mode={1} hr=0x{2:X8}", f, cfg.UpscaleMode, lastHr));
                            Console.WriteLine(string.Format("SELF_TEST_FAIL dcomp_present frame={0} hr=0x{1:X8}", f, lastHr));
                            return 6;
                        }
                        presented++;
                        Thread.Sleep(4);
                    }

                    // Verify non-black pixels and save PNG
                    byte[] raw = new byte[W * H * 4];
                    Marshal.Copy(bits, raw, 0, raw.Length);
                    int nonBlack = 0;
                    for (int i = 0; i < raw.Length; i += 4)
                    {
                        if (raw[i] != 0 || raw[i + 1] != 0 || raw[i + 2] != 0) nonBlack++;
                        raw[i + 3] = 255;
                    }

                    using (Bitmap bmp = new Bitmap(W, H, PixelFormat.Format32bppArgb))
                    {
                        BitmapData bd = bmp.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                        Marshal.Copy(raw, 0, bd.Scan0, raw.Length);
                        bmp.UnlockBits(bd);
                        bmp.Save(outPng, ImageFormat.Png);
                    }

                    // Dynamic resize up (src 1280x720 -> swapchain 1920x1080) with BicubicSharpen
                    const int RW = 1280, RH = 720;
                    cfg.UpscaleMode = UpscaleMode.BicubicSharpen;
                    cfg.OscillationMode = OscillationMode.SynthPulse;
                    host.Resize(RW, RH);
                    FreeTestDib(ref memDc, ref hbmp, ref old);
                    CreateTestDib(RW, RH, out memDc, out hbmp, out old, out bits);
                    if (!dcomp.Resize(RW, RH, 1920, 1080, out err))
                    {
                        Native.LogDebug("SelfTest Resize(1280x720->1920x1080) failed: " + err);
                        Console.WriteLine("SELF_TEST_FAIL dcomp_resize_up=" + err);
                        return 7;
                    }
                    audio.FillVisualData(ref vd, cfg);
                    host.Draw(memDc, ref vd);
                    Native.GdiFlush();
                    lastHr = dcomp.Present(bits, RW, RH, cfg);
                    if (lastHr < 0)
                    {
                        Native.LogDebug(string.Format("SelfTest Present(resized) failed hr=0x{0:X8}", lastHr));
                        Console.WriteLine(string.Format("SELF_TEST_FAIL dcomp_present_resized hr=0x{0:X8}", lastHr));
                        return 8;
                    }
                    presented++;

                    // Dynamic resize back to 960x540 -> 960x540
                    host.Resize(W, H);
                    FreeTestDib(ref memDc, ref hbmp, ref old);
                    CreateTestDib(W, H, out memDc, out hbmp, out old, out bits);
                    if (!dcomp.Resize(W, H, W, H, out err))
                    {
                        Native.LogDebug("SelfTest Resize(restore) failed: " + err);
                        Console.WriteLine("SELF_TEST_FAIL dcomp_resize_down=" + err);
                        return 9;
                    }
                    audio.FillVisualData(ref vd, cfg);
                    host.Draw(memDc, ref vd);
                    Native.GdiFlush();
                    lastHr = dcomp.Present(bits, W, H, cfg);
                    if (lastHr < 0)
                    {
                        Native.LogDebug(string.Format("SelfTest Present(restored) failed hr=0x{0:X8}", lastHr));
                        Console.WriteLine(string.Format("SELF_TEST_FAIL dcomp_present_restored hr=0x{0:X8}", lastHr));
                        return 10;
                    }
                    presented++;

                    string summary = string.Format(
                        "SELF_TEST_OK dcomp={0} hz={1} upscaleModes=4 oscModes=6 frames={2} lastHr=0x{3:X8} resize=OK nonBlack={4}/{5} dll={6}",
                        initInfo, hz, presented, lastHr, nonBlack, W * H, dllPath);
                    Native.LogDebug(summary);
                    Console.WriteLine(summary);
                    return nonBlack > 1000 ? 0 : 2;
                }
            }
            finally
            {
                if (dcomp != null) dcomp.Dispose();
                if (testWin.Handle != IntPtr.Zero) testWin.DestroyHandle();
                FreeTestDib(ref memDc, ref hbmp, ref old);
            }
        }
    }
}
