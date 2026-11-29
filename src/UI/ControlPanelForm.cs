using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using AlchemyWallpaper.Core;

namespace AlchemyWallpaper.UI
{
    /// <summary>
    /// Nostalgic Windows Media Player 10/11 x Frutiger Aero Obsidian Glass Deck
    /// for live Alchemy Wallpaper control, with embedded live preview, stereo VU meter,
    /// quick mood presets, instant RU/EN localization, and yar_ep tribute branding.
    /// </summary>
    public sealed class ControlPanelForm : Form
    {
        private const int WM_NCLBUTTONDOWN = 0x00A1;
        private const int HTCAPTION = 0x0002;

        private readonly IWallpaperController _controller;
        private readonly Timer _previewTimer;
        private readonly Timer _statusTimer;
        private readonly Timer _saveDebounceTimer;
        private readonly ToolTip _toolTip;
        private readonly AeroCursorSet _aeroCursors;
        private readonly bool _ownsIcon;
        private readonly float _dpiScale;

        private bool _suppressEvents;
        private bool _allowRealClose;
        private bool _hasPendingSave;
        private int _activeTab;
        private int _activePresetIndex = -1;
        private string _lang;

        // Top chrome controls
        private AeroLangToggle _langToggle;
        private AeroOrbButton _btnMinTray;
        private AeroOrbButton _btnCloseTray;

        // Hero live viewport + transport deck
        private AlchemyMiniViewport _miniViewport;
        private AeroOrbButton _btnPlayPause;
        private AeroPillButton _btnNextEffect;
        private AeroPillButton _btnPopOut;
        private AeroPillButton _btnReset;
        private Label _lblTransportState;
        private Color _transportDotColor = AeroTheme.EmeraldGlow;
        private Panel _transportStateChip;

        // Mood presets strip
        private Label _lblPresets;
        private AeroPillButton[] _presetButtons;

        // 3 Glass Navigation Tabs
        private AeroPillButton _tabVisuals;
        private AeroPillButton _tabAudio;
        private AeroPillButton _tabSystem;

        // Tab Content Deck
        private AeroGlassPanel _tabDeck;
        private Panel _pageVisuals;
        private Panel _pageAudio;
        private Panel _pageSystem;

        // Tab 0: Visuals & Upscale
        private Font _compactComboFont;
        private Label _lblStyle;
        private Label _lblUpscale;
        private Label _lblPacing;
        private AeroComboBox _cmbStyle;
        private AeroComboBox _cmbUpscale;
        private AeroComboBox _cmbPacing;
        private AeroSlider _slRenderScale;
        private AeroSlider _slSharpen;
        private AeroSlider _slGlow;
        private AeroSlider _slBrightness;
        private AeroSlider _slContrast;
        private AeroSlider _slSaturation;

        // Tab 1: Oscillation & Audio
        private Label _lblOscMode;
        private AeroComboBox _cmbOscMode;
        private AeroSlider _slAudioGain;
        private AeroSlider _slSmoothing;
        private AeroSlider _slOscSpeed;
        private AeroSlider _slOscEnergy;
        private AeroSlider _slSilenceTimeout;
        private AeroGlassPanel _audioInfoCard;
        private Label _lblAudioSourceTitle;
        private Label _lblAudioSourceDesc;

        // Tab 2: System & About
        private Label _lblSecSystem;
        private AeroToggle _tglAutoPause;
        private AeroToggle _tglAutostart;
        private AeroToggle _tglStartMinimized;
        private AeroGlassPanel _aboutCard;
        private Label _lblAboutTitle;
        private Label _lblAboutDesc;
        private Label _lblAboutCredits;
        private AeroPillButton _btnOpenDataFolder;

        // Footer bar
        private AeroPillButton _btnHideTray;
        private AeroPillButton _btnExit;

        public event EventHandler LanguageChanged;

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        public ControlPanelForm(IWallpaperController controller)
            : this(controller, null)
        {
        }

        public ControlPanelForm(IWallpaperController controller, Icon appIcon)
        {
            if (controller == null)
                throw new ArgumentNullException("controller");

            _controller = controller;
            _dpiScale = DetectDpiScale(this);
            AppSettings initSettings = _controller.CurrentSettings;
            _lang = initSettings != null ? AppSettings.NormalizeLanguage(initSettings.Language) : AppSettings.DefaultLanguage();

            SuspendLayout();

            Text = "Alchemy Desktop · by yar_ep";
            if (appIcon != null)
            {
                Icon = appIcon;
                _ownsIcon = false;
            }
            else
            {
                Icon = TrayController.CreateAppIcon();
                _ownsIcon = true;
            }

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = true;
            AutoScaleMode = AutoScaleMode.None;
            Font = new Font("Segoe UI", 9f, FontStyle.Regular);
            BackColor = AeroTheme.CanvasMid;
            ForeColor = AeroTheme.TextPrimary;
            DoubleBuffered = true;
            KeyPreview = true;

            ClientSize = new Size(S(584), S(746));

            _toolTip = new ToolTip();
            _toolTip.InitialDelay = 450;
            _toolTip.ReshowDelay = 200;
            _toolTip.AutoPopDelay = 4500;

            _aeroCursors = new AeroCursorSet();
            Cursor = _aeroCursors.Arrow;

            BuildUi();
            ApplyAeroCursors(this);
            ApplyLocalization();
            SelectTab(0);

            ResumeLayout(true);

            _previewTimer = new Timer();
            _previewTimer.Interval = 33; // ~30 FPS live mini-viewport while visible
            _previewTimer.Tick += delegate
            {
                if (Visible && !IsDisposed && WindowState != FormWindowState.Minimized)
                {
                    _miniViewport.SampleLiveFrame();
                }
            };

            _statusTimer = new Timer();
            _statusTimer.Interval = 600;
            _statusTimer.Tick += delegate
            {
                if (Visible && !IsDisposed)
                {
                    RefreshLiveStatus();
                }
            };

            _saveDebounceTimer = new Timer();
            _saveDebounceTimer.Interval = 350;
            _saveDebounceTimer.Tick += OnSaveDebounceTick;

            SyncFromController();
        }

        internal void AllowRealClose()
        {
            _allowRealClose = true;
        }

        public void SelectTab(int index)
        {
            if (index < 0) index = 0;
            if (index > 2) index = 2;
            _activeTab = index;

            _tabVisuals.Selected = (index == 0);
            _tabAudio.Selected = (index == 1);
            _tabSystem.Selected = (index == 2);

            _pageVisuals.Visible = (index == 0);
            _pageAudio.Visible = (index == 1);
            _pageSystem.Visible = (index == 2);

            if (index == 2)
            {
                SyncAutostartCheckbox();
            }

            _tabDeck.Invalidate(true);
        }

        public void SetLanguage(string lang, bool persist)
        {
            string normalized = AppSettings.NormalizeLanguage(lang);
            _lang = normalized;

            _suppressEvents = true;
            try
            {
                _langToggle.IsRu = L10n.IsRu(_lang);
            }
            finally
            {
                _suppressEvents = false;
            }

            if (persist)
            {
                AppSettings updated = ReadSettingsFromUi();
                updated.Language = _lang;
                _controller.ApplySettings(updated, true);
            }

            ApplyLocalization();
            RefreshLiveStatus();
            Invalidate(true);

            EventHandler handler = LanguageChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        public void RefreshPreviewNow()
        {
            if (_miniViewport != null && !_miniViewport.IsDisposed)
            {
                _miniViewport.SampleLiveFrame();
            }
        }

        /// <summary>
        /// Renders crisp PNG screenshots of all tabs in RU and Visuals in EN
        /// for headless --capture-ui verification without modifying user settings.
        /// </summary>
        public void CapturePreviewScreenshots(string outDir)
        {
            if (string.IsNullOrEmpty(outDir))
                throw new ArgumentNullException("outDir");

            Directory.CreateDirectory(outDir);
            string origLang = _lang;
            int origTab = _activeTab;
            bool wasVisible = Visible;
            Point origLoc = Location;
            FormStartPosition origStart = StartPosition;
            bool origTaskbar = ShowInTaskbar;

            try
            {
                if (!wasVisible)
                {
                    StartPosition = FormStartPosition.Manual;
                    ShowInTaskbar = false;
                    Location = new Point(-32000, -32000);
                    Show();
                    // Stop live timers so headless capture is deterministic
                    if (_previewTimer != null) _previewTimer.Stop();
                    if (_statusTimer != null) _statusTimer.Stop();
                }

                PerformLayout();
                Application.DoEvents();

                SetLanguage("ru", false);
                SelectTab(0);
                RefreshPreviewNow();
                RefreshLiveStatus();
                Application.DoEvents();
                SaveFormBitmap(Path.Combine(outDir, "ui_ru_visuals.png"));

                SelectTab(1);
                RefreshPreviewNow();
                RefreshLiveStatus();
                Application.DoEvents();
                SaveFormBitmap(Path.Combine(outDir, "ui_ru_audio.png"));

                SelectTab(2);
                RefreshPreviewNow();
                RefreshLiveStatus();
                Application.DoEvents();
                SaveFormBitmap(Path.Combine(outDir, "ui_ru_system.png"));

                SetLanguage("en", false);
                SelectTab(0);
                RefreshPreviewNow();
                RefreshLiveStatus();
                Application.DoEvents();
                SaveFormBitmap(Path.Combine(outDir, "ui_en_visuals.png"));
            }
            finally
            {
                SetLanguage(origLang, false);
                SelectTab(origTab);
                if (!wasVisible)
                {
                    Hide();
                    Location = origLoc;
                    StartPosition = origStart;
                    ShowInTaskbar = origTaskbar;
                }
            }
        }

        private void SaveFormBitmap(string path)
        {
            using (Bitmap bmp = new Bitmap(Width, Height, PixelFormat.Format32bppArgb))
            {
                DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
                bmp.Save(path, ImageFormat.Png);
            }
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (_previewTimer != null && _statusTimer != null)
            {
                if (Visible && !IsDisposed)
                {
                    RefreshPreviewNow();
                    RefreshLiveStatus();
                    _previewTimer.Start();
                    _statusTimer.Start();
                }
                else
                {
                    _previewTimer.Stop();
                    _statusTimer.Stop();
                    FlushPendingSave();
                }
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            FlushPendingSave();
            if (!_allowRealClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                Hide();
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            // Allow dragging the borderless Aero deck by the glossy header bar
            if (e.Button == MouseButtons.Left && e.Y <= S(58))
            {
                BeginWindowDrag();
            }
        }

        private void BeginWindowDrag()
        {
            try
            {
                ReleaseCapture();
                SendMessage(Handle, WM_NCLBUTTONDOWN, new IntPtr(HTCAPTION), IntPtr.Zero);
            }
            catch
            {
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // 1. Deep midnight-sapphire obsidian canvas gradient
            using (LinearGradientBrush bg = new LinearGradientBrush(
                ClientRectangle,
                AeroTheme.CanvasTop,
                AeroTheme.CanvasBottom,
                LinearGradientMode.Vertical))
            {
                ColorBlend blend = new ColorBlend(3);
                blend.Colors = new Color[] { AeroTheme.CanvasTop, AeroTheme.CanvasMid, AeroTheme.CanvasBottom };
                blend.Positions = new float[] { 0f, 0.42f, 1f };
                bg.InterpolationColors = blend;
                g.FillRectangle(bg, ClientRectangle);
            }

            // 2. Soft WMP sapphire radial aura behind the header & viewport
            using (GraphicsPath auraPath = new GraphicsPath())
            {
                auraPath.AddEllipse(-S(60), -S(90), Width + S(120), S(320));
                using (PathGradientBrush aura = new PathGradientBrush(auraPath))
                {
                    aura.CenterPoint = new PointF(Width * 0.5f, S(48));
                    aura.CenterColor = Color.FromArgb(78, 28, 128, 228);
                    aura.SurroundColors = new Color[] { Color.FromArgb(0, 8, 16, 32) };
                    g.FillPath(aura, auraPath);
                }
            }

            // 3. Glossy Aero top header bar (Y = 1..56)
            int headerH = S(56);
            Rectangle headerRect = new Rectangle(1, 1, Width - 2, headerH);
            using (LinearGradientBrush hbg = new LinearGradientBrush(
                headerRect,
                AeroTheme.HeaderTop,
                AeroTheme.HeaderBottom,
                LinearGradientMode.Vertical))
            {
                g.FillRectangle(hbg, headerRect);
            }

            // Classic WMP upper half glass reflection band on header
            Rectangle headerGloss = new Rectangle(1, 1, Width - 2, headerH / 2);
            using (LinearGradientBrush hgb = new LinearGradientBrush(
                headerGloss,
                Color.FromArgb(46, 200, 236, 255),
                Color.FromArgb(6, 200, 236, 255),
                LinearGradientMode.Vertical))
            {
                g.FillRectangle(hgb, headerGloss);
            }

            using (Pen hLine = new Pen(Color.FromArgb(58, 108, 166), 1f))
            {
                g.DrawLine(hLine, 1, headerH, Width - 2, headerH);
            }

            // Header Alchemy plasma orb emblem + title + WMP TRIBUTE badge + by yar_ep + tagline
            PaintHeaderBranding(g);

            // 4. Glossy Footer Bar (bottom 44px)
            int footerH = S(44);
            int footerY = Height - footerH - 1;
            Rectangle footerRect = new Rectangle(1, footerY, Width - 2, footerH);
            using (LinearGradientBrush fbg = new LinearGradientBrush(
                footerRect,
                Color.FromArgb(14, 24, 42),
                Color.FromArgb(7, 11, 20),
                LinearGradientMode.Vertical))
            {
                g.FillRectangle(fbg, footerRect);
            }
            using (Pen fLine = new Pen(Color.FromArgb(44, 78, 122), 1f))
            {
                g.DrawLine(fLine, 1, footerY, Width - 2, footerY);
            }

            PaintFooterBranding(g, footerY, footerH);

            // 5. Crisp luminous obsidian-sapphire outer frame
            using (Pen innerGlow = new Pen(Color.FromArgb(74, 138, 206), 1f))
            using (Pen outerRim = new Pen(Color.FromArgb(14, 28, 50), 1f))
            {
                g.DrawRectangle(innerGlow, 1, 1, Width - 3, Height - 3);
                g.DrawRectangle(outerRim, 0, 0, Width - 1, Height - 1);
            }

            // Top specular hairline across the whole window edge
            using (Pen topSpec = new Pen(Color.FromArgb(90, 178, 230, 255), 1f))
            {
                g.DrawLine(topSpec, 2, 1, Width - 3, 1);
            }
        }

        private void PaintHeaderBranding(Graphics g)
        {
            int orbSize = S(32);
            AeroTheme.PaintAlchemyOrbEmblem(g, S(16), S(12), orbSize);

            int textX = S(56);
            string title = L10n.T(_lang, "app.title").ToUpperInvariant();
            string badge = L10n.T(_lang, "app.badge");
            string byText = L10n.T(_lang, "app.by");
            string tagline = L10n.T(_lang, "app.tagline");

            using (Font titleFont = new Font("Segoe UI Semibold", 11.25f, FontStyle.Bold))
            using (Font badgeFont = new Font("Segoe UI Semibold", 7f, FontStyle.Bold))
            using (Font byFont = new Font("Segoe UI", 8.25f, FontStyle.Italic))
            using (Font tagFont = new Font("Segoe UI", 8f, FontStyle.Regular))
            {
                Size titleSize = TextRenderer.MeasureText(title, titleFont, new Size(S(240), S(24)), TextFormatFlags.NoPadding);
                TextRenderer.DrawText(
                    g, title, titleFont,
                    new Rectangle(textX, S(8), titleSize.Width + S(4), S(22)),
                    AeroTheme.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

                // Glowing WMP TRIBUTE badge capsule
                int badgeX = textX + titleSize.Width + S(8);
                Size badgeSize = TextRenderer.MeasureText(badge, badgeFont, new Size(S(110), S(18)), TextFormatFlags.NoPadding);
                Rectangle badgeRect = new Rectangle(badgeX, S(11), badgeSize.Width + S(12), S(16));
                using (GraphicsPath bp = AeroTheme.CreateRoundedRect(badgeRect.X, badgeRect.Y, badgeRect.Width, badgeRect.Height, S(8)))
                using (SolidBrush bbg = new SolidBrush(Color.FromArgb(46, 54, 178, 255)))
                using (Pen bpen = new Pen(Color.FromArgb(145, 86, 212, 255), 1f))
                {
                    g.FillPath(bbg, bp);
                    g.DrawPath(bpen, bp);
                }
                TextRenderer.DrawText(
                    g, badge, badgeFont, badgeRect,
                    AeroTheme.CyanGlow,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

                // Tasteful "by yar_ep" signature in warm gold-ice right beside the badge
                int byX = badgeRect.Right + S(8);
                int byMaxW = Math.Max(S(50), _langToggle.Left - byX - S(8));
                TextRenderer.DrawText(
                    g, byText, byFont,
                    new Rectangle(byX, S(10), byMaxW, S(18)),
                    AeroTheme.GoldAccent,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                // Tagline
                int tagMaxW = Math.Max(S(120), _langToggle.Left - textX - S(10));
                TextRenderer.DrawText(
                    g, tagline, tagFont,
                    new Rectangle(textX, S(31), tagMaxW, S(17)),
                    AeroTheme.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }

        private void PaintFooterBranding(Graphics g, int footerY, int footerH)
        {
            string hint = L10n.T(_lang, "footer.hint");
            using (Font ff = new Font("Segoe UI", 8.25f, FontStyle.Regular))
            {
                int maxW = Math.Max(S(120), _btnHideTray.Left - S(28));
                TextRenderer.DrawText(
                    g,
                    hint,
                    ff,
                    new Rectangle(S(18), footerY, maxW, footerH),
                    AeroTheme.TextMuted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }

        private void BuildUi()
        {
            int padX = S(18);
            int contentW = ClientSize.Width - padX * 2;

            // --- Header Right Controls (RU | EN toggle + Min + Close orbs) ---
            _langToggle = new AeroLangToggle();
            _langToggle.Bounds = new Rectangle(ClientSize.Width - S(152), S(16), S(70), S(24));
            _langToggle.IsRu = L10n.IsRu(_lang);
            _langToggle.LanguageToggled += delegate
            {
                SetLanguage(_langToggle.IsRu ? "ru" : "en", true);
            };
            Controls.Add(_langToggle);

            _btnMinTray = new AeroOrbButton();
            _btnMinTray.Glyph = AeroGlyph.Minimize;
            _btnMinTray.Bounds = new Rectangle(ClientSize.Width - S(72), S(15), S(26), S(26));
            _btnMinTray.Click += delegate
            {
                FlushPendingSave();
                Hide();
            };
            Controls.Add(_btnMinTray);

            _btnCloseTray = new AeroOrbButton();
            _btnCloseTray.Glyph = AeroGlyph.Close;
            _btnCloseTray.IsDangerHover = true;
            _btnCloseTray.Bounds = new Rectangle(ClientSize.Width - S(40), S(15), S(26), S(26));
            _btnCloseTray.Click += delegate
            {
                FlushPendingSave();
                Hide();
            };
            Controls.Add(_btnCloseTray);

            // --- Hero Mini-Viewport (Live Alchemy + Stereo VU) ---
            _miniViewport = new AlchemyMiniViewport(_controller);
            _miniViewport.Bounds = new Rectangle(padX, S(66), contentW, S(166));
            Controls.Add(_miniViewport);

            // --- WMP 11 Liquid-Glass Transport Deck ---
            AeroGlassPanel transportDeck = new AeroGlassPanel();
            transportDeck.Bounds = new Rectangle(padX, S(240), contentW, S(58));
            transportDeck.CornerRadius = S(12);
            transportDeck.TopColor = Color.FromArgb(20, 34, 58);
            transportDeck.BottomColor = Color.FromArgb(10, 17, 32);
            Controls.Add(transportDeck);

            int orbD = S(50);
            int orbX = (transportDeck.Width - orbD) / 2;
            int orbY = (transportDeck.Height - orbD) / 2;
            _btnPlayPause = new AeroOrbButton();
            _btnPlayPause.IsPrimarySapphire = true;
            _btnPlayPause.Glyph = AeroGlyph.Pause;
            _btnPlayPause.Bounds = new Rectangle(orbX, orbY, orbD, orbD);
            _btnPlayPause.Click += delegate
            {
                _controller.IsPaused = !_controller.IsPaused;
                RefreshLiveStatus();
            };
            transportDeck.Controls.Add(_btnPlayPause);

            int sideBtnH = S(30);
            int sideBtnY = (transportDeck.Height - sideBtnH) / 2;
            int sideGap = S(8);
            int leftAreaW = orbX - S(16) - S(10);
            int leftBtnW = (leftAreaW - sideGap) / 2;

            _btnNextEffect = new AeroPillButton();
            _btnNextEffect.Glyph = AeroGlyph.NextEffect;
            _btnNextEffect.Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Regular);
            _btnNextEffect.Bounds = new Rectangle(S(12), sideBtnY, leftBtnW, sideBtnH);
            _btnNextEffect.Click += delegate
            {
                _controller.RestartEffect();
                RefreshPreviewNow();
                RefreshLiveStatus();
            };
            transportDeck.Controls.Add(_btnNextEffect);

            _btnPopOut = new AeroPillButton();
            _btnPopOut.Glyph = AeroGlyph.PopOut;
            _btnPopOut.Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Regular);
            _btnPopOut.Bounds = new Rectangle(S(12) + leftBtnW + sideGap, sideBtnY, leftBtnW, sideBtnH);
            _btnPopOut.Click += delegate
            {
                _controller.TogglePreviewWindow();
                RefreshLiveStatus();
            };
            transportDeck.Controls.Add(_btnPopOut);

            int rightStartX = orbX + orbD + S(12);
            int rightAreaW = transportDeck.Width - rightStartX - S(12);
            int resetW = S(88);
            int stateW = rightAreaW - resetW - sideGap;

            _btnReset = new AeroPillButton();
            _btnReset.Glyph = AeroGlyph.Reset;
            _btnReset.Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Regular);
            _btnReset.Bounds = new Rectangle(rightStartX, sideBtnY, resetW, sideBtnH);
            _btnReset.Click += OnResetDefaultsClick;
            transportDeck.Controls.Add(_btnReset);

            _transportStateChip = new Panel();
            _transportStateChip.Bounds = new Rectangle(rightStartX + resetW + sideGap, sideBtnY, Math.Max(S(80), stateW), sideBtnH);
            _transportStateChip.BackColor = Color.Transparent;
            _transportStateChip.Paint += OnPaintTransportStateChip;
            transportDeck.Controls.Add(_transportStateChip);

            _lblTransportState = new Label();
            _lblTransportState.Bounds = new Rectangle(S(20), 0, Math.Max(S(40), _transportStateChip.Width - S(24)), sideBtnH);
            _lblTransportState.ForeColor = AeroTheme.TextSecondary;
            _lblTransportState.BackColor = Color.Transparent;
            _lblTransportState.Font = new Font("Segoe UI Semibold", 8.25f, FontStyle.Regular);
            _lblTransportState.TextAlign = ContentAlignment.MiddleLeft;
            _lblTransportState.AutoEllipsis = true;
            _transportStateChip.Controls.Add(_lblTransportState);

            // --- Quick Mood Presets Strip ---
            int presetY = S(305);
            _lblPresets = new Label();
            _lblPresets.Bounds = new Rectangle(padX, presetY, S(86), S(24));
            _lblPresets.ForeColor = AeroTheme.TextMuted;
            _lblPresets.BackColor = Color.Transparent;
            _lblPresets.Font = new Font("Segoe UI Semibold", 8.25f, FontStyle.Regular);
            _lblPresets.TextAlign = ContentAlignment.MiddleLeft;
            Controls.Add(_lblPresets);

            _presetButtons = new AeroPillButton[4];
            int presetsLeft = padX + S(88);
            int presetGap = S(6);
            int presetW = (contentW - S(88) - presetGap * 3) / 4;
            for (int i = 0; i < 4; i++)
            {
                int presetIdx = i;
                AeroPillButton pb = new AeroPillButton();
                pb.CompactMode = true;
                pb.Font = new Font("Segoe UI", 8f, FontStyle.Regular);
                pb.Bounds = new Rectangle(presetsLeft + i * (presetW + presetGap), presetY, presetW, S(24));
                pb.Click += delegate { ApplyMoodPreset(presetIdx); };
                _presetButtons[i] = pb;
                Controls.Add(pb);
            }

            // --- 3 Glass Navigation Tabs ---
            int tabY = S(338);
            int tabH = S(34);
            int tabGap = S(8);
            int tabW = (contentW - tabGap * 2) / 3;

            _tabVisuals = CreateTabButton(AeroGlyph.Visuals, new Rectangle(padX, tabY, tabW, tabH), 0);
            _tabAudio = CreateTabButton(AeroGlyph.Audio, new Rectangle(padX + tabW + tabGap, tabY, tabW, tabH), 1);
            _tabSystem = CreateTabButton(AeroGlyph.System, new Rectangle(padX + (tabW + tabGap) * 2, tabY, contentW - (tabW + tabGap) * 2, tabH), 2);
            Controls.Add(_tabVisuals);
            Controls.Add(_tabAudio);
            Controls.Add(_tabSystem);

            // --- Tab Content Glass Deck ---
            _tabDeck = new AeroGlassPanel();
            _tabDeck.Bounds = new Rectangle(padX, S(380), contentW, S(310));
            _tabDeck.CornerRadius = S(10);
            Controls.Add(_tabDeck);

            BuildVisualsPage();
            BuildAudioPage();
            BuildSystemPage();

            // --- Footer Buttons ---
            int footerH = S(44);
            int footerY = ClientSize.Height - footerH - 1;
            int fBtnH = S(28);
            int fBtnY = footerY + (footerH - fBtnH) / 2;

            _btnExit = new AeroPillButton();
            _btnExit.IsDanger = true;
            _btnExit.Glyph = AeroGlyph.Exit;
            _btnExit.Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Regular);
            _btnExit.Bounds = new Rectangle(ClientSize.Width - padX - S(94), fBtnY, S(94), fBtnH);
            _btnExit.Click += delegate
            {
                FlushPendingSave();
                _allowRealClose = true;
                _controller.RequestExit();
            };
            Controls.Add(_btnExit);

            _btnHideTray = new AeroPillButton();
            _btnHideTray.Glyph = AeroGlyph.Minimize;
            _btnHideTray.Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Regular);
            _btnHideTray.Bounds = new Rectangle(_btnExit.Left - S(8) - S(102), fBtnY, S(102), fBtnH);
            _btnHideTray.Click += delegate
            {
                FlushPendingSave();
                Hide();
            };
            Controls.Add(_btnHideTray);
        }

        private void OnPaintTransportStateChip(object sender, PaintEventArgs e)
        {
            Panel p = sender as Panel;
            if (p == null) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = AeroTheme.CreateRoundedRect(0.5f, 0.5f, p.Width - 1.5f, p.Height - 1.5f, S(14)))
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(10, 17, 30)))
            using (Pen border = new Pen(Color.FromArgb(40, 70, 110), 1f))
            {
                g.FillPath(bg, path);
                g.DrawPath(border, path);
            }

            int dotD = S(7);
            int dotY = (p.Height - dotD) / 2;
            using (SolidBrush halo = new SolidBrush(Color.FromArgb(72, _transportDotColor)))
            using (SolidBrush dot = new SolidBrush(_transportDotColor))
            {
                g.FillEllipse(halo, S(8) - 2, dotY - 2, dotD + 4, dotD + 4);
                g.FillEllipse(dot, S(8), dotY, dotD, dotD);
            }
        }

        private AeroPillButton CreateTabButton(AeroGlyph glyph, Rectangle bounds, int tabIndex)
        {
            AeroPillButton btn = new AeroPillButton();
            btn.IsTabStyle = true;
            btn.Glyph = glyph;
            btn.Bounds = bounds;
            btn.Font = new Font("Segoe UI Semibold", 9f, FontStyle.Regular);
            btn.Click += delegate { SelectTab(tabIndex); };
            return btn;
        }

        private void BuildVisualsPage()
        {
            _pageVisuals = CreateTabPage();
            int innerX = S(16);
            int colGap = S(18);
            int innerW = _pageVisuals.Width - innerX * 2;
            int colW = (innerW - colGap) / 2;
            int col2X = innerX + colW + colGap;

            // 3-column dropdown row: Style | Upscaling | Frame Pacing (weighted for zero RU/EN ellipsis)
            int ddGap = S(8);
            int styleW = S(138);
            int upscaleW = S(176);
            int pacingW = Math.Max(S(150), innerW - styleW - upscaleW - ddGap * 2);
            int upscaleX = innerX + styleW + ddGap;
            int pacingX = upscaleX + upscaleW + ddGap;
            _compactComboFont = new Font("Segoe UI", 8.5f, FontStyle.Regular);

            _lblStyle = CreateFieldLabel(innerX, S(12), styleW);
            _cmbStyle = new AeroComboBox();
            _cmbStyle.Font = _compactComboFont;
            _cmbStyle.Bounds = new Rectangle(innerX, S(32), styleW, S(28));
            _cmbStyle.DropDownWidth = Math.Max(styleW, S(164));
            _cmbStyle.SelectedIndexChanged += OnImmediateSettingChanged;

            _lblUpscale = CreateFieldLabel(upscaleX, S(12), upscaleW);
            _cmbUpscale = new AeroComboBox();
            _cmbUpscale.Font = _compactComboFont;
            _cmbUpscale.Bounds = new Rectangle(upscaleX, S(32), upscaleW, S(28));
            _cmbUpscale.DropDownWidth = Math.Max(upscaleW, S(204));
            _cmbUpscale.SelectedIndexChanged += OnImmediateSettingChanged;

            _lblPacing = CreateFieldLabel(pacingX, S(12), pacingW);
            _cmbPacing = new AeroComboBox();
            _cmbPacing.Font = _compactComboFont;
            _cmbPacing.Bounds = new Rectangle(pacingX, S(32), pacingW, S(28));
            _cmbPacing.DropDownWidth = Math.Max(pacingW, S(214));
            _cmbPacing.SelectedIndexChanged += OnImmediateSettingChanged;

            _pageVisuals.Controls.Add(_lblStyle);
            _pageVisuals.Controls.Add(_cmbStyle);
            _pageVisuals.Controls.Add(_lblUpscale);
            _pageVisuals.Controls.Add(_cmbUpscale);
            _pageVisuals.Controls.Add(_lblPacing);
            _pageVisuals.Controls.Add(_cmbPacing);

            int rowStart = S(82);
            int rowStep = S(72);
            int slH = S(52);

            _slRenderScale = CreateSlider(innerX, rowStart, colW, slH, 25, 100, 5, FormatPercent);
            _slSharpen = CreateSlider(col2X, rowStart, colW, slH, 0, 100, 1, FormatPercent);

            _slGlow = CreateSlider(innerX, rowStart + rowStep, colW, slH, 0, 100, 1, FormatPercent);
            _slBrightness = CreateSlider(col2X, rowStart + rowStep, colW, slH, 50, 180, 1, FormatPercent);

            _slContrast = CreateSlider(innerX, rowStart + rowStep * 2, colW, slH, 50, 180, 1, FormatPercent);
            _slSaturation = CreateSlider(col2X, rowStart + rowStep * 2, colW, slH, 0, 200, 1, FormatPercent);

            _pageVisuals.Controls.Add(_slRenderScale);
            _pageVisuals.Controls.Add(_slSharpen);
            _pageVisuals.Controls.Add(_slGlow);
            _pageVisuals.Controls.Add(_slBrightness);
            _pageVisuals.Controls.Add(_slContrast);
            _pageVisuals.Controls.Add(_slSaturation);

            _pageVisuals.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (Pen div = new Pen(Color.FromArgb(46, 86, 134), 1f))
                {
                    e.Graphics.DrawLine(div, innerX, S(71), innerX + innerW, S(71));
                }
            };

            _tabDeck.Controls.Add(_pageVisuals);
        }

        private void BuildAudioPage()
        {
            _pageAudio = CreateTabPage();
            int innerX = S(16);
            int colGap = S(18);
            int innerW = _pageAudio.Width - innerX * 2;
            int colW = (innerW - colGap) / 2;
            int col2X = innerX + colW + colGap;

            _lblOscMode = CreateFieldLabel(innerX, S(12), innerW);
            _cmbOscMode = new AeroComboBox();
            _cmbOscMode.Bounds = new Rectangle(innerX, S(32), innerW, S(28));
            _cmbOscMode.SelectedIndexChanged += OnImmediateSettingChanged;

            _pageAudio.Controls.Add(_lblOscMode);
            _pageAudio.Controls.Add(_cmbOscMode);

            int rowStart = S(82);
            int rowStep = S(72);
            int slH = S(52);

            _slAudioGain = CreateSlider(innerX, rowStart, colW, slH, 20, 400, 5, FormatPercent);
            _slSmoothing = CreateSlider(col2X, rowStart, colW, slH, 0, 95, 1, FormatPercent);

            _slOscSpeed = CreateSlider(innerX, rowStart + rowStep, colW, slH, 20, 300, 5, FormatPercent);
            _slOscEnergy = CreateSlider(col2X, rowStart + rowStep, colW, slH, 20, 150, 5, FormatPercent);

            _slSilenceTimeout = CreateSlider(innerX, rowStart + rowStep * 2, colW, slH, 5, 100, 1, FormatSecondsTenths);

            // Live Audio Signal Summary Mini-Card on bottom-right so Tab 1 feels balanced & informative
            _audioInfoCard = new AeroGlassPanel();
            _audioInfoCard.Bounds = new Rectangle(col2X, rowStart + rowStep * 2 + S(2), colW, S(50));
            _audioInfoCard.CornerRadius = S(8);
            _audioInfoCard.TopColor = Color.FromArgb(14, 24, 42);
            _audioInfoCard.BottomColor = Color.FromArgb(9, 15, 28);
            _audioInfoCard.SubtleSheen = false;

            _lblAudioSourceTitle = new Label();
            _lblAudioSourceTitle.Bounds = new Rectangle(S(10), S(6), colW - S(20), S(18));
            _lblAudioSourceTitle.ForeColor = AeroTheme.CyanGlow;
            _lblAudioSourceTitle.BackColor = Color.Transparent;
            _lblAudioSourceTitle.Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold);
            _lblAudioSourceTitle.UseMnemonic = false;
            _lblAudioSourceTitle.AutoEllipsis = true;

            _lblAudioSourceDesc = new Label();
            _lblAudioSourceDesc.Bounds = new Rectangle(S(10), S(24), colW - S(20), S(20));
            _lblAudioSourceDesc.ForeColor = AeroTheme.TextSecondary;
            _lblAudioSourceDesc.BackColor = Color.Transparent;
            _lblAudioSourceDesc.Font = new Font("Segoe UI", 8f, FontStyle.Regular);
            _lblAudioSourceDesc.UseMnemonic = false;
            _lblAudioSourceDesc.AutoEllipsis = true;

            _audioInfoCard.Controls.Add(_lblAudioSourceTitle);
            _audioInfoCard.Controls.Add(_lblAudioSourceDesc);

            _pageAudio.Controls.Add(_slAudioGain);
            _pageAudio.Controls.Add(_slSmoothing);
            _pageAudio.Controls.Add(_slOscSpeed);
            _pageAudio.Controls.Add(_slOscEnergy);
            _pageAudio.Controls.Add(_slSilenceTimeout);
            _pageAudio.Controls.Add(_audioInfoCard);

            _pageAudio.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (Pen div = new Pen(Color.FromArgb(46, 86, 134), 1f))
                {
                    e.Graphics.DrawLine(div, innerX, S(71), innerX + innerW, S(71));
                }
            };

            _tabDeck.Controls.Add(_pageAudio);
        }

        private void BuildSystemPage()
        {
            _pageSystem = CreateTabPage();
            int innerX = S(16);
            int innerW = _pageSystem.Width - innerX * 2;

            _lblSecSystem = new Label();
            _lblSecSystem.Bounds = new Rectangle(innerX, S(12), innerW, S(18));
            _lblSecSystem.ForeColor = AeroTheme.CyanGlow;
            _lblSecSystem.BackColor = Color.Transparent;
            _lblSecSystem.Font = new Font("Segoe UI Semibold", 8.25f, FontStyle.Bold);
            _lblSecSystem.UseMnemonic = false;
            _pageSystem.Controls.Add(_lblSecSystem);

            _tglAutoPause = new AeroToggle();
            _tglAutoPause.Bounds = new Rectangle(innerX, S(34), innerW, S(28));
            _tglAutoPause.CheckedChanged += OnImmediateSettingChanged;
            _pageSystem.Controls.Add(_tglAutoPause);

            _tglAutostart = new AeroToggle();
            _tglAutostart.Bounds = new Rectangle(innerX, S(66), innerW, S(28));
            _tglAutostart.CheckedChanged += OnAutostartCheckedChanged;
            _pageSystem.Controls.Add(_tglAutostart);

            _tglStartMinimized = new AeroToggle();
            _tglStartMinimized.Bounds = new Rectangle(innerX, S(98), innerW, S(28));
            _tglStartMinimized.CheckedChanged += OnImmediateSettingChanged;
            _pageSystem.Controls.Add(_tglStartMinimized);

            // Nostalgic WMP Alchemy Tribute & yar_ep About Glass Card
            _aboutCard = new AeroGlassPanel();
            _aboutCard.Bounds = new Rectangle(innerX, S(132), innerW, S(164));
            _aboutCard.CornerRadius = S(10);
            _aboutCard.TopColor = Color.FromArgb(20, 36, 62);
            _aboutCard.BottomColor = Color.FromArgb(10, 17, 32);
            _aboutCard.Paint += delegate(object sender, PaintEventArgs e)
            {
                AeroTheme.PaintAlchemyOrbEmblem(e.Graphics, S(14), S(16), S(38));
                using (Pen sep = new Pen(Color.FromArgb(44, 80, 126), 1f))
                {
                    e.Graphics.DrawLine(sep, S(14), S(117), _aboutCard.Width - S(14), S(117));
                }
            };

            _lblAboutTitle = new Label();
            _lblAboutTitle.Bounds = new Rectangle(S(62), S(11), innerW - S(76), S(20));
            _lblAboutTitle.ForeColor = AeroTheme.GoldAccent;
            _lblAboutTitle.BackColor = Color.Transparent;
            _lblAboutTitle.Font = new Font("Segoe UI Semibold", 9.75f, FontStyle.Bold);
            _lblAboutTitle.UseMnemonic = false;
            _lblAboutTitle.AutoEllipsis = true;

            _lblAboutDesc = new Label();
            _lblAboutDesc.Bounds = new Rectangle(S(62), S(33), innerW - S(76), S(45));
            _lblAboutDesc.ForeColor = AeroTheme.TextPrimary;
            _lblAboutDesc.BackColor = Color.Transparent;
            _lblAboutDesc.Font = new Font("Segoe UI", 8.25f, FontStyle.Regular);
            _lblAboutDesc.UseMnemonic = false;

            _lblAboutCredits = new Label();
            _lblAboutCredits.Bounds = new Rectangle(S(14), S(82), innerW - S(28), S(32));
            _lblAboutCredits.ForeColor = AeroTheme.TextSecondary;
            _lblAboutCredits.BackColor = Color.Transparent;
            _lblAboutCredits.Font = new Font("Segoe UI", 7.75f, FontStyle.Regular);
            _lblAboutCredits.UseMnemonic = false;

            _btnOpenDataFolder = new AeroPillButton();
            _btnOpenDataFolder.Glyph = AeroGlyph.Folder;
            _btnOpenDataFolder.Font = new Font("Segoe UI Semibold", 8.25f, FontStyle.Regular);
            _btnOpenDataFolder.Bounds = new Rectangle(S(14), S(126), S(214), S(28));
            _btnOpenDataFolder.Click += delegate { TrayController.OpenSettingsFolder(); };

            _aboutCard.Controls.Add(_lblAboutTitle);
            _aboutCard.Controls.Add(_lblAboutDesc);
            _aboutCard.Controls.Add(_lblAboutCredits);
            _aboutCard.Controls.Add(_btnOpenDataFolder);

            _pageSystem.Controls.Add(_aboutCard);
            _tabDeck.Controls.Add(_pageSystem);
        }

        private Panel CreateTabPage()
        {
            Panel p = new Panel();
            p.Bounds = new Rectangle(1, 1, _tabDeck.Width - 2, _tabDeck.Height - 2);
            p.BackColor = Color.Transparent;
            p.Visible = false;
            return p;
        }

        private Label CreateFieldLabel(int x, int y, int width)
        {
            Label lbl = new Label();
            lbl.Bounds = new Rectangle(x, y, width, S(18));
            lbl.ForeColor = AeroTheme.TextSecondary;
            lbl.BackColor = Color.Transparent;
            lbl.Font = new Font("Segoe UI", 8.5f, FontStyle.Regular);
            lbl.UseMnemonic = false;
            lbl.AutoEllipsis = true;
            return lbl;
        }

        private AeroSlider CreateSlider(int x, int y, int width, int height, int min, int max, int step, Func<int, string> formatter)
        {
            AeroSlider sl = new AeroSlider(string.Empty, min, max, step, formatter);
            sl.Bounds = new Rectangle(x, y, width, height);
            sl.ValueChanged += OnSliderSettingChanged;
            return sl;
        }

        private void ApplyLocalization()
        {
            bool prevSuppress = _suppressEvents;
            _suppressEvents = true;
            try
            {
                Text = L10n.T(_lang, "app.tray_tooltip");

                // Tooltips
                _toolTip.SetToolTip(_langToggle, L10n.T(_lang, "btn.lang_tip"));
                _toolTip.SetToolTip(_btnMinTray, L10n.T(_lang, "btn.minimize_tray_tip"));
                _toolTip.SetToolTip(_btnCloseTray, L10n.T(_lang, "btn.close_tray_tip"));
                _toolTip.SetToolTip(_btnPlayPause, L10n.T(_lang, "btn.play_pause_tip"));
                _toolTip.SetToolTip(_btnNextEffect, L10n.T(_lang, "btn.next_effect_tip"));
                _toolTip.SetToolTip(_btnPopOut, L10n.T(_lang, "btn.preview_window_tip"));
                _toolTip.SetToolTip(_btnReset, L10n.T(_lang, "btn.reset_tip"));

                // Transport buttons
                _btnNextEffect.Text = L10n.T(_lang, "btn.next_effect");
                _btnPopOut.Text = L10n.T(_lang, "btn.preview_window");
                _btnReset.Text = L10n.T(_lang, "btn.reset");

                // Presets
                _lblPresets.Text = L10n.T(_lang, "presets.label") + ":";
                _presetButtons[0].Text = L10n.T(_lang, "preset.classic");
                _presetButtons[1].Text = L10n.T(_lang, "preset.neon");
                _presetButtons[2].Text = L10n.T(_lang, "preset.chill");
                _presetButtons[3].Text = L10n.T(_lang, "preset.pulse");

                // Tabs
                _tabVisuals.Text = L10n.T(_lang, "tab.visuals");
                _tabAudio.Text = L10n.T(_lang, "tab.audio");
                _tabSystem.Text = L10n.T(_lang, "tab.system");

                // Tab 0: Visuals
                _lblStyle.Text = L10n.T(_lang, "lbl.alchemy_style");
                _lblUpscale.Text = L10n.T(_lang, "lbl.upscale_mode");
                _lblPacing.Text = L10n.T(_lang, "lbl.frame_pacing");

                int styleIdx = _cmbStyle.SelectedIndex >= 0 ? _cmbStyle.SelectedIndex : 0;
                _cmbStyle.Items.Clear();
                _cmbStyle.Items.Add(L10n.StyleName(_lang, AlchemyStyle.ClassicWmp));
                _cmbStyle.Items.Add(L10n.StyleName(_lang, AlchemyStyle.PsychedelicFlow));
                _cmbStyle.Items.Add(L10n.StyleName(_lang, AlchemyStyle.DeepTrance));
                SelectComboIndex(_cmbStyle, styleIdx);

                int upIdx = _cmbUpscale.SelectedIndex >= 0 ? _cmbUpscale.SelectedIndex : 3;
                _cmbUpscale.Items.Clear();
                _cmbUpscale.Items.Add(L10n.UpscaleName(_lang, UpscaleMode.Nearest));
                _cmbUpscale.Items.Add(L10n.UpscaleName(_lang, UpscaleMode.Bilinear));
                _cmbUpscale.Items.Add(L10n.UpscaleName(_lang, UpscaleMode.Bicubic));
                _cmbUpscale.Items.Add(L10n.UpscaleName(_lang, UpscaleMode.BicubicSharpen));
                SelectComboIndex(_cmbUpscale, upIdx);

                int hz = _controller.MonitorRefreshHz;
                int paceIdx = _cmbPacing.SelectedIndex >= 0 ? _cmbPacing.SelectedIndex : 0;
                _cmbPacing.Items.Clear();
                _cmbPacing.Items.Add(L10n.PacingName(_lang, FramePacingMode.VSync, hz));
                _cmbPacing.Items.Add(L10n.PacingName(_lang, FramePacingMode.VSyncHalf, hz));
                _cmbPacing.Items.Add(L10n.PacingName(_lang, FramePacingMode.Fixed60, hz));
                _cmbPacing.Items.Add(L10n.PacingName(_lang, FramePacingMode.Fixed30, hz));
                _cmbPacing.Items.Add(L10n.PacingName(_lang, FramePacingMode.Fixed15, hz));
                SelectComboIndex(_cmbPacing, paceIdx);

                _slRenderScale.Caption = L10n.T(_lang, "lbl.render_scale");
                _slSharpen.Caption = L10n.T(_lang, "lbl.sharpen");
                _slGlow.Caption = L10n.T(_lang, "lbl.glow");
                _slBrightness.Caption = L10n.T(_lang, "lbl.brightness");
                _slContrast.Caption = L10n.T(_lang, "lbl.contrast");
                _slSaturation.Caption = L10n.T(_lang, "lbl.saturation");

                // Tab 1: Audio & Flow
                _lblOscMode.Text = L10n.T(_lang, "lbl.osc_mode");
                int oscIdx = _cmbOscMode.SelectedIndex >= 0 ? _cmbOscMode.SelectedIndex : 0;
                _cmbOscMode.Items.Clear();
                _cmbOscMode.Items.Add(L10n.OscName(_lang, OscillationMode.Auto));
                _cmbOscMode.Items.Add(L10n.OscName(_lang, OscillationMode.SystemOnly));
                _cmbOscMode.Items.Add(L10n.OscName(_lang, OscillationMode.AmbientChill));
                _cmbOscMode.Items.Add(L10n.OscName(_lang, OscillationMode.SynthPulse));
                _cmbOscMode.Items.Add(L10n.OscName(_lang, OscillationMode.ElectricStorm));
                _cmbOscMode.Items.Add(L10n.OscName(_lang, OscillationMode.HarmonicLissajous));
                SelectComboIndex(_cmbOscMode, oscIdx);

                _slAudioGain.Caption = L10n.T(_lang, "lbl.audio_gain");
                _slSmoothing.Caption = L10n.T(_lang, "lbl.smoothing");
                _slOscSpeed.Caption = L10n.T(_lang, "lbl.osc_speed");
                _slOscEnergy.Caption = L10n.T(_lang, "lbl.osc_energy");
                _slSilenceTimeout.Caption = L10n.T(_lang, "lbl.silence_timeout");
                _slSilenceTimeout.Invalidate();

                // Tab 2: System & About
                _lblSecSystem.Text = L10n.T(_lang, "sec.system").ToUpper(L10n.IsRu(_lang) ? CultureInfo.GetCultureInfo("ru-RU") : CultureInfo.InvariantCulture);
                _tglAutoPause.Text = L10n.T(_lang, "chk.autopause");
                _tglAutostart.Text = L10n.T(_lang, "chk.autostart");
                _tglStartMinimized.Text = L10n.T(_lang, "chk.start_minimized");

                _lblAboutTitle.Text = L10n.T(_lang, "about.title");
                _lblAboutDesc.Text = L10n.T(_lang, "about.desc");
                _lblAboutCredits.Text = L10n.T(_lang, "about.credits");
                _btnOpenDataFolder.Text = L10n.T(_lang, "btn.open_data_folder");

                // Footer
                _btnHideTray.Text = L10n.T(_lang, "btn.hide_tray");
                _btnExit.Text = L10n.T(_lang, "btn.exit");
            }
            finally
            {
                _suppressEvents = prevSuppress;
            }
        }

        public void SyncFromController()
        {
            AppSettings s = _controller.CurrentSettings;
            if (s == null) s = new AppSettings();

            string newLang = AppSettings.NormalizeLanguage(s.Language);
            bool langDiff = !string.Equals(_lang, newLang, StringComparison.OrdinalIgnoreCase);
            _lang = newLang;

            _suppressEvents = true;
            try
            {
                _langToggle.IsRu = L10n.IsRu(_lang);
                if (langDiff)
                {
                    ApplyLocalization();
                }

                SelectComboIndex(_cmbStyle, (int)s.AlchemyStyle);
                SelectComboIndex(_cmbUpscale, (int)s.UpscaleMode);
                SelectComboIndex(_cmbPacing, (int)s.FramePacing);
                SelectComboIndex(_cmbOscMode, (int)s.OscillationMode);

                _slRenderScale.SetValueSilent(s.RenderScalePercent);
                _slSharpen.SetValueSilent((int)Math.Round(s.SharpenStrength * 100f));
                _slGlow.SetValueSilent((int)Math.Round(s.GlowStrength * 100f));
                _slBrightness.SetValueSilent((int)Math.Round(s.Brightness * 100f));
                _slContrast.SetValueSilent((int)Math.Round(s.Contrast * 100f));
                _slSaturation.SetValueSilent((int)Math.Round(s.Saturation * 100f));

                _slAudioGain.SetValueSilent((int)Math.Round(s.AudioGain * 100f));
                _slSmoothing.SetValueSilent((int)Math.Round(s.Smoothing * 100f));
                _slOscSpeed.SetValueSilent((int)Math.Round(s.OscSpeed * 100f));
                _slOscEnergy.SetValueSilent((int)Math.Round(s.OscEnergy * 100f));
                _slSilenceTimeout.SetValueSilent((int)Math.Round(s.SilenceTimeoutSec * 10f));

                _tglAutoPause.SetCheckedSilent(s.AutoPauseFullscreen);
                _tglStartMinimized.SetCheckedSilent(s.StartMinimized);

                UpdateConditionalHighlights(s);
                SetActivePresetHighlight(DetectMatchingPreset(s));
            }
            finally
            {
                _suppressEvents = false;
            }

            SyncAutostartCheckbox();
            RefreshLiveStatus();
        }

        public void SyncAutostartCheckbox()
        {
            bool prev = _suppressEvents;
            _suppressEvents = true;
            try
            {
                _tglAutostart.SetCheckedSilent(_controller.IsAutostartEnabled());
            }
            catch
            {
            }
            finally
            {
                _suppressEvents = prev;
            }
        }

        public void RefreshLiveStatus()
        {
            if (IsDisposed)
                return;

            try
            {
                bool paused = _controller.IsPaused;
                bool liveAudio = _controller.IsLiveAudioActive;
                bool attached = _controller.IsWallpaperAttached;
                int hz = _controller.MonitorRefreshHz;
                string presenterRaw = _controller.ActivePresenterInfo ?? string.Empty;
                AppSettings s = _controller.CurrentSettings ?? new AppSettings();

                // Center Play/Pause WMP orb state
                _btnPlayPause.Glyph = paused ? AeroGlyph.Play : AeroGlyph.Pause;
                _btnPlayPause.IsActiveTint = paused;
                _btnPlayPause.Invalidate();

                // Transport state chip
                if (paused)
                {
                    _lblTransportState.Text = L10n.T(_lang, "status.paused");
                    _transportDotColor = AeroTheme.AmberGlow;
                }
                else if (attached)
                {
                    _lblTransportState.Text = L10n.T(_lang, "status.wallpaper_active");
                    _transportDotColor = AeroTheme.EmeraldGlow;
                }
                else
                {
                    _lblTransportState.Text = L10n.T(_lang, "status.preview_mode");
                    _transportDotColor = AeroTheme.CyanGlow;
                }
                _transportStateChip.Invalidate();

                // Mini-viewport corner badge + active preset badge + HUD telemetry
                _miniViewport.IsPausedBadge = paused;
                _miniViewport.BadgeText = paused ? L10n.T(_lang, "preview.paused") : L10n.T(_lang, "preview.live");

                string effectName = _controller.CurrentEffectName;
                _miniViewport.EffectNameText = !string.IsNullOrEmpty(effectName)
                    ? string.Format(CultureInfo.InvariantCulture, "{0}: {1}", L10n.T(_lang, "hud.effect"), effectName)
                    : string.Empty;

                string rendererShort = presenterRaw.IndexOf("GDI", StringComparison.OrdinalIgnoreCase) >= 0 && presenterRaw.IndexOf("D3D", StringComparison.OrdinalIgnoreCase) < 0
                    ? L10n.T(_lang, "status.renderer_gdi")
                    : L10n.T(_lang, "status.renderer_dcomp");
                string pacingShort = L10n.PacingShortName(_lang, s.FramePacing, hz);
                _miniViewport.HudLeftText = string.Format(CultureInfo.InvariantCulture, "{0}  •  {1}", rendererShort, pacingShort);

                string audioText;
                Color audioDot;
                if (paused)
                {
                    audioText = L10n.T(_lang, "status.paused");
                    audioDot = AeroTheme.AmberGlow;
                }
                else if (liveAudio)
                {
                    audioText = L10n.T(_lang, "status.audio_live");
                    audioDot = AeroTheme.EmeraldGlow;
                }
                else
                {
                    audioText = L10n.T(_lang, "status.audio_gen");
                    audioDot = AeroTheme.CyanGlow;
                }

                _miniViewport.HudRightText = audioText;
                _miniViewport.HudRightDotColor = audioDot;
                _miniViewport.Invalidate();

                // Tab 1 bottom-right live audio readout card
                _lblAudioSourceTitle.Text = audioText;
                _lblAudioSourceTitle.ForeColor = audioDot;
                _lblAudioSourceDesc.Text = L10n.OscName(_lang, s.OscillationMode);
            }
            catch
            {
            }
        }

        private void ApplyMoodPreset(int index)
        {
            AppSettings s = ReadSettingsFromUi();
            switch (index)
            {
                case 0: // Classic WMP
                    s.AlchemyStyle = AlchemyStyle.ClassicWmp;
                    s.UpscaleMode = UpscaleMode.Bicubic;
                    s.RenderScalePercent = 75;
                    s.SharpenStrength = 0.30f;
                    s.GlowStrength = 0.22f;
                    s.Brightness = 1.00f;
                    s.Contrast = 1.05f;
                    s.Saturation = 1.05f;
                    s.OscillationMode = OscillationMode.Auto;
                    s.Smoothing = 0.60f;
                    s.OscSpeed = 1.00f;
                    s.OscEnergy = 0.80f;
                    break;
                case 1: // Neon Crisp
                    s.AlchemyStyle = AlchemyStyle.PsychedelicFlow;
                    s.UpscaleMode = UpscaleMode.BicubicSharpen;
                    s.RenderScalePercent = 85;
                    s.SharpenStrength = 0.78f;
                    s.GlowStrength = 0.45f;
                    s.Brightness = 1.06f;
                    s.Contrast = 1.18f;
                    s.Saturation = 1.42f;
                    s.OscillationMode = OscillationMode.Auto;
                    s.OscSpeed = 1.15f;
                    s.OscEnergy = 0.95f;
                    break;
                case 2: // Midnight Chill
                    s.AlchemyStyle = AlchemyStyle.DeepTrance;
                    s.UpscaleMode = UpscaleMode.Bicubic;
                    s.RenderScalePercent = 75;
                    s.SharpenStrength = 0.25f;
                    s.GlowStrength = 0.38f;
                    s.Brightness = 0.92f;
                    s.Contrast = 1.04f;
                    s.Saturation = 1.08f;
                    s.OscillationMode = OscillationMode.AmbientChill;
                    s.Smoothing = 0.78f;
                    s.OscSpeed = 0.65f;
                    s.OscEnergy = 0.60f;
                    break;
                case 3: // Electric Pulse
                    s.AlchemyStyle = AlchemyStyle.PsychedelicFlow;
                    s.UpscaleMode = UpscaleMode.BicubicSharpen;
                    s.RenderScalePercent = 80;
                    s.SharpenStrength = 0.65f;
                    s.GlowStrength = 0.55f;
                    s.Brightness = 1.05f;
                    s.Contrast = 1.16f;
                    s.Saturation = 1.32f;
                    s.OscillationMode = OscillationMode.SynthPulse;
                    s.Smoothing = 0.45f;
                    s.OscSpeed = 1.45f;
                    s.OscEnergy = 1.25f;
                    break;
            }

            s.Clamp();
            SetActivePresetHighlight(index);
            _hasPendingSave = false;
            _saveDebounceTimer.Stop();
            _controller.ApplySettings(s, true);
            SyncFromController();
        }

        private static bool Near(float a, float b)
        {
            return Math.Abs(a - b) <= 0.015f;
        }

        private static int DetectMatchingPreset(AppSettings s)
        {
            if (s == null) return -1;

            if (s.AlchemyStyle == AlchemyStyle.ClassicWmp
                && s.UpscaleMode == UpscaleMode.Bicubic
                && s.RenderScalePercent == 75
                && Near(s.SharpenStrength, 0.30f)
                && Near(s.GlowStrength, 0.22f)
                && Near(s.Brightness, 1.00f)
                && Near(s.Contrast, 1.05f)
                && Near(s.Saturation, 1.05f)
                && s.OscillationMode == OscillationMode.Auto
                && Near(s.Smoothing, 0.60f)
                && Near(s.OscSpeed, 1.00f)
                && Near(s.OscEnergy, 0.80f))
            {
                return 0;
            }

            if (s.AlchemyStyle == AlchemyStyle.PsychedelicFlow
                && s.UpscaleMode == UpscaleMode.BicubicSharpen
                && s.RenderScalePercent == 85
                && Near(s.SharpenStrength, 0.78f)
                && Near(s.GlowStrength, 0.45f)
                && Near(s.Brightness, 1.06f)
                && Near(s.Contrast, 1.18f)
                && Near(s.Saturation, 1.42f)
                && s.OscillationMode == OscillationMode.Auto
                && Near(s.OscSpeed, 1.15f)
                && Near(s.OscEnergy, 0.95f))
            {
                return 1;
            }

            if (s.AlchemyStyle == AlchemyStyle.DeepTrance
                && s.UpscaleMode == UpscaleMode.Bicubic
                && s.RenderScalePercent == 75
                && Near(s.SharpenStrength, 0.25f)
                && Near(s.GlowStrength, 0.38f)
                && Near(s.Brightness, 0.92f)
                && Near(s.Contrast, 1.04f)
                && Near(s.Saturation, 1.08f)
                && s.OscillationMode == OscillationMode.AmbientChill
                && Near(s.Smoothing, 0.78f)
                && Near(s.OscSpeed, 0.65f)
                && Near(s.OscEnergy, 0.60f))
            {
                return 2;
            }

            if (s.AlchemyStyle == AlchemyStyle.PsychedelicFlow
                && s.UpscaleMode == UpscaleMode.BicubicSharpen
                && s.RenderScalePercent == 80
                && Near(s.SharpenStrength, 0.65f)
                && Near(s.GlowStrength, 0.55f)
                && Near(s.Brightness, 1.05f)
                && Near(s.Contrast, 1.16f)
                && Near(s.Saturation, 1.32f)
                && s.OscillationMode == OscillationMode.SynthPulse
                && Near(s.Smoothing, 0.45f)
                && Near(s.OscSpeed, 1.45f)
                && Near(s.OscEnergy, 1.25f))
            {
                return 3;
            }

            return -1;
        }

        private void SetActivePresetHighlight(int index)
        {
            _activePresetIndex = index;
            for (int i = 0; i < _presetButtons.Length; i++)
            {
                _presetButtons[i].Selected = (i == index);
            }
        }

        private void OnImmediateSettingChanged(object sender, EventArgs e)
        {
            if (_suppressEvents) return;

            AppSettings updated = ReadSettingsFromUi();
            SetActivePresetHighlight(DetectMatchingPreset(updated));
            UpdateConditionalHighlights(updated);
            _hasPendingSave = false;
            _saveDebounceTimer.Stop();
            _controller.ApplySettings(updated, true);
            RefreshLiveStatus();
        }

        private void OnSliderSettingChanged(object sender, EventArgs e)
        {
            if (_suppressEvents) return;

            AppSettings updated = ReadSettingsFromUi();
            int match = DetectMatchingPreset(updated);
            if (_activePresetIndex != match) SetActivePresetHighlight(match);
            _controller.ApplySettings(updated, false);

            _hasPendingSave = true;
            _saveDebounceTimer.Stop();
            _saveDebounceTimer.Start();
        }

        private void OnSaveDebounceTick(object sender, EventArgs e)
        {
            FlushPendingSave();
        }

        private void FlushPendingSave()
        {
            if (_saveDebounceTimer != null)
            {
                _saveDebounceTimer.Stop();
            }
            if (_hasPendingSave)
            {
                _hasPendingSave = false;
                try
                {
                    AppSettings updated = ReadSettingsFromUi();
                    _controller.ApplySettings(updated, true);
                }
                catch
                {
                }
            }
        }

        private void OnAutostartCheckedChanged(object sender, EventArgs e)
        {
            if (_suppressEvents) return;
            try
            {
                _controller.SetAutostartEnabled(_tglAutostart.Checked);
            }
            catch
            {
            }
            SyncAutostartCheckbox();
        }

        private void OnResetDefaultsClick(object sender, EventArgs e)
        {
            AppSettings defaults = _controller.CurrentSettings != null
                ? _controller.CurrentSettings.Clone()
                : new AppSettings();
            defaults.ResetDefaults(); // Preserves Language per Settings.cs
            SetActivePresetHighlight(-1);

            _hasPendingSave = false;
            _saveDebounceTimer.Stop();
            _controller.ApplySettings(defaults, true);
            SyncFromController();
        }

        private AppSettings ReadSettingsFromUi()
        {
            AppSettings baseSettings = _controller.CurrentSettings;
            AppSettings s = baseSettings != null ? baseSettings.Clone() : new AppSettings();
            s.Language = _lang;

            if (_cmbStyle.SelectedIndex >= 0)
                s.AlchemyStyle = (AlchemyStyle)_cmbStyle.SelectedIndex;
            if (_cmbUpscale.SelectedIndex >= 0)
                s.UpscaleMode = (UpscaleMode)_cmbUpscale.SelectedIndex;
            if (_cmbPacing.SelectedIndex >= 0)
                s.FramePacing = (FramePacingMode)_cmbPacing.SelectedIndex;
            if (_cmbOscMode.SelectedIndex >= 0)
                s.OscillationMode = (OscillationMode)_cmbOscMode.SelectedIndex;

            s.RenderScalePercent = _slRenderScale.Value;
            s.SharpenStrength = _slSharpen.Value / 100f;
            s.GlowStrength = _slGlow.Value / 100f;
            s.Brightness = _slBrightness.Value / 100f;
            s.Contrast = _slContrast.Value / 100f;
            s.Saturation = _slSaturation.Value / 100f;

            s.AudioGain = _slAudioGain.Value / 100f;
            s.Smoothing = _slSmoothing.Value / 100f;
            s.OscSpeed = _slOscSpeed.Value / 100f;
            s.OscEnergy = _slOscEnergy.Value / 100f;
            s.SilenceTimeoutSec = _slSilenceTimeout.Value / 10f;

            s.AutoPauseFullscreen = _tglAutoPause.Checked;
            s.StartMinimized = _tglStartMinimized.Checked;
            s.Clamp();
            return s;
        }

        private void UpdateConditionalHighlights(AppSettings s)
        {
            _slSharpen.Muted = (s.UpscaleMode != UpscaleMode.BicubicSharpen);
            _slSilenceTimeout.Muted = (s.OscillationMode != OscillationMode.Auto);
        }

        private static void SelectComboIndex(ComboBox cb, int index)
        {
            if (cb.Items.Count == 0) return;
            if (index < 0) index = 0;
            if (index >= cb.Items.Count) index = cb.Items.Count - 1;
            cb.SelectedIndex = index;
        }

        private string FormatPercent(int value)
        {
            return value.ToString(CultureInfo.InvariantCulture) + L10n.T(_lang, "unit.percent");
        }

        private string FormatSecondsTenths(int tenths)
        {
            CultureInfo ci = L10n.IsRu(_lang) ? CultureInfo.GetCultureInfo("ru-RU") : CultureInfo.InvariantCulture;
            return (tenths / 10.0).ToString("0.0", ci) + " " + L10n.T(_lang, "unit.sec");
        }

        private int S(int px)
        {
            return (int)Math.Round(px * _dpiScale);
        }

        private static float DetectDpiScale(Control control)
        {
            try
            {
                float scale;
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    scale = g.DpiX / 96f;
                }
                if (scale < 1.0f) scale = 1.0f;
                if (scale > 2.5f) scale = 2.5f;

                // Clamp against working area so the entire 584x746 deck (incl. footer) always fits at 125-175% DPI
                Rectangle wa = Screen.FromControl(control).WorkingArea;
                if (wa.Width > 200 && wa.Height > 200)
                {
                    float maxScaleH = (wa.Height - 24f) / 746f;
                    float maxScaleW = (wa.Width - 24f) / 584f;
                    float maxFit = Math.Min(maxScaleH, maxScaleW);
                    if (scale > maxFit) scale = maxFit;
                }
                if (scale < 0.75f) scale = 0.75f;
                return scale;
            }
            catch
            {
                return 1.0f;
            }
        }

        private void ApplyAeroCursors(Control parent)
        {
            if (_aeroCursors == null || parent == null)
                return;

            for (int i = 0; i < parent.Controls.Count; i++)
            {
                Control child = parent.Controls[i];
                if (child is AeroOrbButton
                    || child is AeroPillButton
                    || child is AeroLangToggle
                    || child is AeroSlider
                    || child is AeroToggle
                    || child is AeroComboBox)
                {
                    child.Cursor = _aeroCursors.Hand;
                }
                else
                {
                    child.Cursor = _aeroCursors.Arrow;
                }

                if (child.HasChildren)
                {
                    ApplyAeroCursors(child);
                }
            }
        }

        private static void ResetCursorsToDefault(Control parent)
        {
            if (parent == null)
                return;

            try
            {
                parent.Cursor = Cursors.Default;
                for (int i = 0; i < parent.Controls.Count; i++)
                {
                    ResetCursorsToDefault(parent.Controls[i]);
                }
            }
            catch
            {
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ResetCursorsToDefault(this);
                if (_aeroCursors != null)
                {
                    _aeroCursors.Dispose();
                }
                if (_previewTimer != null)
                {
                    _previewTimer.Stop();
                    _previewTimer.Dispose();
                }
                if (_statusTimer != null)
                {
                    _statusTimer.Stop();
                    _statusTimer.Dispose();
                }
                if (_saveDebounceTimer != null)
                {
                    _saveDebounceTimer.Stop();
                    _saveDebounceTimer.Dispose();
                }
                if (_toolTip != null)
                {
                    _toolTip.Dispose();
                }
                if (_compactComboFont != null)
                {
                    _compactComboFont.Dispose();
                    _compactComboFont = null;
                }
                if (_ownsIcon && Icon != null)
                {
                    Icon.Dispose();
                }
            }
            base.Dispose(disposing);
        }
    }
}
