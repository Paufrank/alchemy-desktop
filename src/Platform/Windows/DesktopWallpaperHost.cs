using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using AlchemyWallpaper.Core;
using AlchemyWallpaper.Core.Alchemy;

namespace AlchemyWallpaper.Platform.Windows
{
    // Hosts the desktop wallpaper surface (Win11 24H2/25H2 raised Progman + classic Win10 WorkerW)
    // or standalone preview window, driving the built-in pure-C# Alchemy engine + GPU upscaler
    // on a dedicated VSync render thread.
    internal sealed class DesktopWallpaperHost : Form, IDesktopSurfaceHost
    {
        private const int DXGI_ERROR_DEVICE_REMOVED = unchecked((int)0x887A0005);
        private const int DXGI_ERROR_DEVICE_RESET = unchecked((int)0x887A0007);
        private const int MaxDeviceLostRetries = 5;

        private readonly bool _windowedPreview;
        private readonly string _legacyDllPath;
        private readonly IAudioSignalSource _audio;
        private readonly Icon _sharedIcon;
        private readonly uint _wmTaskbarCreated;
        private readonly object _renderLock = new object();
        private readonly StringBuilder _fgClassBuf = new StringBuilder(64);

        private AppSettings _settings;
        private ManagedAlchemyBackend _managedBackend;
        private AlchemyPluginHost _legacyPlugin;
        private DCompPresenter _dcomp;
        private string _dcompInitInfo;
        private AimpVisualData _visualData = AimpVisualData.Create();

        private IntPtr _hostHandle;
        private IntPtr _memDc;
        private IntPtr _dibBmp;
        private IntPtr _oldBmp;
        private IntPtr _dibBits;
        private int _bufW;
        private int _bufH;
        private int _winW;
        private int _winH;
        private int _monitorHz;

        private IntPtr _attachedParent;
        private IntPtr _progman;
        private IntPtr _shellDefView;
        private IntPtr _childWorkerW;
        private uint _shellPid;
        private bool _isRaisedDesktop;
        private bool _attachedOnce;

        private volatile bool _running;
        private volatile bool _paused;
        private volatile bool _disposing;
        private Thread _renderThread;
        private bool _firstPresentLogged;
        private int _lastPresentErrHr;
        private int _deviceLostRetries;

        // Optional mirror preview window when running in desktop wallpaper mode
        private PreviewMirrorForm _mirrorPreview;

        public IntPtr SurfaceHandle { get { return _hostHandle; } }
        public int MonitorRefreshHz { get { return _monitorHz; } }
        public bool IsAttached { get { return !_windowedPreview && _attachedParent != IntPtr.Zero; } }

        public bool Paused
        {
            get { return _paused; }
            set { _paused = value; }
        }

        public string CurrentEffectName
        {
            get
            {
                ManagedAlchemyBackend managed = _managedBackend;
                if (managed != null)
                    return managed.CurrentPresetName;
                if (_legacyPlugin != null)
                    return "Legacy AIMP Alchemy";
                return ManagedAlchemyBackend.GetPresetName(0);
            }
        }

        public string ActivePresenterInfo
        {
            get
            {
                if (_windowedPreview)
                    return "Предпросмотр (GDI)";
                DCompPresenter dc = _dcomp;
                if (dc != null)
                {
                    if (dc.ShaderActive)
                        return "DirectComposition + HLSL (" + dc.DriverName + ")";
                    return "DirectComposition (" + dc.DriverName + ")";
                }
                return "GDI Fallback";
            }
        }

        public DesktopWallpaperHost(string legacyDllPath, IAudioSignalSource audio, AppSettings settings, bool windowedPreview, Icon sharedIcon)
        {
            _legacyDllPath = legacyDllPath;
            _audio = audio;
            _sharedIcon = sharedIcon;
            _settings = settings != null ? settings.Clone() : new AppSettings();
            _windowedPreview = windowedPreview;
            _wmTaskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");
            _monitorHz = Native.GetMonitorRefreshHz();

            if (!windowedPreview)
            {
                DCompPresenter.TryCreate(out _dcomp, out _dcompInitInfo);
                Native.LogDebug(string.Format("Presenter init: engine={0} mode={1} hz={2} info={3}",
                    string.IsNullOrEmpty(_legacyDllPath) ? "PureCSharp" : "LegacyDLL",
                    _dcomp != null ? "DComp" : "GDI", _monitorHz, _dcompInitInfo));
            }

            if (windowedPreview)
            {
                Text = "Alchemy Desktop — Предпросмотр";
                if (_sharedIcon != null) Icon = _sharedIcon;
                FormBorderStyle = FormBorderStyle.Sizable;
                ClientSize = new Size(960, 540);
                StartPosition = FormStartPosition.CenterScreen;
            }
            else
            {
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                Bounds = SystemInformation.VirtualScreen;
            }

            BackColor = Color.Black;
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        }

        protected override bool ShowWithoutActivation
        {
            get { return !_windowedPreview; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                if (!_windowedPreview)
                {
                    uint ex = Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
                    ex |= (_dcomp != null) ? Native.WS_EX_NOREDIRECTIONBITMAP : Native.WS_EX_LAYERED;
                    cp.ExStyle |= unchecked((int)ex);
                }
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            _hostHandle = Handle;
            if (_windowedPreview)
            {
                ApplyDarkTitleBar(_hostHandle);
                _winW = Math.Max(64, ClientSize.Width);
                _winH = Math.Max(64, ClientSize.Height);
                InitBackbufferAndAlchemy();
                StartRenderThread();
            }
            else if (_dcomp == null)
            {
                Native.SetLayeredWindowAttributes(_hostHandle, 0, 255, Native.LWA_ALPHA);
            }
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            _hostHandle = IntPtr.Zero;
            base.OnHandleDestroyed(e);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (!_windowedPreview && !_attachedOnce)
            {
                _attachedOnce = true;
                AttachToDesktop();
                InitBackbufferAndAlchemy();
                StartRenderThread();
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_windowedPreview && IsHandleCreated && ClientSize.Width > 32 && ClientSize.Height > 32)
            {
                lock (_renderLock)
                {
                    _winW = ClientSize.Width;
                    _winH = ClientSize.Height;
                    ResizeRenderTargetLocked();
                }
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (!_windowedPreview && !_disposing)
            {
                if (m.Msg == Native.WM_DISPLAYCHANGE || (_wmTaskbarCreated != 0 && (uint)m.Msg == _wmTaskbarCreated))
                {
                    _monitorHz = Native.GetMonitorRefreshHz();
                    AttachToDesktop();
                    lock (_renderLock)
                    {
                        ResizeRenderTargetLocked();
                    }
                }
            }
            base.WndProc(ref m);
        }

        public void ApplySettings(AppSettings updated)
        {
            if (updated == null) return;
            AppSettings snapshot = updated.Clone();
            bool scaleChanged;
            lock (_renderLock)
            {
                scaleChanged = (_settings == null || _settings.RenderScalePercent != snapshot.RenderScalePercent);
                _settings = snapshot;
                if (_managedBackend != null)
                {
                    _managedBackend.Style = snapshot.AlchemyStyle;
                }
                if (scaleChanged && _winW > 0 && _winH > 0)
                {
                    ResizeRenderTargetLocked();
                }
            }
        }

        public void RestartEffect()
        {
            lock (_renderLock)
            {
                if (_disposing) return;
                if (_managedBackend != null)
                {
                    _managedBackend.NextPreset();
                    return;
                }
                if (!string.IsNullOrEmpty(_legacyDllPath) && _bufW >= 64 && _bufH >= 64)
                {
                    if (_legacyPlugin != null)
                    {
                        _legacyPlugin.Dispose();
                        _legacyPlugin = null;
                    }
                    _legacyPlugin = new AlchemyPluginHost(_legacyDllPath, _bufW, _bufH);
                }
            }
        }

        public void TogglePreviewWindow(Icon appIcon)
        {
            if (_windowedPreview || _disposing) return;

            if (_mirrorPreview != null && !_mirrorPreview.IsDisposed)
            {
                _mirrorPreview.Close();
                _mirrorPreview = null;
                return;
            }

            PreviewMirrorForm preview = new PreviewMirrorForm(this, appIcon != null ? appIcon : _sharedIcon);
            preview.FormClosed += delegate { _mirrorPreview = null; };
            _mirrorPreview = preview;
            preview.Show();
        }

        private static void ApplyDarkTitleBar(IntPtr hwnd)
        {
            try
            {
                int useDark = 1;
                if (Native.DwmSetWindowAttribute(hwnd, 20, ref useDark, Marshal.SizeOf(typeof(int))) != 0)
                    Native.DwmSetWindowAttribute(hwnd, 19, ref useDark, Marshal.SizeOf(typeof(int)));
            }
            catch { }
        }

        private static IntPtr GetLastChildWindow(IntPtr parent)
        {
            IntPtr last = IntPtr.Zero;
            Native.EnumChildWindows(parent, delegate(IntPtr h, IntPtr lp)
            {
                last = h;
                return true;
            }, IntPtr.Zero);
            return last;
        }

        private void EnsureRaisedDesktopZOrder()
        {
            if (!_isRaisedDesktop || _progman == IntPtr.Zero || _disposing || _hostHandle == IntPtr.Zero) return;

            IntPtr workerW = Native.FindWindowEx(_progman, IntPtr.Zero, "WorkerW", null);
            if (workerW != IntPtr.Zero) _childWorkerW = workerW;

            if (_shellDefView != IntPtr.Zero)
            {
                Native.SetWindowPos(_hostHandle, _shellDefView, 0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }
            if (_childWorkerW != IntPtr.Zero && GetLastChildWindow(_progman) != _childWorkerW)
            {
                Native.SetWindowPos(_childWorkerW, Native.HWND_BOTTOM, 0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }
        }

        public bool AttachToDesktop()
        {
            if (_windowedPreview || _hostHandle == IntPtr.Zero) return false;

            IntPtr progman = Native.FindWindow("Progman", null);
            _progman = progman;
            if (progman == IntPtr.Zero)
            {
                _attachedParent = IntPtr.Zero;
                Native.LogDebug("AttachToDesktop: Progman not found!");
                return false;
            }

            Native.GetWindowThreadProcessId(progman, out _shellPid);
            long progEx = Native.GetWindowLongPtr(progman, Native.GWL_EXSTYLE).ToInt64();
            bool isRaised = (progEx & Native.WS_EX_NOREDIRECTIONBITMAP) != 0;

            IntPtr existingChildWorker = Native.FindWindowEx(progman, IntPtr.Zero, "WorkerW", null);
            IntPtr result;
            if (!isRaised || existingChildWorker == IntPtr.Zero)
            {
                Native.SendMessageTimeout(progman, 0x052C, new IntPtr(0xD), new IntPtr(0x1), Native.SMTO_NORMAL, 1000, out result);
            }

            IntPtr shellDefView = Native.FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            IntPtr workerW = IntPtr.Zero;

            if (isRaised)
            {
                workerW = Native.FindWindowEx(progman, IntPtr.Zero, "WorkerW", null);
            }
            else
            {
                Native.EnumWindows(delegate(IntPtr topHandle, IntPtr lParam)
                {
                    IntPtr p = Native.FindWindowEx(topHandle, IntPtr.Zero, "SHELLDLL_DefView", null);
                    if (p != IntPtr.Zero)
                    {
                        shellDefView = p;
                        workerW = Native.FindWindowEx(IntPtr.Zero, topHandle, "WorkerW", null);
                        return false;
                    }
                    return true;
                }, IntPtr.Zero);

                if (workerW == IntPtr.Zero)
                {
                    Native.SendMessageTimeout(progman, 0x052C, IntPtr.Zero, IntPtr.Zero, Native.SMTO_NORMAL, 1000, out result);
                    Native.EnumWindows(delegate(IntPtr topHandle, IntPtr lParam)
                    {
                        IntPtr p = Native.FindWindowEx(topHandle, IntPtr.Zero, "SHELLDLL_DefView", null);
                        if (p != IntPtr.Zero)
                        {
                            shellDefView = p;
                            workerW = Native.FindWindowEx(IntPtr.Zero, topHandle, "WorkerW", null);
                            return false;
                        }
                        return true;
                    }, IntPtr.Zero);
                }
            }

            _isRaisedDesktop = isRaised;
            _shellDefView = shellDefView;
            _childWorkerW = workerW;

            lock (_renderLock)
            {
                // Always release existing IDCompositionTarget BEFORE SetParent
                if (_dcomp != null) _dcomp.DetachTarget();

                if (isRaised)
                {
                    long curStyle = Native.GetWindowLongPtr(_hostHandle, Native.GWL_STYLE).ToInt64();
                    long newStyle = (curStyle & ~(long)Native.WS_POPUP) | Native.WS_CHILD | Native.WS_VISIBLE | Native.WS_CLIPSIBLINGS;
                    Native.SetWindowLongPtr(_hostHandle, Native.GWL_STYLE, new IntPtr(newStyle));

                    long curEx = Native.GetWindowLongPtr(_hostHandle, Native.GWL_EXSTYLE).ToInt64();
                    if (_dcomp != null)
                    {
                        long newEx = (curEx & ~(long)Native.WS_EX_LAYERED) | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
                        Native.SetWindowLongPtr(_hostHandle, Native.GWL_EXSTYLE, new IntPtr(newEx));
                    }
                    else
                    {
                        long newEx = curEx | Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
                        Native.SetWindowLongPtr(_hostHandle, Native.GWL_EXSTYLE, new IntPtr(newEx));
                        Native.SetLayeredWindowAttributes(_hostHandle, 0, 255, Native.LWA_ALPHA);
                    }

                    IntPtr prevParent = Native.SetParent(_hostHandle, progman);
                    _attachedParent = progman;

                    Native.RECT pr;
                    Native.GetClientRect(progman, out pr);
                    _winW = pr.Right - pr.Left;
                    _winH = pr.Bottom - pr.Top;
                    if (_winW < 100 || _winH < 100)
                    {
                        _winW = SystemInformation.VirtualScreen.Width;
                        _winH = SystemInformation.VirtualScreen.Height;
                    }

                    // Place strictly below SHELLDLL_DefView and push WorkerW to HWND_BOTTOM
                    Native.SetWindowPos(_hostHandle, shellDefView != IntPtr.Zero ? shellDefView : IntPtr.Zero,
                        0, 0, _winW, _winH,
                        Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW | Native.SWP_FRAMECHANGED);

                    if (workerW != IntPtr.Zero)
                    {
                        Native.SetWindowPos(workerW, Native.HWND_BOTTOM, 0, 0, 0, 0,
                            Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
                    }

                    string targetStatus = "N/A";
                    if (_dcomp != null) _dcomp.AttachTarget(_hostHandle, out targetStatus);

                    long finalStyle = Native.GetWindowLongPtr(_hostHandle, Native.GWL_STYLE).ToInt64();
                    long finalEx = Native.GetWindowLongPtr(_hostHandle, Native.GWL_EXSTYLE).ToInt64();
                    Native.LogDebug(string.Format("Raised attach: mode={0} hwnd=0x{1:X} style=0x{2:X} ex=0x{3:X} progman=0x{4:X} progEx=0x{5:X} defView=0x{6:X} workerW=0x{7:X} prevParent=0x{8:X} size={9}x{10} lastChild=0x{11:X} target={12}",
                        _dcomp != null ? "DComp" : "GDI", _hostHandle.ToInt64(), finalStyle, finalEx,
                        progman.ToInt64(), progEx, shellDefView.ToInt64(), workerW.ToInt64(),
                        prevParent.ToInt64(), _winW, _winH, GetLastChildWindow(progman).ToInt64(), targetStatus));
                    return true;
                }

                IntPtr parent = workerW != IntPtr.Zero ? workerW : progman;
                long st = Native.GetWindowLongPtr(_hostHandle, Native.GWL_STYLE).ToInt64();
                Native.SetWindowLongPtr(_hostHandle, Native.GWL_STYLE, new IntPtr((st & ~(long)Native.WS_POPUP) | Native.WS_CHILD | Native.WS_VISIBLE | Native.WS_CLIPSIBLINGS));
                IntPtr oldP = Native.SetParent(_hostHandle, parent);
                _attachedParent = parent;

                Native.RECT r;
                Native.GetClientRect(parent, out r);
                _winW = r.Right - r.Left;
                _winH = r.Bottom - r.Top;
                if (_winW < 100 || _winH < 100)
                {
                    _winW = SystemInformation.VirtualScreen.Width;
                    _winH = SystemInformation.VirtualScreen.Height;
                }
                Native.SetWindowPos(_hostHandle, IntPtr.Zero, 0, 0, _winW, _winH,
                    Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW | Native.SWP_FRAMECHANGED);

                string classicTargetStatus = "N/A";
                if (_dcomp != null) _dcomp.AttachTarget(_hostHandle, out classicTargetStatus);

                long cStyle = Native.GetWindowLongPtr(_hostHandle, Native.GWL_STYLE).ToInt64();
                long cEx = Native.GetWindowLongPtr(_hostHandle, Native.GWL_EXSTYLE).ToInt64();
                Native.LogDebug(string.Format("Classic attach: mode={0} hwnd=0x{1:X} style=0x{2:X} ex=0x{3:X} progman=0x{4:X} parent=0x{5:X} prevParent=0x{6:X} size={7}x{8} target={9}",
                    _dcomp != null ? "DComp" : "GDI", _hostHandle.ToInt64(), cStyle, cEx,
                    progman.ToInt64(), parent.ToInt64(), oldP.ToInt64(), _winW, _winH, classicTargetStatus));
                return true;
            }
        }

        public void DetachFromDesktop()
        {
            if (_windowedPreview || _hostHandle == IntPtr.Zero) return;
            IntPtr parent = _attachedParent;
            _attachedParent = IntPtr.Zero;
            Native.SetParent(_hostHandle, IntPtr.Zero);
            if (parent != IntPtr.Zero)
            {
                Native.RedrawWindow(parent, IntPtr.Zero, IntPtr.Zero,
                    Native.RDW_INVALIDATE | Native.RDW_ERASE | Native.RDW_ALLCHILDREN | Native.RDW_UPDATENOW);
            }
        }

        private void ComputeRenderSize(out int w, out int h)
        {
            int srcWinW = _winW > 0 ? _winW : SystemInformation.VirtualScreen.Width;
            int srcWinH = _winH > 0 ? _winH : SystemInformation.VirtualScreen.Height;
            double scale = (_settings != null ? _settings.RenderScalePercent : 75) / 100.0;
            w = Math.Max(160, Math.Min(3840, (int)Math.Round(srcWinW * scale)));
            h = Math.Max(120, Math.Min(2160, (int)Math.Round(srcWinH * scale)));
            w &= ~1;
            h &= ~1;
        }

        private void InitBackbufferAndAlchemy()
        {
            lock (_renderLock)
            {
                ComputeRenderSize(out _bufW, out _bufH);
                if (!CreateBackbufferLocked(_bufW, _bufH))
                {
                    Native.LogDebug(string.Format("CreateBackbuffer failed for {0}x{1}", _bufW, _bufH));
                    return;
                }
                if (_dcomp != null && _winW > 0 && _winH > 0)
                {
                    string err;
                    if (!_dcomp.Resize(_bufW, _bufH, _winW, _winH, out err))
                        Native.LogDebug("DComp init resize failed: " + err);
                }

                if (!string.IsNullOrEmpty(_legacyDllPath))
                {
                    _legacyPlugin = new AlchemyPluginHost(_legacyDllPath, _bufW, _bufH);
                }
                else
                {
                    _managedBackend = new ManagedAlchemyBackend(_bufW, _bufH);
                    if (_settings != null)
                        _managedBackend.Style = _settings.AlchemyStyle;
                }
            }
        }

        private void ResizeRenderTargetLocked()
        {
            int newW, newH;
            ComputeRenderSize(out newW, out newH);
            bool bufChanged = (newW != _bufW || newH != _bufH);
            if (bufChanged)
            {
                if (!CreateBackbufferLocked(newW, newH))
                {
                    Native.LogDebug(string.Format("CreateBackbuffer failed on resize to {0}x{1}", newW, newH));
                    return;
                }
                _bufW = newW;
                _bufH = newH;
                if (_managedBackend != null) _managedBackend.Resize(_bufW, _bufH);
                if (_legacyPlugin != null) _legacyPlugin.Resize(_bufW, _bufH);
            }
            if (_dcomp != null && _bufW > 0 && _bufH > 0 && _winW > 0 && _winH > 0)
            {
                string err;
                if (!_dcomp.Resize(_bufW, _bufH, _winW, _winH, out err))
                    Native.LogDebug("DComp resize failed: " + err);
            }
        }

        private bool CreateBackbufferLocked(int w, int h)
        {
            FreeBackbufferLocked();
            IntPtr dc = Native.CreateCompatibleDC(IntPtr.Zero);
            if (dc == IntPtr.Zero) return false;

            Native.BITMAPINFOHEADER bmi = new Native.BITMAPINFOHEADER();
            bmi.biSize = (uint)Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
            bmi.biWidth = w;
            bmi.biHeight = -h;
            bmi.biPlanes = 1;
            bmi.biBitCount = 32;
            bmi.biCompression = 0;

            IntPtr bits;
            IntPtr bmp = Native.CreateDIBSection(dc, ref bmi, 0, out bits, IntPtr.Zero, 0);
            if (bmp == IntPtr.Zero || bits == IntPtr.Zero)
            {
                if (bmp != IntPtr.Zero) Native.DeleteObject(bmp);
                Native.DeleteDC(dc);
                return false;
            }

            _memDc = dc;
            _dibBmp = bmp;
            _dibBits = bits;
            _oldBmp = Native.SelectObject(_memDc, _dibBmp);
            return true;
        }

        private void FreeBackbufferLocked()
        {
            if (_memDc != IntPtr.Zero)
            {
                if (_oldBmp != IntPtr.Zero) Native.SelectObject(_memDc, _oldBmp);
                if (_dibBmp != IntPtr.Zero) Native.DeleteObject(_dibBmp);
                Native.DeleteDC(_memDc);
            }
            _oldBmp = IntPtr.Zero;
            _dibBmp = IntPtr.Zero;
            _dibBits = IntPtr.Zero;
            _memDc = IntPtr.Zero;
        }

        private void StartRenderThread()
        {
            if (_renderThread != null) return;
            _running = true;
            _renderThread = new Thread(RenderLoop);
            _renderThread.IsBackground = true;
            _renderThread.Name = "AlchemyRenderLoop";
            _renderThread.Start();
        }

        private void StopRenderThread()
        {
            _running = false;
            Thread t = _renderThread;
            _renderThread = null;
            if (t != null && t.IsAlive)
            {
                t.Join(1500);
            }
        }

        private bool IsAnotherAppFullscreen(IntPtr myHandle)
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == myHandle || !Native.IsWindowVisible(fg)) return false;

            uint pid;
            Native.GetWindowThreadProcessId(fg, out pid);
            if (_shellPid != 0 && pid == _shellPid) return false;

            _fgClassBuf.Length = 0;
            Native.GetClassName(fg, _fgClassBuf, _fgClassBuf.Capacity);
            string c = _fgClassBuf.ToString();
            if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd")
                return false;

            Native.RECT r;
            if (!Native.GetWindowRect(fg, out r)) return false;

            // Pause only when the fullscreen window actually covers the primary desktop monitor
            // (so a fullscreen app on a secondary display does not freeze the primary wallpaper).
            Rectangle primary = Screen.PrimaryScreen.Bounds;
            return r.Left <= primary.Left && r.Top <= primary.Top &&
                   r.Right >= primary.Right && r.Bottom >= primary.Bottom;
        }

        private void RecoverDeviceLost(int failedHr, IntPtr hostHwnd)
        {
            _deviceLostRetries++;
            Native.LogDebug(string.Format("D3D11/DXGI device lost (hr=0x{0:X8}); recovery attempt {1}/{2}",
                failedHr, _deviceLostRetries, MaxDeviceLostRetries));

            lock (_renderLock)
            {
                if (_dcomp != null)
                {
                    _dcomp.Dispose();
                    _dcomp = null;
                }
            }

            if (_deviceLostRetries > MaxDeviceLostRetries)
            {
                Native.LogDebug("DComp device-lost retry cap reached; falling back to GDI.");
                return;
            }

            Thread.Sleep(500);
            if (!_running || _disposing || hostHwnd == IntPtr.Zero) return;

            DCompPresenter next;
            string info;
            if (!DCompPresenter.TryCreate(out next, out info))
            {
                Native.LogDebug("DComp recovery TryCreate failed: " + info);
                return;
            }

            lock (_renderLock)
            {
                if (_disposing || !_running)
                {
                    next.Dispose();
                    return;
                }

                string err;
                if (!next.AttachTarget(hostHwnd, out err) || !next.Resize(_bufW, _bufH, _winW, _winH, out err))
                {
                    Native.LogDebug("DComp recovery attach/resize failed: " + err);
                    next.Dispose();
                    return;
                }

                _dcomp = next;
                _lastPresentErrHr = 0;
                Native.LogDebug("DComp device-lost recovery succeeded: " + info);
            }
        }

        private void RenderLoop()
        {
            Stopwatch clock = Stopwatch.StartNew();
            double lastFullscreenCheckSec = 0.0;
            double lastZOrderCheckSec = 0.0;
            double lastMirrorPaintSec = 0.0;
            bool fullscreenPaused = false;

            while (_running && !_disposing)
            {
                IntPtr myHandle = _hostHandle;
                if (myHandle == IntPtr.Zero)
                {
                    Thread.Sleep(50);
                    continue;
                }

                if (!_windowedPreview && _attachedParent == IntPtr.Zero)
                {
                    // Explorer/Progman absent or restarting — idle until TaskbarCreated reattaches
                    Thread.Sleep(200);
                    continue;
                }

                double frameStartSec = clock.Elapsed.TotalSeconds;
                AppSettings cfg;
                lock (_renderLock)
                {
                    cfg = _settings;
                }
                if (cfg == null) cfg = new AppSettings();

                if (_paused)
                {
                    Thread.Sleep(40);
                    continue;
                }

                if (!_windowedPreview)
                {
                    if (_isRaisedDesktop && (frameStartSec - lastZOrderCheckSec) >= 2.0)
                    {
                        lastZOrderCheckSec = frameStartSec;
                        try
                        {
                            if (!_disposing && _hostHandle != IntPtr.Zero)
                                BeginInvoke((MethodInvoker)EnsureRaisedDesktopZOrder);
                        }
                        catch { }
                    }

                    if (cfg.AutoPauseFullscreen)
                    {
                        if ((frameStartSec - lastFullscreenCheckSec) >= 0.5)
                        {
                            lastFullscreenCheckSec = frameStartSec;
                            try { fullscreenPaused = IsAnotherAppFullscreen(myHandle); }
                            catch { fullscreenPaused = false; }
                        }
                        if (fullscreenPaused)
                        {
                            Thread.Sleep(60);
                            continue;
                        }
                    }
                    else
                    {
                        fullscreenPaused = false;
                    }
                }

                bool needGdiInvalidate = false;
                int deviceLostHr = 0;
                lock (_renderLock)
                {
                    if (_disposing || (_managedBackend == null && _legacyPlugin == null) || _dibBits == IntPtr.Zero)
                        break;

                    _audio.FillVisualData(ref _visualData, cfg);
                    if (_managedBackend != null)
                    {
                        _managedBackend.DrawToBgra(_dibBits, _bufW, _bufH, ref _visualData);
                    }
                    else if (_legacyPlugin != null && _memDc != IntPtr.Zero)
                    {
                        _legacyPlugin.Draw(_memDc, ref _visualData);
                        Native.GdiFlush();
                    }

                    if (_dcomp != null && _dcomp.IsReady)
                    {
                        _dcomp.ChromaticShift = (_managedBackend != null) ? _managedBackend.ChromaticPulse : 0f;
                        int hr = _dcomp.Present(_dibBits, _bufW, _bufH, cfg);
                        if (!_firstPresentLogged)
                        {
                            _firstPresentLogged = true;
                            Native.LogDebug(string.Format("First DComp Present: hr=0x{0:X8} engine={1} preset=\"{2}\" hlsl={3} win={4}x{5} buf={6}x{7} hz={8}",
                                hr, _managedBackend != null ? "PureCSharp" : "LegacyDLL", CurrentEffectName,
                                _dcomp.ShaderActive, _winW, _winH, _bufW, _bufH, _monitorHz));
                        }
                        if (hr == DXGI_ERROR_DEVICE_REMOVED || hr == DXGI_ERROR_DEVICE_RESET)
                        {
                            deviceLostHr = hr;
                        }
                        else if (hr < 0 && hr != _lastPresentErrHr)
                        {
                            _lastPresentErrHr = hr;
                            Native.LogDebug(string.Format("DComp Present error: hr=0x{0:X8}", hr));
                        }
                        else if (hr >= 0)
                        {
                            _lastPresentErrHr = 0;
                            _deviceLostRetries = 0;
                        }
                    }
                    else if (_dcomp == null)
                    {
                        needGdiInvalidate = true;
                    }
                }

                if (deviceLostHr != 0)
                {
                    RecoverDeviceLost(deviceLostHr, myHandle);
                    continue;
                }

                if (needGdiInvalidate && myHandle != IntPtr.Zero)
                {
                    Native.InvalidateRect(myHandle, IntPtr.Zero, false);
                }

                // Refresh optional mirror preview window (~30 FPS) when open
                PreviewMirrorForm mirror = _mirrorPreview;
                if (mirror != null && !mirror.IsDisposed && (frameStartSec - lastMirrorPaintSec) >= 0.033)
                {
                    lastMirrorPaintSec = frameStartSec;
                    IntPtr mh = mirror.SafeHandle;
                    if (mh != IntPtr.Zero)
                        Native.InvalidateRect(mh, IntPtr.Zero, false);
                }

                // Frame pacing OUTSIDE _renderLock so UI resize/settings/exit never stall on VSync
                PaceFrame(cfg.FramePacing, clock, frameStartSec);
            }
        }

        private void PaceFrame(FramePacingMode mode, Stopwatch clock, double frameStartSec)
        {
            if (mode == FramePacingMode.VSync || mode == FramePacingMode.VSyncHalf)
            {
                int flushes = (mode == FramePacingMode.VSyncHalf) ? 2 : 1;
                double t0 = clock.Elapsed.TotalMilliseconds;
                bool dwmOk = true;
                for (int i = 0; i < flushes && _running; i++)
                {
                    if (Native.DwmFlush() != 0)
                    {
                        dwmOk = false;
                        break;
                    }
                }
                double waitedMs = clock.Elapsed.TotalMilliseconds - t0;
                if (!dwmOk || waitedMs < 2.0)
                {
                    int targetHz = Math.Max(15, _monitorHz > 0 ? _monitorHz : 60);
                    if (mode == FramePacingMode.VSyncHalf) targetHz = Math.Max(15, targetHz / 2);
                    SleepRemainder(clock, frameStartSec, 1000.0 / targetHz);
                }
                return;
            }

            double targetMs = 33.333;
            if (mode == FramePacingMode.Fixed60) targetMs = 1000.0 / 60.0;
            else if (mode == FramePacingMode.Fixed30) targetMs = 1000.0 / 30.0;
            else if (mode == FramePacingMode.Fixed15) targetMs = 1000.0 / 15.0;

            SleepRemainder(clock, frameStartSec, targetMs);
        }

        private static void SleepRemainder(Stopwatch clock, double frameStartSec, double targetMs)
        {
            double elapsedMs = (clock.Elapsed.TotalSeconds - frameStartSec) * 1000.0;
            double remainMs = targetMs - elapsedMs;
            if (remainMs > 1.5)
            {
                Thread.Sleep((int)remainMs);
            }
            else if (remainMs > 0.2)
            {
                Thread.Sleep(1);
            }
        }

        internal bool BlitCurrentFrameToDc(IntPtr dstDc, int dstW, int dstH)
        {
            lock (_renderLock)
            {
                if (_memDc == IntPtr.Zero || _bufW < 1 || _bufH < 1 || dstW < 1 || dstH < 1)
                    return false;

                if (_bufW == dstW && _bufH == dstH)
                {
                    return Native.BitBlt(dstDc, 0, 0, dstW, dstH, _memDc, 0, 0, Native.SRCCOPY);
                }

                // Aspect-safe centered blit (fills edge-to-edge when within 8% aspect tolerance)
                double srcAspect = (double)_bufW / _bufH;
                double dstAspect = (double)dstW / dstH;
                int x = 0, y = 0, w = dstW, h = dstH;
                if (Math.Abs(srcAspect - dstAspect) / dstAspect > 0.08)
                {
                    if (srcAspect > dstAspect)
                    {
                        h = Math.Max(1, (int)Math.Round(dstW / srcAspect));
                        y = (dstH - h) / 2;
                    }
                    else
                    {
                        w = Math.Max(1, (int)Math.Round(dstH * srcAspect));
                        x = (dstW - w) / 2;
                    }
                }

                // Fill ONLY the two letterbox/pillarbox black strips (zero flicker, no stale pixels)
                if (x > 0)
                {
                    Native.PatBlt(dstDc, 0, 0, x, dstH, Native.BLACKNESS);
                    int rightW = dstW - (x + w);
                    if (rightW > 0) Native.PatBlt(dstDc, x + w, 0, rightW, dstH, Native.BLACKNESS);
                }
                if (y > 0)
                {
                    Native.PatBlt(dstDc, 0, 0, dstW, y, Native.BLACKNESS);
                    int botH = dstH - (y + h);
                    if (botH > 0) Native.PatBlt(dstDc, 0, y + h, dstW, botH, Native.BLACKNESS);
                }

                Native.SetStretchBltMode(dstDc, Native.HALFTONE);
                Native.SetBrushOrgEx(dstDc, 0, 0, IntPtr.Zero);
                return Native.StretchBlt(dstDc, x, y, w, h, _memDc, 0, 0, _bufW, _bufH, Native.SRCCOPY);
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Suppressed to avoid flicker
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_dcomp != null) return;

            IntPtr hdc = e.Graphics.GetHdc();
            try
            {
                BlitCurrentFrameToDc(hdc, _winW, _winH);
                if (!_firstPresentLogged)
                {
                    _firstPresentLogged = true;
                    Native.LogDebug(string.Format("First GDI OnPaint: win={0}x{1} buf={2}x{3} visible={4}",
                        _winW, _winH, _bufW, _bufH, Native.IsWindowVisible(_hostHandle)));
                }
            }
            finally
            {
                e.Graphics.ReleaseHdc(hdc);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _disposing = true;
            StopRenderThread();

            if (_mirrorPreview != null && !_mirrorPreview.IsDisposed)
            {
                try { _mirrorPreview.Close(); } catch { }
                _mirrorPreview = null;
            }

            lock (_renderLock)
            {
                // Detach and release DComp/DXGI/D3D11 BEFORE SetParent(Handle, IntPtr.Zero)
                if (_dcomp != null) { _dcomp.Dispose(); _dcomp = null; }
                if (_managedBackend != null) { _managedBackend.Dispose(); _managedBackend = null; }
                if (_legacyPlugin != null) { _legacyPlugin.Dispose(); _legacyPlugin = null; }
                FreeBackbufferLocked();
            }

            DetachFromDesktop();
            base.OnFormClosing(e);
        }

        // Lightweight resizable preview window mirroring the live desktop Alchemy buffer
        private sealed class PreviewMirrorForm : Form
        {
            private readonly DesktopWallpaperHost _host;
            private IntPtr _cachedHandle;

            public IntPtr SafeHandle { get { return _cachedHandle; } }

            public PreviewMirrorForm(DesktopWallpaperHost host, Icon sharedIcon)
            {
                _host = host;
                Text = "Alchemy Desktop — Предпросмотр";
                if (sharedIcon != null) Icon = sharedIcon;
                FormBorderStyle = FormBorderStyle.Sizable;
                ClientSize = new Size(960, 540);
                MinimumSize = new Size(320, 180);
                StartPosition = FormStartPosition.CenterScreen;
                BackColor = Color.Black;
                SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            }

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                _cachedHandle = Handle;
                ApplyDarkTitleBar(Handle);
            }

            protected override void OnHandleDestroyed(EventArgs e)
            {
                _cachedHandle = IntPtr.Zero;
                base.OnHandleDestroyed(e);
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                IntPtr hdc = e.Graphics.GetHdc();
                try
                {
                    _host.BlitCurrentFrameToDc(hdc, ClientSize.Width, ClientSize.Height);
                }
                finally
                {
                    e.Graphics.ReleaseHdc(hdc);
                }
            }
        }
    }
}
