using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using AlchemyWallpaper.Core;

namespace AlchemyWallpaper.UI
{
    /// <summary>
    /// Host contract implemented by the application entry point / coordinator
    /// to connect the desktop wallpaper host, audio engine, settings, and UI.
    /// </summary>
    public interface IWallpaperController
    {
        AppSettings CurrentSettings { get; }
        void ApplySettings(AppSettings updated, bool save);
        bool IsPaused { get; set; }
        bool IsWallpaperAttached { get; }
        string ActivePresenterInfo { get; }
        bool IsLiveAudioActive { get; }
        int MonitorRefreshHz { get; }
        void RestartEffect();
        void TogglePreviewWindow();
        bool IsAutostartEnabled();
        void SetAutostartEnabled(bool enabled);
        void RequestExit();

        // v2.1 live mini-viewport preview & stereo VU peaks
        bool BlitLivePreview(IntPtr hdc, int width, int height);
        float PeakL { get; }
        float PeakR { get; }

        // v3.0 pure C# Alchemy active effect/preset name
        string CurrentEffectName { get; }
    }

    /// <summary>
    /// Manages the Windows system tray icon, dark Aero context menu, instant RU/EN
    /// localization updates, and lifecycle of ControlPanelForm.
    /// </summary>
    public sealed class TrayController : IDisposable
    {
        private readonly IWallpaperController _controller;
        private readonly Icon _appIcon;
        private readonly bool _ownsIcon;
        private readonly ContextMenuStrip _menu;
        private readonly NotifyIcon _tray;

        private readonly ToolStripMenuItem _openItem;
        private readonly ToolStripMenuItem _pauseItem;
        private readonly ToolStripMenuItem _nextEffectItem;
        private readonly ToolStripMenuItem _previewItem;
        private readonly ToolStripMenuItem _autostartItem;
        private readonly ToolStripMenuItem _dataFolderItem;
        private readonly ToolStripMenuItem _exitItem;

        private ControlPanelForm _settingsForm;
        private bool _disposed;

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_SHOWWINDOW = 0x0040;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

        public TrayController(IWallpaperController controller)
            : this(controller, false, null)
        {
        }

        public TrayController(IWallpaperController controller, bool openSettingsOnStart)
            : this(controller, openSettingsOnStart, null)
        {
        }

        public TrayController(IWallpaperController controller, bool openSettingsOnStart, Icon appIcon)
        {
            if (controller == null)
                throw new ArgumentNullException("controller");

            _controller = controller;
            if (appIcon != null)
            {
                _appIcon = appIcon;
                _ownsIcon = false;
            }
            else
            {
                _appIcon = CreateAppIcon();
                _ownsIcon = true;
            }

            _openItem = new ToolStripMenuItem();
            _pauseItem = new ToolStripMenuItem();
            _nextEffectItem = new ToolStripMenuItem();
            _previewItem = new ToolStripMenuItem();
            _autostartItem = new ToolStripMenuItem();
            _dataFolderItem = new ToolStripMenuItem();
            _exitItem = new ToolStripMenuItem();
            _menu = BuildContextMenu();

            _tray = new NotifyIcon();
            _tray.Icon = _appIcon;
            _tray.ContextMenuStrip = _menu;
            _tray.MouseDoubleClick += OnTrayMouseDoubleClick;
            RefreshLanguage();
            _tray.Visible = true;

            if (openSettingsOnStart)
            {
                ShowSettingsWindow();
            }
        }

        public ControlPanelForm SettingsForm
        {
            get { return _settingsForm; }
        }

        public Icon AppIcon
        {
            get { return _appIcon; }
        }

        private string CurrentLanguage()
        {
            AppSettings s = _controller.CurrentSettings;
            return s != null ? s.Language : AppSettings.DefaultLanguage();
        }

        /// <summary>
        /// Opens or brings the settings control panel to the foreground.
        /// Safe to call from tray double-click, menu item, or single-instance wakeup.
        /// </summary>
        public void ShowSettingsWindow()
        {
            if (_disposed)
                return;

            if (_settingsForm == null || _settingsForm.IsDisposed)
            {
                _settingsForm = new ControlPanelForm(_controller, _appIcon);
                _settingsForm.LanguageChanged += OnSettingsFormLanguageChanged;
            }

            _settingsForm.SyncFromController();

            if (!_settingsForm.Visible)
            {
                _settingsForm.Show();
            }

            if (_settingsForm.WindowState == FormWindowState.Minimized)
            {
                _settingsForm.WindowState = FormWindowState.Normal;
            }

            // Flicker-free Win32 bring-to-front without Form.TopMost RecreateHandle()
            IntPtr hwnd = _settingsForm.Handle;
            if (hwnd != IntPtr.Zero)
            {
                SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                SetWindowPos(hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                SetForegroundWindow(hwnd);
            }
            _settingsForm.BringToFront();
            _settingsForm.Activate();
        }

        /// <summary>
        /// Hides the settings window to the system tray if it is currently visible.
        /// </summary>
        public void HideSettingsWindow()
        {
            if (_disposed || _settingsForm == null || _settingsForm.IsDisposed)
                return;

            if (_settingsForm.Visible)
            {
                _settingsForm.Hide();
            }
        }

        /// <summary>
        /// Immediately re-localizes tray tooltip and all context menu items using L10n.
        /// </summary>
        public void RefreshLanguage()
        {
            if (_disposed)
                return;

            try
            {
                string lang = CurrentLanguage();
                string tip = L10n.T(lang, "app.tray_tooltip");
                if (tip.Length > 63) tip = tip.Substring(0, 63);
                _tray.Text = tip;

                _openItem.Text = L10n.T(lang, "tray.open");
                _pauseItem.Text = _controller.IsPaused ? L10n.T(lang, "tray.resume") : L10n.T(lang, "tray.pause");
                _nextEffectItem.Text = L10n.T(lang, "tray.next_effect");
                _previewItem.Text = L10n.T(lang, "tray.preview");
                _autostartItem.Text = L10n.T(lang, "tray.autostart");
                _dataFolderItem.Text = L10n.T(lang, "tray.data_folder");
                _exitItem.Text = L10n.T(lang, "tray.exit");
            }
            catch
            {
            }
        }

        /// <summary>
        /// Refreshes tray menu items and live status in the settings window if open.
        /// </summary>
        public void RefreshState()
        {
            if (_disposed)
                return;

            SyncMenuState();
            if (_settingsForm != null && !_settingsForm.IsDisposed && _settingsForm.Visible)
            {
                _settingsForm.RefreshLiveStatus();
            }
        }

        private void OnSettingsFormLanguageChanged(object sender, EventArgs e)
        {
            RefreshLanguage();
        }

        private void OnTrayMouseDoubleClick(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                ShowSettingsWindow();
            }
        }

        private ContextMenuStrip BuildContextMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.ShowImageMargin = true;
            menu.ShowCheckMargin = true;
            menu.BackColor = Color.FromArgb(14, 22, 38);
            menu.ForeColor = AeroTheme.TextPrimary;
            menu.Font = new Font("Segoe UI", 9.25f, FontStyle.Regular);
            menu.Renderer = new AeroDarkMenuRenderer();
            menu.Opening += OnMenuOpening;

            _openItem.Font = new Font(menu.Font, FontStyle.Bold);
            _openItem.Click += delegate { ShowSettingsWindow(); };
            menu.Items.Add(_openItem);

            menu.Items.Add(new ToolStripSeparator());

            _pauseItem.Click += delegate
            {
                _controller.IsPaused = !_controller.IsPaused;
                RefreshState();
            };
            menu.Items.Add(_pauseItem);

            _nextEffectItem.Click += delegate
            {
                _controller.RestartEffect();
                RefreshState();
            };
            menu.Items.Add(_nextEffectItem);

            _previewItem.Click += delegate
            {
                _controller.TogglePreviewWindow();
                RefreshState();
            };
            menu.Items.Add(_previewItem);

            menu.Items.Add(new ToolStripSeparator());

            _autostartItem.Click += delegate
            {
                bool next = !_controller.IsAutostartEnabled();
                _controller.SetAutostartEnabled(next);
                SyncMenuState();
                if (_settingsForm != null && !_settingsForm.IsDisposed && _settingsForm.Visible)
                {
                    _settingsForm.SyncAutostartCheckbox();
                }
            };
            menu.Items.Add(_autostartItem);

            _dataFolderItem.Click += delegate { OpenSettingsFolder(); };
            menu.Items.Add(_dataFolderItem);

            menu.Items.Add(new ToolStripSeparator());

            _exitItem.ForeColor = Color.FromArgb(255, 146, 162);
            _exitItem.Click += delegate
            {
                if (_tray != null)
                {
                    _tray.Visible = false;
                }
                if (_settingsForm != null && !_settingsForm.IsDisposed)
                {
                    _settingsForm.AllowRealClose();
                }
                _controller.RequestExit();
            };
            menu.Items.Add(_exitItem);

            SyncMenuState();
            return menu;
        }

        internal static void OpenSettingsFolder()
        {
            try
            {
                string dir = Path.GetDirectoryName(AppSettings.SettingsPath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                    Process.Start("explorer.exe", dir);
                }
            }
            catch
            {
            }
        }

        private void OnMenuOpening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            RefreshLanguage();
            SyncMenuState();
        }

        private void SyncMenuState()
        {
            try
            {
                string lang = CurrentLanguage();
                _pauseItem.Text = _controller.IsPaused ? L10n.T(lang, "tray.resume") : L10n.T(lang, "tray.pause");
                _autostartItem.Checked = _controller.IsAutostartEnabled();
            }
            catch
            {
            }
        }

        /// <summary>
        /// Draws a sharp glossy WMP-Alchemy sapphire + cyan + gold orb icon without leaking native HICON handles.
        /// </summary>
        internal static Icon CreateAppIcon()
        {
            using (Bitmap bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);
                AeroTheme.PaintAlchemyOrbEmblem(g, 1f, 1f, 30f);

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (Icon temp = Icon.FromHandle(hIcon))
                    {
                        return (Icon)temp.Clone();
                    }
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;

            try
            {
                if (_tray != null)
                {
                    _tray.Visible = false;
                    _tray.MouseDoubleClick -= OnTrayMouseDoubleClick;
                    _tray.Dispose();
                }
            }
            catch
            {
            }

            try
            {
                if (_settingsForm != null && !_settingsForm.IsDisposed)
                {
                    _settingsForm.LanguageChanged -= OnSettingsFormLanguageChanged;
                    _settingsForm.AllowRealClose();
                    _settingsForm.Close();
                    _settingsForm.Dispose();
                }
            }
            catch
            {
            }

            try
            {
                if (_menu != null)
                {
                    _menu.Opening -= OnMenuOpening;
                    _menu.Dispose();
                }
            }
            catch
            {
            }

            try
            {
                if (_ownsIcon && _appIcon != null)
                {
                    _appIcon.Dispose();
                }
            }
            catch
            {
            }
        }

        private sealed class AeroDarkMenuRenderer : ToolStripProfessionalRenderer
        {
            public AeroDarkMenuRenderer()
                : base(new AeroDarkColorTable())
            {
                RoundedEdges = false;
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                if (e.Item != null && e.Item.ForeColor != SystemColors.ControlText)
                {
                    e.TextColor = e.Item.ForeColor;
                }
                else
                {
                    e.TextColor = AeroTheme.TextPrimary;
                }
                base.OnRenderItemText(e);
            }

            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
            {
                int y = e.Item.Height / 2;
                using (Pen p = new Pen(Color.FromArgb(42, 68, 108)))
                {
                    e.Graphics.DrawLine(p, 8, y, e.Item.Width - 8, y);
                }
            }

            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
            {
                Rectangle r = new Rectangle(e.ImageRectangle.Left + 2, e.ImageRectangle.Top + 2, 14, 14);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(55, 64, 198, 255)))
                using (Pen border = new Pen(AeroTheme.CyanGlow, 1.3f))
                using (Pen check = new Pen(Color.FromArgb(180, 240, 255), 2f))
                {
                    e.Graphics.FillRectangle(bg, r);
                    e.Graphics.DrawRectangle(border, r);
                    e.Graphics.DrawLine(check, r.Left + 3, r.Top + 7, r.Left + 6, r.Top + 10);
                    e.Graphics.DrawLine(check, r.Left + 6, r.Top + 10, r.Left + 11, r.Top + 4);
                }
            }
        }

        private sealed class AeroDarkColorTable : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground
            {
                get { return Color.FromArgb(14, 22, 38); }
            }

            public override Color ImageMarginGradientBegin
            {
                get { return Color.FromArgb(14, 22, 38); }
            }

            public override Color ImageMarginGradientMiddle
            {
                get { return Color.FromArgb(14, 22, 38); }
            }

            public override Color ImageMarginGradientEnd
            {
                get { return Color.FromArgb(14, 22, 38); }
            }

            public override Color MenuBorder
            {
                get { return Color.FromArgb(54, 96, 148); }
            }

            public override Color MenuItemBorder
            {
                get { return Color.FromArgb(88, 198, 255); }
            }

            public override Color MenuItemSelected
            {
                get { return Color.FromArgb(26, 54, 96); }
            }

            public override Color MenuItemSelectedGradientBegin
            {
                get { return Color.FromArgb(30, 66, 118); }
            }

            public override Color MenuItemSelectedGradientEnd
            {
                get { return Color.FromArgb(20, 44, 82); }
            }

            public override Color SeparatorDark
            {
                get { return Color.FromArgb(42, 68, 108); }
            }

            public override Color SeparatorLight
            {
                get { return Color.FromArgb(42, 68, 108); }
            }
        }
    }
}
