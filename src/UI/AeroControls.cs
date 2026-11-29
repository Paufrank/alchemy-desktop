using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AlchemyWallpaper.UI
{
    internal static class AeroTheme
    {
        public static readonly Color CanvasTop = Color.FromArgb(14, 24, 42);
        public static readonly Color CanvasMid = Color.FromArgb(8, 13, 24);
        public static readonly Color CanvasBottom = Color.FromArgb(5, 8, 15);

        public static readonly Color HeaderTop = Color.FromArgb(26, 46, 78);
        public static readonly Color HeaderMid = Color.FromArgb(14, 25, 44);
        public static readonly Color HeaderBottom = Color.FromArgb(10, 17, 31);

        public static readonly Color CardTop = Color.FromArgb(18, 29, 49);
        public static readonly Color CardBottom = Color.FromArgb(11, 18, 32);
        public static readonly Color CardBorder = Color.FromArgb(46, 82, 128);
        public static readonly Color CardSpecular = Color.FromArgb(54, 170, 224, 255);

        public static readonly Color RecessedBg = Color.FromArgb(8, 13, 23);
        public static readonly Color RecessedBorder = Color.FromArgb(36, 62, 98);

        public static readonly Color SapphireDeep = Color.FromArgb(14, 72, 148);
        public static readonly Color SapphireBright = Color.FromArgb(34, 142, 234);
        public static readonly Color CyanGlow = Color.FromArgb(82, 222, 255);
        public static readonly Color EmeraldGlow = Color.FromArgb(58, 232, 160);
        public static readonly Color AmberGlow = Color.FromArgb(255, 186, 78);
        public static readonly Color GoldAccent = Color.FromArgb(248, 208, 118);
        public static readonly Color DangerRose = Color.FromArgb(236, 98, 118);

        public static readonly Color TextPrimary = Color.FromArgb(240, 246, 255);
        public static readonly Color TextSecondary = Color.FromArgb(164, 190, 222);
        public static readonly Color TextMuted = Color.FromArgb(110, 136, 170);

        public static GraphicsPath CreateRoundedRect(float x, float y, float w, float h, float r)
        {
            GraphicsPath path = new GraphicsPath();
            if (w <= 0f || h <= 0f)
            {
                path.AddRectangle(new RectangleF(x, y, Math.Max(1f, w), Math.Max(1f, h)));
                return path;
            }
            float maxR = Math.Min(w, h) * 0.5f;
            if (r > maxR) r = maxR;
            if (r < 0.5f)
            {
                path.AddRectangle(new RectangleF(x, y, w, h));
                return path;
            }
            float d = r * 2f;
            path.AddArc(x, y, d, d, 180f, 90f);
            path.AddArc(x + w - d, y, d, d, 270f, 90f);
            path.AddArc(x + w - d, y + h - d, d, d, 0f, 90f);
            path.AddArc(x, y + h - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        public static void PaintAlchemyOrbEmblem(Graphics g, float x, float y, float size)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF outer = new RectangleF(x, y, size, size);

            using (GraphicsPath orbPath = new GraphicsPath())
            {
                orbPath.AddEllipse(outer);
                using (PathGradientBrush pgb = new PathGradientBrush(orbPath))
                {
                    pgb.CenterPoint = new PointF(x + size * 0.42f, y + size * 0.36f);
                    pgb.CenterColor = Color.FromArgb(255, 42, 138, 224);
                    pgb.SurroundColors = new Color[] { Color.FromArgb(255, 9, 22, 46) };
                    g.FillEllipse(pgb, outer);
                }
            }

            // Inner glowing rings
            float pad1 = size * 0.14f;
            float pad2 = size * 0.25f;
            using (Pen cyanRing = new Pen(Color.FromArgb(235, 92, 228, 255), Math.Max(1.3f, size * 0.075f)))
            using (Pen goldRing = new Pen(Color.FromArgb(225, 255, 184, 96), Math.Max(1.2f, size * 0.068f)))
            {
                g.DrawEllipse(cyanRing, x + pad1, y + pad2, size - pad1 * 2f, size - pad2 * 2f);
                g.DrawEllipse(goldRing, x + pad2, y + pad1, size - pad2 * 2f, size - pad1 * 2f);
            }

            // Luminous plasma core
            float coreSize = size * 0.24f;
            using (SolidBrush coreGlow = new SolidBrush(Color.FromArgb(110, 120, 236, 255)))
            using (SolidBrush core = new SolidBrush(Color.FromArgb(255, 255, 248, 210)))
            {
                g.FillEllipse(coreGlow, x + (size - coreSize * 1.9f) * 0.5f, y + (size - coreSize * 1.9f) * 0.5f, coreSize * 1.9f, coreSize * 1.9f);
                g.FillEllipse(core, x + (size - coreSize) * 0.5f, y + (size - coreSize) * 0.5f, coreSize, coreSize);
            }

            // Upper Frutiger Aero crescent specular gloss
            RectangleF glossRect = new RectangleF(x + size * 0.14f, y + size * 0.06f, size * 0.72f, size * 0.42f);
            using (LinearGradientBrush gloss = new LinearGradientBrush(
                glossRect,
                Color.FromArgb(155, 255, 255, 255),
                Color.FromArgb(8, 255, 255, 255),
                LinearGradientMode.Vertical))
            {
                g.FillEllipse(gloss, glossRect);
            }

            using (Pen rim = new Pen(Color.FromArgb(185, 130, 216, 255), Math.Max(1.0f, size * 0.04f)))
            {
                g.DrawEllipse(rim, x + 0.5f, y + 0.5f, size - 1f, size - 1f);
            }
        }
    }

    internal enum AeroGlyph
    {
        None = 0,
        Play = 1,
        Pause = 2,
        NextEffect = 3,
        PopOut = 4,
        Reset = 5,
        Minimize = 6,
        Close = 7,
        Visuals = 8,
        Audio = 9,
        System = 10,
        Folder = 11,
        Exit = 12
    }

    internal sealed class AeroGlassPanel : Panel
    {
        public int CornerRadius;
        public bool SubtleSheen;
        public Color TopColor;
        public Color BottomColor;
        public Color BorderColor;

        public AeroGlassPanel()
        {
            CornerRadius = 10;
            SubtleSheen = true;
            TopColor = AeroTheme.CardTop;
            BottomColor = AeroTheme.CardBottom;
            BorderColor = AeroTheme.CardBorder;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.SupportsTransparentBackColor,
                true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = AeroTheme.CreateRoundedRect(rect.X, rect.Y, rect.Width, rect.Height, CornerRadius))
            {
                using (LinearGradientBrush bg = new LinearGradientBrush(
                    new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height)),
                    TopColor,
                    BottomColor,
                    LinearGradientMode.Vertical))
                {
                    g.FillPath(bg, path);
                }

                if (SubtleSheen)
                {
                    GraphicsState state = g.Save();
                    try
                    {
                        g.SetClip(path);
                        RectangleF sheenRect = new RectangleF(0f, 0f, Width, Math.Min(Height * 0.42f, 36f));
                        using (LinearGradientBrush sheen = new LinearGradientBrush(
                            sheenRect,
                            Color.FromArgb(26, 190, 232, 255),
                            Color.FromArgb(0, 190, 232, 255),
                            LinearGradientMode.Vertical))
                        {
                            g.FillRectangle(sheen, sheenRect);
                        }
                    }
                    finally
                    {
                        g.Restore(state);
                    }
                }

                using (Pen borderPen = new Pen(BorderColor, 1f))
                {
                    g.DrawPath(borderPen, path);
                }

                // Crisp top inner specular highlight
                using (Pen specPen = new Pen(AeroTheme.CardSpecular, 1f))
                {
                    float inset = Math.Max(6f, CornerRadius);
                    if (Width > inset * 2f)
                    {
                        g.DrawLine(specPen, inset, 1.5f, Width - inset, 1.5f);
                    }
                }
            }

            // Allow callers to attach custom Paint handlers on top of the glass card surface
            base.OnPaint(e);
        }
    }

    internal sealed class AeroOrbButton : Control
    {
        private bool _hovered;
        private bool _pressed;

        public AeroGlyph Glyph;
        public bool IsPrimarySapphire;
        public bool IsDangerHover;
        public bool IsActiveTint;

        public AeroOrbButton()
        {
            Glyph = AeroGlyph.Play;
            IsPrimarySapphire = false;
            IsDangerHover = false;
            IsActiveTint = false;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.SupportsTransparentBackColor
                | ControlStyles.Selectable,
                true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float pad = IsPrimarySapphire ? 3.5f : 1.5f;
            float d = Math.Min(Width, Height) - pad * 2f;
            if (d < 8f) d = 8f;
            float ox = (Width - d) * 0.5f;
            float oy = (Height - d) * 0.5f;
            RectangleF orb = new RectangleF(ox, oy, d, d);

            // Outer glowing halo
            if (IsPrimarySapphire || _hovered)
            {
                Color haloCol;
                if (IsDangerHover && _hovered)
                    haloCol = Color.FromArgb(90, 240, 88, 108);
                else if (IsActiveTint)
                    haloCol = Color.FromArgb(_hovered ? 115 : 75, 255, 184, 72);
                else if (IsPrimarySapphire)
                    haloCol = Color.FromArgb(_hovered ? 125 : 85, 58, 198, 255);
                else
                    haloCol = Color.FromArgb(72, 76, 206, 255);

                RectangleF haloRect = new RectangleF(ox - 2.5f, oy - 2.5f, d + 5f, d + 5f);
                using (SolidBrush haloBrush = new SolidBrush(haloCol))
                {
                    g.FillEllipse(haloBrush, haloRect);
                }
            }

            // Orb body gradient
            Color topCol;
            Color botCol;
            Color rimCol;
            if (IsPrimarySapphire)
            {
                if (IsActiveTint)
                {
                    topCol = _pressed ? Color.FromArgb(180, 118, 30) : (_hovered ? Color.FromArgb(255, 196, 86) : Color.FromArgb(228, 158, 48));
                    botCol = _pressed ? Color.FromArgb(90, 52, 14) : Color.FromArgb(124, 72, 18);
                    rimCol = Color.FromArgb(230, 255, 224, 150);
                }
                else
                {
                    topCol = _pressed ? Color.FromArgb(22, 108, 202) : (_hovered ? Color.FromArgb(62, 192, 255) : Color.FromArgb(34, 150, 244));
                    botCol = _pressed ? Color.FromArgb(10, 44, 104) : Color.FromArgb(10, 56, 134);
                    rimCol = Color.FromArgb(225, 140, 232, 255);
                }
            }
            else if (IsDangerHover && _hovered)
            {
                topCol = _pressed ? Color.FromArgb(156, 40, 58) : Color.FromArgb(204, 62, 82);
                botCol = Color.FromArgb(92, 24, 36);
                rimCol = Color.FromArgb(220, 255, 150, 164);
            }
            else
            {
                topCol = _pressed ? Color.FromArgb(24, 42, 70) : (_hovered ? Color.FromArgb(44, 76, 122) : Color.FromArgb(28, 46, 76));
                botCol = _pressed ? Color.FromArgb(12, 20, 36) : Color.FromArgb(13, 22, 39);
                rimCol = _hovered ? Color.FromArgb(215, 110, 218, 255) : Color.FromArgb(145, 76, 124, 180);
            }

            using (LinearGradientBrush body = new LinearGradientBrush(orb, topCol, botCol, LinearGradientMode.Vertical))
            {
                g.FillEllipse(body, orb);
            }

            // Bottom inner bounce glow (classic WMP 11 glass orb signature!)
            if (IsPrimarySapphire)
            {
                RectangleF bounce = new RectangleF(ox + d * 0.18f, oy + d * 0.56f, d * 0.64f, d * 0.36f);
                Color bounceColor = IsActiveTint
                    ? Color.FromArgb(110, 255, 230, 148)
                    : Color.FromArgb(115, 110, 242, 255);
                using (LinearGradientBrush bb = new LinearGradientBrush(
                    bounce,
                    Color.FromArgb(0, bounceColor),
                    bounceColor,
                    LinearGradientMode.Vertical))
                {
                    g.FillEllipse(bb, bounce);
                }
            }

            // Upper glass crescent specular highlight
            RectangleF gloss = new RectangleF(ox + d * 0.14f, oy + d * 0.06f, d * 0.72f, d * 0.44f);
            using (LinearGradientBrush gb = new LinearGradientBrush(
                gloss,
                Color.FromArgb(IsPrimarySapphire ? 175 : 105, 255, 255, 255),
                Color.FromArgb(6, 255, 255, 255),
                LinearGradientMode.Vertical))
            {
                g.FillEllipse(gb, gloss);
            }

            using (Pen rim = new Pen(rimCol, IsPrimarySapphire ? 1.4f : 1.1f))
            {
                g.DrawEllipse(rim, orb);
            }

            // Vector glyph centered
            float cx = ox + d * 0.5f;
            float cy = oy + d * 0.5f;
            DrawGlyph(g, Glyph, cx, cy, d * 0.44f, Color.FromArgb(248, 252, 255));
        }

        internal static void DrawGlyph(Graphics g, AeroGlyph glyph, float cx, float cy, float size, Color color)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float r = size * 0.5f;
            using (SolidBrush b = new SolidBrush(color))
            using (Pen p = new Pen(color, Math.Max(1.6f, size * 0.14f)))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;

                switch (glyph)
                {
                    case AeroGlyph.Play:
                    {
                        float shift = r * 0.14f;
                        PointF[] tri = new PointF[]
                        {
                            new PointF(cx - r * 0.62f + shift, cy - r * 0.78f),
                            new PointF(cx - r * 0.62f + shift, cy + r * 0.78f),
                            new PointF(cx + r * 0.85f + shift, cy)
                        };
                        g.FillPolygon(b, tri);
                        break;
                    }
                    case AeroGlyph.Pause:
                    {
                        float bw = Math.Max(2.5f, r * 0.48f);
                        float bh = r * 1.45f;
                        float gap = Math.Max(2.2f, r * 0.34f);
                        g.FillRectangle(b, cx - gap * 0.5f - bw, cy - bh * 0.5f, bw, bh);
                        g.FillRectangle(b, cx + gap * 0.5f, cy - bh * 0.5f, bw, bh);
                        break;
                    }
                    case AeroGlyph.NextEffect:
                    {
                        // Classic WMP skip-forward + bar
                        PointF[] tri1 = new PointF[]
                        {
                            new PointF(cx - r * 0.85f, cy - r * 0.65f),
                            new PointF(cx - r * 0.85f, cy + r * 0.65f),
                            new PointF(cx - r * 0.05f, cy)
                        };
                        PointF[] tri2 = new PointF[]
                        {
                            new PointF(cx - r * 0.08f, cy - r * 0.65f),
                            new PointF(cx - r * 0.08f, cy + r * 0.65f),
                            new PointF(cx + r * 0.72f, cy)
                        };
                        g.FillPolygon(b, tri1);
                        g.FillPolygon(b, tri2);
                        g.FillRectangle(b, cx + r * 0.70f, cy - r * 0.65f, Math.Max(1.6f, r * 0.24f), r * 1.3f);
                        break;
                    }
                    case AeroGlyph.PopOut:
                    {
                        float w = r * 1.45f;
                        float h = r * 1.2f;
                        g.DrawRectangle(p, cx - w * 0.5f, cy - h * 0.5f, w, h);
                        g.DrawLine(p, cx - w * 0.5f, cy - h * 0.16f, cx + w * 0.5f, cy - h * 0.16f);
                        break;
                    }
                    case AeroGlyph.Reset:
                    {
                        RectangleF arcRect = new RectangleF(cx - r * 0.72f, cy - r * 0.72f, r * 1.44f, r * 1.44f);
                        g.DrawArc(p, arcRect, 45f, 275f);
                        PointF tip = new PointF(cx + r * 0.66f, cy - r * 0.25f);
                        PointF[] head = new PointF[]
                        {
                            tip,
                            new PointF(tip.X - r * 0.48f, tip.Y - r * 0.12f),
                            new PointF(tip.X - r * 0.06f, tip.Y - r * 0.52f)
                        };
                        g.FillPolygon(b, head);
                        break;
                    }
                    case AeroGlyph.Minimize:
                    {
                        g.DrawLine(p, cx - r * 0.65f, cy + r * 0.18f, cx + r * 0.65f, cy + r * 0.18f);
                        break;
                    }
                    case AeroGlyph.Close:
                    {
                        float d = r * 0.58f;
                        g.DrawLine(p, cx - d, cy - d, cx + d, cy + d);
                        g.DrawLine(p, cx + d, cy - d, cx - d, cy + d);
                        break;
                    }
                    case AeroGlyph.Visuals:
                    {
                        // Mini diamond prism / sparkles
                        PointF[] diamond = new PointF[]
                        {
                            new PointF(cx, cy - r * 0.85f),
                            new PointF(cx + r * 0.78f, cy),
                            new PointF(cx, cy + r * 0.85f),
                            new PointF(cx - r * 0.78f, cy)
                        };
                        g.DrawPolygon(p, diamond);
                        g.FillEllipse(b, cx - r * 0.24f, cy - r * 0.24f, r * 0.48f, r * 0.48f);
                        break;
                    }
                    case AeroGlyph.Audio:
                    {
                        // 3 audio eq bars
                        float bw = Math.Max(1.8f, r * 0.34f);
                        g.FillRectangle(b, cx - r * 0.75f, cy - r * 0.25f, bw, r * 0.95f);
                        g.FillRectangle(b, cx - bw * 0.5f, cy - r * 0.82f, bw, r * 1.52f);
                        g.FillRectangle(b, cx + r * 0.75f - bw, cy - r * 0.48f, bw, r * 1.18f);
                        break;
                    }
                    case AeroGlyph.System:
                    {
                        // Sleek ring + 4 ticks (gear)
                        g.DrawEllipse(p, cx - r * 0.48f, cy - r * 0.48f, r * 0.96f, r * 0.96f);
                        g.DrawLine(p, cx, cy - r * 0.86f, cx, cy - r * 0.52f);
                        g.DrawLine(p, cx, cy + r * 0.52f, cx, cy + r * 0.86f);
                        g.DrawLine(p, cx - r * 0.86f, cy, cx - r * 0.52f, cy);
                        g.DrawLine(p, cx + r * 0.52f, cy, cx + r * 0.86f, cy);
                        break;
                    }
                    case AeroGlyph.Folder:
                    {
                        float w = r * 1.5f;
                        float h = r * 1.05f;
                        g.DrawRectangle(p, cx - w * 0.5f, cy - h * 0.35f, w, h);
                        g.DrawLine(p, cx - w * 0.5f, cy - h * 0.35f, cx - w * 0.35f, cy - h * 0.65f);
                        g.DrawLine(p, cx - w * 0.35f, cy - h * 0.65f, cx, cy - h * 0.65f);
                        break;
                    }
                    case AeroGlyph.Exit:
                    {
                        RectangleF arcRect = new RectangleF(cx - r * 0.68f, cy - r * 0.68f, r * 1.36f, r * 1.36f);
                        g.DrawArc(p, arcRect, -55f, 290f);
                        g.DrawLine(p, cx, cy - r * 0.85f, cx, cy - r * 0.05f);
                        break;
                    }
                }
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hovered = false;
            _pressed = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                _pressed = true;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_pressed)
            {
                _pressed = false;
                Invalidate();
            }
        }
    }

    internal sealed class AeroPillButton : Control
    {
        private bool _hovered;
        private bool _pressed;
        private bool _selected;

        public AeroGlyph Glyph;
        public bool IsDanger;
        public bool IsTabStyle;
        public bool CompactMode;

        public bool Selected
        {
            get { return _selected; }
            set
            {
                if (_selected != value)
                {
                    _selected = value;
                    Invalidate();
                }
            }
        }

        public AeroPillButton()
        {
            Glyph = AeroGlyph.None;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.SupportsTransparentBackColor
                | ControlStyles.Selectable,
                true);
            BackColor = Color.Transparent;
            ForeColor = AeroTheme.TextPrimary;
            Cursor = Cursors.Hand;
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float radius = IsTabStyle ? 8f : Math.Min(Height * 0.5f, 15f);
            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);

            Color topCol;
            Color botCol;
            Color borderCol;
            Color textCol;

            if (IsDanger)
            {
                topCol = _pressed ? Color.FromArgb(124, 34, 48) : (_hovered ? Color.FromArgb(118, 38, 52) : Color.FromArgb(62, 24, 34));
                botCol = _hovered ? Color.FromArgb(72, 22, 32) : Color.FromArgb(36, 15, 22);
                borderCol = _hovered ? Color.FromArgb(228, 102, 122) : Color.FromArgb(120, 48, 62);
                textCol = Color.FromArgb(255, 194, 202);
            }
            else if (_selected)
            {
                topCol = Color.FromArgb(30, 96, 174);
                botCol = Color.FromArgb(14, 48, 102);
                borderCol = Color.FromArgb(106, 212, 255);
                textCol = Color.FromArgb(248, 252, 255);
            }
            else
            {
                topCol = _pressed ? Color.FromArgb(22, 40, 68) : (_hovered ? Color.FromArgb(36, 66, 108) : Color.FromArgb(22, 37, 62));
                botCol = _hovered ? Color.FromArgb(16, 30, 52) : Color.FromArgb(11, 20, 36);
                borderCol = _hovered ? Color.FromArgb(88, 178, 238) : Color.FromArgb(46, 78, 120);
                textCol = _hovered ? AeroTheme.TextPrimary : AeroTheme.TextSecondary;
            }

            using (GraphicsPath path = AeroTheme.CreateRoundedRect(rect.X, rect.Y, rect.Width, rect.Height, radius))
            {
                using (LinearGradientBrush bg = new LinearGradientBrush(
                    new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height)),
                    topCol,
                    botCol,
                    LinearGradientMode.Vertical))
                {
                    g.FillPath(bg, path);
                }

                // Aero upper glass reflection
                GraphicsState state = g.Save();
                try
                {
                    g.SetClip(path);
                    RectangleF gloss = new RectangleF(0f, 0f, Width, Height * 0.48f);
                    using (LinearGradientBrush gb = new LinearGradientBrush(
                        gloss,
                        Color.FromArgb(_selected ? 72 : 38, 255, 255, 255),
                        Color.FromArgb(4, 255, 255, 255),
                        LinearGradientMode.Vertical))
                    {
                        g.FillRectangle(gb, gloss);
                    }

                    // Active luminous cyan underline for tab buttons
                    if (IsTabStyle && _selected)
                    {
                        using (LinearGradientBrush glowBar = new LinearGradientBrush(
                            new RectangleF(8f, Height - 3.5f, Math.Max(10f, Width - 16f), 3f),
                            Color.FromArgb(20, 82, 222, 255),
                            Color.FromArgb(255, 110, 232, 255),
                            LinearGradientMode.Horizontal))
                        {
                            ColorBlend cb = new ColorBlend(3);
                            cb.Colors = new Color[]
                            {
                                Color.FromArgb(30, 82, 222, 255),
                                Color.FromArgb(255, 120, 236, 255),
                                Color.FromArgb(30, 82, 222, 255)
                            };
                            cb.Positions = new float[] { 0f, 0.5f, 1f };
                            glowBar.InterpolationColors = cb;
                            g.FillRectangle(glowBar, 8f, Height - 3.5f, Math.Max(10f, Width - 16f), 2.8f);
                        }
                    }
                }
                finally
                {
                    g.Restore(state);
                }

                using (Pen bp = new Pen(borderCol, 1f))
                {
                    g.DrawPath(bp, path);
                }
            }

            // Measure text + optional glyph so both are centered nicely
            Size textSize = TextRenderer.MeasureText(
                Text ?? string.Empty,
                Font,
                new Size(Math.Max(10, Width - 12), Height),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

            int glyphSize = Glyph != AeroGlyph.None ? (CompactMode ? 11 : 13) : 0;
            int glyphGap = (Glyph != AeroGlyph.None && !string.IsNullOrEmpty(Text)) ? 6 : 0;
            int totalW = glyphSize + glyphGap + textSize.Width;
            int startX = Math.Max(6, (Width - totalW) / 2);

            if (Glyph != AeroGlyph.None)
            {
                Color glyphColor = _selected ? AeroTheme.CyanGlow : (IsDanger ? Color.FromArgb(255, 146, 162) : textCol);
                AeroOrbButton.DrawGlyph(g, Glyph, startX + glyphSize * 0.5f, Height * 0.5f, glyphSize, glyphColor);
            }

            if (!string.IsNullOrEmpty(Text))
            {
                int tx = startX + glyphSize + glyphGap;
                Rectangle textRect = new Rectangle(tx, 0, Math.Max(4, Width - tx - 6), Height);
                TextRenderer.DrawText(
                    g,
                    Text,
                    Font,
                    textRect,
                    textCol,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hovered = false;
            _pressed = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                _pressed = true;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_pressed)
            {
                _pressed = false;
                Invalidate();
            }
        }
    }

    internal sealed class AeroLangToggle : Control
    {
        private bool _isRu = true;
        private bool _hovered;

        public event EventHandler LanguageToggled;

        public bool IsRu
        {
            get { return _isRu; }
            set
            {
                if (_isRu != value)
                {
                    _isRu = value;
                    Invalidate();
                }
            }
        }

        public AeroLangToggle()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.SupportsTransparentBackColor
                | ControlStyles.Selectable,
                true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI Semibold", 8.25f, FontStyle.Bold);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float r = (Height - 2f) * 0.5f;
            using (GraphicsPath bgPath = AeroTheme.CreateRoundedRect(0.5f, 0.5f, Width - 1.5f, Height - 1.5f, r))
            {
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(12, 20, 36)))
                {
                    g.FillPath(bg, bgPath);
                }
                using (Pen border = new Pen(_hovered ? Color.FromArgb(100, 198, 255) : Color.FromArgb(52, 90, 138), 1f))
                {
                    g.DrawPath(border, bgPath);
                }
            }

            float halfW = (Width - 4f) * 0.5f;
            float pillX = _isRu ? 2f : (2f + halfW);
            RectangleF pillRect = new RectangleF(pillX, 2f, halfW, Height - 4f);
            using (GraphicsPath pillPath = AeroTheme.CreateRoundedRect(pillRect.X, pillRect.Y, pillRect.Width, pillRect.Height, (Height - 4f) * 0.5f))
            {
                using (LinearGradientBrush pillBrush = new LinearGradientBrush(
                    pillRect,
                    Color.FromArgb(52, 174, 248),
                    Color.FromArgb(20, 88, 176),
                    LinearGradientMode.Vertical))
                {
                    g.FillPath(pillBrush, pillPath);
                }
                using (Pen pBorder = new Pen(Color.FromArgb(160, 150, 232, 255), 0.9f))
                {
                    g.DrawPath(pBorder, pillPath);
                }
            }

            Rectangle leftRect = new Rectangle(2, 0, (int)halfW, Height);
            Rectangle rightRect = new Rectangle((int)(2f + halfW), 0, (int)halfW, Height);

            TextRenderer.DrawText(
                g, "RU", Font, leftRect,
                _isRu ? Color.White : AeroTheme.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            TextRenderer.DrawText(
                g, "EN", Font, rightRect,
                !_isRu ? Color.White : AeroTheme.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                bool targetRu = e.X < Width / 2;
                if (targetRu == _isRu)
                {
                    // Clicking the already active half still acts as a quick toggle for effortless UX.
                    targetRu = !_isRu;
                }
                _isRu = targetRu;
                Invalidate();
                EventHandler h = LanguageToggled;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hovered = false;
            Invalidate();
        }
    }

    internal sealed class AeroSlider : Control
    {
        private readonly int _min;
        private readonly int _max;
        private readonly int _step;
        private int _value;
        private readonly Font _valFont;
        private bool _dragging;
        private bool _hovered;
        private bool _muted;
        private string _caption;
        private Func<int, string> _formatter;

        public event EventHandler ValueChanged;

        public AeroSlider(string caption, int min, int max, int step, Func<int, string> formatter)
        {
            _caption = caption ?? string.Empty;
            _min = min;
            _max = Math.Max(min + 1, max);
            _step = Math.Max(1, step);
            _value = min;
            _formatter = formatter;
            _valFont = new Font("Consolas", 8.5f, FontStyle.Bold);

            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.SupportsTransparentBackColor
                | ControlStyles.Selectable,
                true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI", 8.75f, FontStyle.Regular);
        }

        public string Caption
        {
            get { return _caption; }
            set
            {
                _caption = value ?? string.Empty;
                Invalidate();
            }
        }

        public Func<int, string> Formatter
        {
            get { return _formatter; }
            set
            {
                _formatter = value;
                Invalidate();
            }
        }

        public bool Muted
        {
            get { return _muted; }
            set
            {
                if (_muted != value)
                {
                    _muted = value;
                    Invalidate();
                }
            }
        }

        public int Value
        {
            get { return _value; }
            set { SetValueInternal(value, true); }
        }

        public void SetValueSilent(int value)
        {
            SetValueInternal(value, false);
        }

        private void SetValueInternal(int value, bool raiseEvent)
        {
            int snapped = SnapValue(value);
            if (snapped == _value)
                return;

            _value = snapped;
            Invalidate();

            if (raiseEvent)
            {
                EventHandler handler = ValueChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        private int SnapValue(int v)
        {
            if (v <= _min) return _min;
            if (v >= _max) return _max;
            if (_step > 1)
            {
                int offset = v - _min;
                int rounded = (int)Math.Round((double)offset / _step) * _step;
                v = _min + rounded;
                if (v < _min) v = _min;
                if (v > _max) v = _max;
            }
            return v;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int readoutW = 62;
            int labelH = Math.Max(18, (int)(Height * 0.44f));

            // Caption on left
            Rectangle capRect = new Rectangle(0, 0, Math.Max(20, Width - readoutW - 6), labelH);
            Color capColor = _muted ? AeroTheme.TextMuted : AeroTheme.TextPrimary;
            TextRenderer.DrawText(
                g,
                _caption,
                Font,
                capRect,
                capColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            // Glowing value readout pill on right
            string valText = _formatter != null ? _formatter(_value) : _value.ToString();
            Rectangle pillRect = new Rectangle(Width - readoutW, 1, readoutW, labelH - 1);
            using (GraphicsPath pillPath = AeroTheme.CreateRoundedRect(pillRect.X, pillRect.Y, pillRect.Width - 1, pillRect.Height - 1, 6f))
            using (SolidBrush pillBg = new SolidBrush(Color.FromArgb(14, 24, 42)))
            using (Pen pillBorder = new Pen(_muted ? Color.FromArgb(34, 52, 78) : Color.FromArgb(46, 98, 152), 1f))
            {
                g.FillPath(pillBg, pillPath);
                g.DrawPath(pillBorder, pillPath);
            }

            TextRenderer.DrawText(
                g,
                valText,
                _valFont,
                pillRect,
                _muted ? AeroTheme.TextMuted : AeroTheme.CyanGlow,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            // Recessed obsidian groove track
            float padX = 9f;
            float trackW = Math.Max(20f, Width - padX * 2f);
            float trackH = 6f;
            float cy = labelH + (Height - labelH) * 0.52f;
            float trackY = cy - trackH * 0.5f;

            float ratio = (float)(_value - _min) / (float)(_max - _min);
            if (ratio < 0f) ratio = 0f;
            if (ratio > 1f) ratio = 1f;
            float thumbX = padX + trackW * ratio;

            using (GraphicsPath groove = AeroTheme.CreateRoundedRect(padX, trackY, trackW, trackH, trackH * 0.5f))
            {
                using (LinearGradientBrush grooveBg = new LinearGradientBrush(
                    new RectangleF(padX, trackY, trackW, trackH),
                    Color.FromArgb(5, 9, 17),
                    Color.FromArgb(18, 30, 50),
                    LinearGradientMode.Vertical))
                {
                    g.FillPath(grooveBg, groove);
                }
                using (Pen grooveBorder = new Pen(Color.FromArgb(42, 72, 112), 1f))
                {
                    g.DrawPath(grooveBorder, groove);
                }
            }

            // Glowing sapphire-to-cyan progress fill
            float fillW = thumbX - padX;
            if (fillW > 2f)
            {
                RectangleF fillRect = new RectangleF(padX + 0.5f, trackY + 0.5f, fillW, trackH - 1f);
                using (GraphicsPath fillPath = AeroTheme.CreateRoundedRect(fillRect.X, fillRect.Y, fillRect.Width, fillRect.Height, fillRect.Height * 0.5f))
                using (LinearGradientBrush fillBrush = new LinearGradientBrush(
                    new RectangleF(padX, trackY, Math.Max(4f, trackW), trackH),
                    _muted ? Color.FromArgb(42, 68, 102) : Color.FromArgb(24, 114, 218),
                    _muted ? Color.FromArgb(72, 106, 144) : Color.FromArgb(90, 232, 255),
                    LinearGradientMode.Horizontal))
                {
                    g.FillPath(fillBrush, fillPath);
                }
            }

            // Illuminated glass orb thumb
            float thumbR = _dragging ? 7.6f : (_hovered ? 7.1f : 6.4f);
            if (_dragging || _hovered || Focused)
            {
                using (SolidBrush halo = new SolidBrush(Color.FromArgb(_dragging ? 92 : 60, 82, 222, 255)))
                {
                    g.FillEllipse(halo, thumbX - thumbR - 3.5f, cy - thumbR - 3.5f, (thumbR + 3.5f) * 2f, (thumbR + 3.5f) * 2f);
                }
            }

            RectangleF thumbRect = new RectangleF(thumbX - thumbR, cy - thumbR, thumbR * 2f, thumbR * 2f);
            using (LinearGradientBrush tb = new LinearGradientBrush(
                thumbRect,
                Color.FromArgb(248, 252, 255),
                _muted ? Color.FromArgb(124, 152, 186) : Color.FromArgb(118, 216, 255),
                LinearGradientMode.Vertical))
            using (Pen tp = new Pen(_muted ? Color.FromArgb(90, 124, 160) : Color.FromArgb(30, 146, 238), 1.4f))
            {
                g.FillEllipse(tb, thumbRect);
                g.DrawEllipse(tp, thumbRect);
            }

            // Specular highlight dot on orb thumb
            using (SolidBrush spec = new SolidBrush(Color.FromArgb(200, 255, 255, 255)))
            {
                g.FillEllipse(spec, thumbX - thumbR * 0.45f, cy - thumbR * 0.65f, thumbR * 0.9f, thumbR * 0.5f);
            }
        }

        private void UpdateFromMouseX(int mouseX)
        {
            float padX = 9f;
            float trackW = Math.Max(1f, Width - padX * 2f);
            float ratio = (mouseX - padX) / trackW;
            if (ratio < 0f) ratio = 0f;
            if (ratio > 1f) ratio = 1f;
            Value = _min + (int)Math.Round(ratio * (_max - _min));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                Focus();
                _dragging = true;
                Capture = true;
                UpdateFromMouseX(e.X);
                Invalidate();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging)
            {
                UpdateFromMouseX(e.X);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragging)
            {
                _dragging = false;
                Capture = false;
                Invalidate();
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hovered = false;
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int delta = e.Delta > 0 ? _step : -_step;
            Value = _value + delta;
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Left || keyData == Keys.Right || keyData == Keys.Home || keyData == Keys.End)
                return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down)
            {
                Value = _value - _step;
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up)
            {
                Value = _value + _step;
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Home)
            {
                Value = _min;
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.End)
            {
                Value = _max;
                e.Handled = true;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _valFont != null)
            {
                _valFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class AeroToggle : Control
    {
        private bool _checked;
        private bool _hovered;

        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return _checked; }
            set { SetCheckedInternal(value, true); }
        }

        public AeroToggle()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.SupportsTransparentBackColor
                | ControlStyles.Selectable,
                true);
            BackColor = Color.Transparent;
            ForeColor = AeroTheme.TextPrimary;
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI", 9f, FontStyle.Regular);
        }

        public void SetCheckedSilent(bool value)
        {
            SetCheckedInternal(value, false);
        }

        private void SetCheckedInternal(bool value, bool raiseEvent)
        {
            if (_checked == value) return;
            _checked = value;
            Invalidate();
            if (raiseEvent)
            {
                EventHandler h = CheckedChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float swW = 40f;
            float swH = 20f;
            float swX = 0.5f;
            float swY = (Height - swH) * 0.5f;

            using (GraphicsPath track = AeroTheme.CreateRoundedRect(swX, swY, swW, swH, swH * 0.5f))
            {
                Color c1 = _checked ? Color.FromArgb(44, 194, 242) : Color.FromArgb(16, 26, 44);
                Color c2 = _checked ? Color.FromArgb(20, 126, 200) : Color.FromArgb(10, 16, 28);
                using (LinearGradientBrush bg = new LinearGradientBrush(
                    new RectangleF(swX, swY, swW, swH), c1, c2, LinearGradientMode.Vertical))
                {
                    g.FillPath(bg, track);
                }

                // Subtle top glass sheen on capsule
                GraphicsState state = g.Save();
                try
                {
                    g.SetClip(track);
                    using (SolidBrush sheen = new SolidBrush(Color.FromArgb(_checked ? 62 : 24, 255, 255, 255)))
                    {
                        g.FillRectangle(sheen, swX, swY, swW, swH * 0.45f);
                    }
                }
                finally
                {
                    g.Restore(state);
                }

                Color borderCol = _checked
                    ? Color.FromArgb(128, 230, 255)
                    : (_hovered ? Color.FromArgb(84, 152, 214) : Color.FromArgb(48, 78, 118));
                using (Pen border = new Pen(borderCol, 1f))
                {
                    g.DrawPath(border, track);
                }
            }

            float knobD = swH - 4f;
            float knobX = _checked ? (swX + swW - knobD - 2f) : (swX + 2f);
            float knobY = swY + 2f;
            RectangleF knobRect = new RectangleF(knobX, knobY, knobD, knobD);
            using (LinearGradientBrush kb = new LinearGradientBrush(
                knobRect,
                Color.FromArgb(252, 254, 255),
                _checked ? Color.FromArgb(196, 240, 255) : Color.FromArgb(148, 170, 200),
                LinearGradientMode.Vertical))
            {
                g.FillEllipse(kb, knobRect);
            }

            Rectangle textRect = new Rectangle((int)(swW + 12), 0, Math.Max(20, Width - (int)(swW + 14)), Height);
            TextRenderer.DrawText(
                g,
                Text ?? string.Empty,
                Font,
                textRect,
                _hovered ? Color.White : AeroTheme.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                Focus();
                Checked = !_checked;
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                Checked = !_checked;
                e.Handled = true;
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hovered = false;
            Invalidate();
        }
    }

    internal sealed class AeroComboBox : ComboBox
    {
        private bool _hovered;

        public AeroComboBox()
        {
            DropDownStyle = ComboBoxStyle.DropDownList;
            DrawMode = DrawMode.OwnerDrawFixed;
            FlatStyle = FlatStyle.Flat;
            BackColor = Color.FromArgb(14, 24, 42);
            ForeColor = AeroTheme.TextPrimary;
            Font = new Font("Segoe UI", 9f, FontStyle.Regular);
            ItemHeight = 22;
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            bool isEdit = (e.State & DrawItemState.ComboBoxEdit) == DrawItemState.ComboBoxEdit;

            Color bg = selected && !isEdit
                ? Color.FromArgb(28, 78, 146)
                : (isEdit ? Color.FromArgb(14, 24, 42) : Color.FromArgb(11, 19, 34));

            using (SolidBrush bgBrush = new SolidBrush(bg))
            {
                e.Graphics.FillRectangle(bgBrush, e.Bounds);
            }

            if (selected && !isEdit)
            {
                using (Pen p = new Pen(Color.FromArgb(80, 198, 255), 1f))
                {
                    e.Graphics.DrawRectangle(p, e.Bounds.X, e.Bounds.Y, e.Bounds.Width - 1, e.Bounds.Height - 1);
                }
            }

            if (e.Index >= 0 && e.Index < Items.Count)
            {
                string txt = Items[e.Index].ToString();
                Rectangle tr = new Rectangle(e.Bounds.X + 7, e.Bounds.Y, Math.Max(4, e.Bounds.Width - 12), e.Bounds.Height);
                TextRenderer.DrawText(
                    e.Graphics,
                    txt,
                    Font,
                    tr,
                    selected && !isEdit ? Color.White : AeroTheme.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            // WM_PAINT (0x000F) for live display, WM_PRINT (0x0317) / WM_PRINTCLIENT (0x0318) for DrawToBitmap
            if (m.Msg == 0x000F)
            {
                using (Graphics g = Graphics.FromHwnd(Handle))
                {
                    PaintAeroOverlay(g);
                }
            }
            else if ((m.Msg == 0x0317 || m.Msg == 0x0318) && m.WParam != IntPtr.Zero)
            {
                using (Graphics g = Graphics.FromHdc(m.WParam))
                {
                    PaintAeroOverlay(g);
                }
            }
        }

        private void PaintAeroOverlay(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int arrowW = 24;
            Rectangle arrowRect = new Rectangle(Width - arrowW, 1, arrowW - 1, Height - 2);

            // Cover default Win32 inner border padding cleanly with dark glass background
            using (Pen innerPad = new Pen(Color.FromArgb(14, 24, 42), 2f))
            {
                g.DrawRectangle(innerPad, 1, 1, Width - 3, Height - 3);
            }

            using (LinearGradientBrush ab = new LinearGradientBrush(
                arrowRect,
                _hovered ? Color.FromArgb(30, 56, 94) : Color.FromArgb(19, 34, 58),
                Color.FromArgb(12, 22, 40),
                LinearGradientMode.Vertical))
            {
                g.FillRectangle(ab, arrowRect);
            }

            // Subtle divider before arrow
            using (Pen sep = new Pen(Color.FromArgb(40, 72, 114), 1f))
            {
                g.DrawLine(sep, arrowRect.Left, 3, arrowRect.Left, Height - 4);
            }

            // Crisp chevron arrow
            float cx = arrowRect.Left + arrowRect.Width * 0.5f;
            float cy = Height * 0.5f;
            using (Pen ch = new Pen(_hovered ? AeroTheme.CyanGlow : AeroTheme.TextSecondary, 1.6f))
            {
                ch.StartCap = LineCap.Round;
                ch.EndCap = LineCap.Round;
                g.DrawLine(ch, cx - 4f, cy - 2f, cx, cy + 2.5f);
                g.DrawLine(ch, cx, cy + 2.5f, cx + 4f, cy - 2f);
            }

            // Outer glass border
            Color bCol = Focused || DroppedDown
                ? AeroTheme.CyanGlow
                : (_hovered ? Color.FromArgb(88, 168, 228) : Color.FromArgb(48, 82, 128));
            using (Pen border = new Pen(bCol, 1f))
            {
                g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hovered = false;
            Invalidate();
        }
    }

    /// <summary>
    /// Glossy WMP-style recessed glass mini-monitor showing live Alchemy frames,
    /// subtle curved Aero glass reflection, live telemetry HUD chip, and dual stereo VU peak bars.
    /// Renders through an offscreen Bitmap so both live paint and DrawToBitmap work identically.
    /// </summary>
    internal sealed class AlchemyMiniViewport : Control
    {
        private readonly IWallpaperController _controller;
        private readonly Font _badgeFont;
        private readonly Font _effectFont;
        private readonly Font _hudFont;
        private readonly Font _vuChannelFont;
        private readonly SolidBrush _vuCyanBrush;
        private readonly SolidBrush _vuEmeraldBrush;
        private readonly SolidBrush _vuAmberBrush;
        private readonly SolidBrush _vuCyanHoldBrush;
        private readonly SolidBrush _vuEmeraldHoldBrush;
        private readonly SolidBrush _vuAmberHoldBrush;
        private readonly SolidBrush _vuDimBrush;
        private Bitmap _frameBmp;
        private bool _hasLiveFrame;
        private float _peakL;
        private float _peakR;
        private float _holdL;
        private float _holdR;

        public string BadgeText;
        public bool IsPausedBadge;
        public string EffectNameText;
        public string HudLeftText;
        public string HudRightText;
        public Color HudRightDotColor;

        public AlchemyMiniViewport(IWallpaperController controller)
        {
            _controller = controller;
            _badgeFont = new Font("Segoe UI Semibold", 7.5f, FontStyle.Bold);
            _effectFont = new Font("Segoe UI Semibold", 7.75f, FontStyle.Regular);
            _hudFont = new Font("Segoe UI Semibold", 8f, FontStyle.Regular);
            _vuChannelFont = new Font("Consolas", 7f, FontStyle.Bold);
            _vuCyanBrush = new SolidBrush(Color.FromArgb(44, 198, 255));
            _vuEmeraldBrush = new SolidBrush(Color.FromArgb(58, 232, 166));
            _vuAmberBrush = new SolidBrush(Color.FromArgb(255, 188, 72));
            _vuCyanHoldBrush = new SolidBrush(Color.FromArgb(215, 44, 198, 255));
            _vuEmeraldHoldBrush = new SolidBrush(Color.FromArgb(215, 58, 232, 166));
            _vuAmberHoldBrush = new SolidBrush(Color.FromArgb(215, 255, 188, 72));
            _vuDimBrush = new SolidBrush(Color.FromArgb(20, 32, 52));
            BadgeText = "LIVE";
            EffectNameText = string.Empty;
            HudLeftText = "D3D11 + DComp";
            HudRightText = "";
            HudRightDotColor = AeroTheme.CyanGlow;

            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);
            BackColor = Color.FromArgb(6, 10, 18);
        }

        private Rectangle GetCanvasRect()
        {
            int vuH = 26;
            int pad = 4;
            return new Rectangle(pad, pad, Math.Max(16, Width - pad * 2), Math.Max(16, Height - pad * 2 - vuH));
        }

        public void SampleLiveFrame()
        {
            if (IsDisposed || _controller == null)
                return;

            Rectangle canvas = GetCanvasRect();
            if (_frameBmp == null || _frameBmp.Width != canvas.Width || _frameBmp.Height != canvas.Height)
            {
                if (_frameBmp != null) _frameBmp.Dispose();
                _frameBmp = new Bitmap(canvas.Width, canvas.Height, PixelFormat.Format32bppRgb);
            }

            try
            {
                using (Graphics bg = Graphics.FromImage(_frameBmp))
                {
                    IntPtr hdc = bg.GetHdc();
                    try
                    {
                        _hasLiveFrame = _controller.BlitLivePreview(hdc, _frameBmp.Width, _frameBmp.Height);
                    }
                    finally
                    {
                        bg.ReleaseHdc(hdc);
                    }
                }
            }
            catch
            {
                _hasLiveFrame = false;
            }

            try
            {
                float pl = Clamp01(_controller.PeakL);
                float pr = Clamp01(_controller.PeakR);
                _peakL = pl;
                _peakR = pr;
                _holdL = pl >= _holdL ? pl : Math.Max(0f, _holdL - 0.025f);
                _holdR = pr >= _holdR ? pr : Math.Max(0f, _holdR - 0.025f);
            }
            catch
            {
            }

            Invalidate();
        }

        private static float Clamp01(float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v) || v < 0f) return 0f;
            if (v > 1f) return 1f;
            return v;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // Outer recessed chrome-sapphire monitor bezel
            RectangleF outer = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath outerPath = AeroTheme.CreateRoundedRect(outer.X, outer.Y, outer.Width, outer.Height, 10f))
            {
                using (LinearGradientBrush bezelBg = new LinearGradientBrush(
                    new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height)),
                    Color.FromArgb(14, 24, 42),
                    Color.FromArgb(6, 10, 18),
                    LinearGradientMode.Vertical))
                {
                    g.FillPath(bezelBg, outerPath);
                }

                Rectangle canvas = GetCanvasRect();
                using (GraphicsPath canvasPath = AeroTheme.CreateRoundedRect(canvas.X, canvas.Y, canvas.Width, canvas.Height, 7f))
                {
                    GraphicsState state = g.Save();
                    try
                    {
                        g.SetClip(canvasPath);

                        if (_hasLiveFrame && _frameBmp != null)
                        {
                            g.DrawImageUnscaled(_frameBmp, canvas.X, canvas.Y);
                        }
                        else
                        {
                            PaintFallbackPlasma(g, canvas);
                        }

                        // Subtle dark vignette at bottom for HUD legibility
                        Rectangle vigRect = new Rectangle(canvas.X, canvas.Bottom - 32, canvas.Width, 32);
                        using (LinearGradientBrush vig = new LinearGradientBrush(
                            vigRect,
                            Color.FromArgb(0, 4, 8, 16),
                            Color.FromArgb(175, 4, 8, 16),
                            LinearGradientMode.Vertical))
                        {
                            g.FillRectangle(vig, vigRect);
                        }

                        // Classic WMP curved Aero top glass reflection
                        using (GraphicsPath sheenPath = new GraphicsPath())
                        {
                            sheenPath.AddRectangle(new RectangleF(canvas.X, canvas.Y, canvas.Width, canvas.Height * 0.34f));
                            using (LinearGradientBrush sheen = new LinearGradientBrush(
                                new RectangleF(canvas.X, canvas.Y, canvas.Width, canvas.Height * 0.34f),
                                Color.FromArgb(34, 210, 242, 255),
                                Color.FromArgb(0, 210, 242, 255),
                                LinearGradientMode.Vertical))
                            {
                                g.FillPath(sheen, sheenPath);
                            }
                        }

                        // Top-left LIVE / PAUSED pill badge & top-right active effect pill
                        int leftBadgeRight = PaintCornerBadge(g, canvas);
                        PaintEffectNameBadge(g, canvas, leftBadgeRight);

                        // Bottom HUD telemetry chips
                        PaintHudOverlay(g, canvas);
                    }
                    finally
                    {
                        g.Restore(state);
                    }

                    using (Pen innerRim = new Pen(Color.FromArgb(90, 92, 162, 224), 1f))
                    {
                        g.DrawPath(innerRim, canvasPath);
                    }
                }

                // Dual-channel glowing stereo VU meter bars right below the viewport
                PaintStereoVu(g, canvas);

                using (Pen outerBorder = new Pen(Color.FromArgb(62, 110, 168), 1.1f))
                {
                    g.DrawPath(outerBorder, outerPath);
                }
            }
        }

        private void PaintFallbackPlasma(Graphics g, Rectangle r)
        {
            using (LinearGradientBrush bg = new LinearGradientBrush(
                r,
                Color.FromArgb(10, 20, 42),
                Color.FromArgb(4, 7, 15),
                LinearGradientMode.ForwardDiagonal))
            {
                g.FillRectangle(bg, r);
            }
            using (GraphicsPath glow = new GraphicsPath())
            {
                glow.AddEllipse(r.X + r.Width * 0.18f, r.Y + r.Height * 0.08f, r.Width * 0.64f, r.Height * 0.84f);
                using (PathGradientBrush pgb = new PathGradientBrush(glow))
                {
                    pgb.CenterColor = Color.FromArgb(115, 38, 158, 255);
                    pgb.SurroundColors = new Color[] { Color.FromArgb(0, 10, 22, 48) };
                    g.FillPath(pgb, glow);
                }
            }
        }

        private int PaintCornerBadge(Graphics g, Rectangle canvas)
        {
            string txt = string.IsNullOrEmpty(BadgeText) ? "LIVE" : BadgeText;
            Size ts = TextRenderer.MeasureText(txt, _badgeFont, new Size(120, 20), TextFormatFlags.NoPadding);
            int w = ts.Width + 20;
            int h = 18;
            Rectangle r = new Rectangle(canvas.X + 8, canvas.Y + 7, w, h);

            using (GraphicsPath p = AeroTheme.CreateRoundedRect(r.X, r.Y, r.Width, r.Height, 9f))
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(175, 8, 14, 26)))
            using (Pen border = new Pen(IsPausedBadge ? AeroTheme.AmberGlow : Color.FromArgb(165, 76, 222, 255), 1f))
            {
                g.FillPath(bg, p);
                g.DrawPath(border, p);
            }

            Color dotCol = IsPausedBadge ? AeroTheme.AmberGlow : AeroTheme.EmeraldGlow;
            using (SolidBrush dot = new SolidBrush(dotCol))
            {
                g.FillEllipse(dot, r.X + 6, r.Y + 6, 6, 6);
            }

            Rectangle tr = new Rectangle(r.X + 14, r.Y, r.Width - 16, r.Height);
            TextRenderer.DrawText(
                g, txt, _badgeFont, tr,
                Color.FromArgb(240, 248, 255),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            return r.Right;
        }

        private void PaintEffectNameBadge(Graphics g, Rectangle canvas, int leftBadgeRight)
        {
            if (string.IsNullOrEmpty(EffectNameText))
                return;

            int maxAvailW = canvas.Right - 8 - (leftBadgeRight + 10);
            if (maxAvailW < 64)
                return;

            Size ts = TextRenderer.MeasureText(EffectNameText, _effectFont, new Size(maxAvailW, 18), TextFormatFlags.NoPadding);
            int w = Math.Min(maxAvailW, ts.Width + 22);
            int h = 18;
            Rectangle r = new Rectangle(canvas.Right - 8 - w, canvas.Y + 7, w, h);

            using (GraphicsPath p = AeroTheme.CreateRoundedRect(r.X, r.Y, r.Width, r.Height, 9f))
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(172, 8, 15, 28)))
            using (Pen border = new Pen(Color.FromArgb(130, 118, 186, 248), 1f))
            {
                g.FillPath(bg, p);
                g.DrawPath(border, p);
            }

            // Small glowing Alchemy diamond accent
            float dx = r.X + 9f;
            float dy = r.Y + r.Height * 0.5f;
            PointF[] diamond = new PointF[]
            {
                new PointF(dx, dy - 3f),
                new PointF(dx + 3f, dy),
                new PointF(dx, dy + 3f),
                new PointF(dx - 3f, dy)
            };
            using (SolidBrush db = new SolidBrush(AeroTheme.GoldAccent))
            {
                g.FillPolygon(db, diamond);
            }

            Rectangle tr = new Rectangle(r.X + 15, r.Y, Math.Max(10, r.Width - 20), r.Height);
            TextRenderer.DrawText(
                g, EffectNameText, _effectFont, tr,
                Color.FromArgb(232, 244, 255),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        private void PaintHudOverlay(Graphics g, Rectangle canvas)
        {
            if (!string.IsNullOrEmpty(HudLeftText))
            {
                Rectangle lr = new Rectangle(canvas.X + 10, canvas.Bottom - 22, canvas.Width / 2 + 40, 18);
                TextRenderer.DrawText(
                    g, HudLeftText, _hudFont, lr,
                    Color.FromArgb(215, 232, 252),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }

            if (!string.IsNullOrEmpty(HudRightText))
            {
                Size rs = TextRenderer.MeasureText(HudRightText, _hudFont, new Size(canvas.Width / 2, 18), TextFormatFlags.NoPadding);
                int pillW = Math.Min(canvas.Width / 2, rs.Width + 22);
                Rectangle pill = new Rectangle(canvas.Right - pillW - 8, canvas.Bottom - 23, pillW, 18);
                using (GraphicsPath pp = AeroTheme.CreateRoundedRect(pill.X, pill.Y, pill.Width, pill.Height, 9f))
                using (SolidBrush pbg = new SolidBrush(Color.FromArgb(170, 8, 15, 28)))
                using (Pen pb = new Pen(Color.FromArgb(120, HudRightDotColor), 1f))
                {
                    g.FillPath(pbg, pp);
                    g.DrawPath(pb, pp);
                }
                using (SolidBrush db = new SolidBrush(HudRightDotColor))
                {
                    g.FillEllipse(db, pill.X + 6, pill.Y + 6, 6, 6);
                }
                Rectangle tr = new Rectangle(pill.X + 15, pill.Y, pill.Width - 18, pill.Height);
                TextRenderer.DrawText(
                    g, HudRightText, _hudFont, tr,
                    Color.FromArgb(236, 246, 255),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }

        private void PaintStereoVu(Graphics g, Rectangle canvas)
        {
            int topY = canvas.Bottom + 5;
            int leftX = canvas.X + 16;
            int barW = Math.Max(40, canvas.Width - 20);
            int barH = 6;
            int gap = 4;

            TextRenderer.DrawText(g, "L", _vuChannelFont, new Rectangle(canvas.X, topY - 2, 14, barH + 4), AeroTheme.TextMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, "R", _vuChannelFont, new Rectangle(canvas.X, topY + barH + gap - 2, 14, barH + 4), AeroTheme.TextMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            DrawVuBar(g, leftX, topY, barW, barH, _peakL, _holdL);
            DrawVuBar(g, leftX, topY + barH + gap, barW, barH, _peakR, _holdR);
        }

        private void DrawVuBar(Graphics g, int x, int y, int w, int h, float level, float hold)
        {
            const int segments = 44;
            float segGap = 2f;
            float segW = (w - segGap * (segments - 1)) / segments;
            if (segW < 2f) segW = 2f;

            int litCount = (int)Math.Round(level * segments);
            int holdIdx = hold > 0.02f ? Math.Min(segments - 1, (int)Math.Round(hold * (segments - 1))) : -1;

            for (int i = 0; i < segments; i++)
            {
                float sx = x + i * (segW + segGap);
                if (sx + segW > x + w + 1) break;

                float t = (float)i / (segments - 1);
                bool isLit = i < litCount;
                bool isHold = (i == holdIdx) && holdIdx >= litCount;

                SolidBrush brush;
                if (isLit)
                {
                    if (t < 0.55f) brush = _vuCyanBrush;
                    else if (t < 0.80f) brush = _vuEmeraldBrush;
                    else brush = _vuAmberBrush;
                }
                else if (isHold)
                {
                    if (t < 0.55f) brush = _vuCyanHoldBrush;
                    else if (t < 0.80f) brush = _vuEmeraldHoldBrush;
                    else brush = _vuAmberHoldBrush;
                }
                else
                {
                    brush = _vuDimBrush;
                }

                g.FillRectangle(brush, sx, y, segW, h);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_frameBmp != null)
                {
                    _frameBmp.Dispose();
                    _frameBmp = null;
                }
                if (_badgeFont != null) _badgeFont.Dispose();
                if (_effectFont != null) _effectFont.Dispose();
                if (_hudFont != null) _hudFont.Dispose();
                if (_vuChannelFont != null) _vuChannelFont.Dispose();
                if (_vuCyanBrush != null) _vuCyanBrush.Dispose();
                if (_vuEmeraldBrush != null) _vuEmeraldBrush.Dispose();
                if (_vuAmberBrush != null) _vuAmberBrush.Dispose();
                if (_vuCyanHoldBrush != null) _vuCyanHoldBrush.Dispose();
                if (_vuEmeraldHoldBrush != null) _vuEmeraldHoldBrush.Dispose();
                if (_vuAmberHoldBrush != null) _vuAmberHoldBrush.Dispose();
                if (_vuDimBrush != null) _vuDimBrush.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// Procedural 32x32 ARGB Frutiger Aero crystal-glass cursor set (Arrow + Hand)
    /// created via Win32 CreateIconIndirect with zero external .cur files and
    /// explicit HICON/HBITMAP cleanup.
    /// </summary>
    internal sealed class AeroCursorSet : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct ICONINFO
        {
            [MarshalAs(UnmanagedType.Bool)]
            public bool fIcon;
            public int xHotspot;
            public int yHotspot;
            public IntPtr hbmMask;
            public IntPtr hbmColor;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr CreateIconIndirect(ref ICONINFO piconinfo);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("gdi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeleteObject(IntPtr hObject);

        private IntPtr _hArrow;
        private IntPtr _hHand;
        private Cursor _arrow;
        private Cursor _hand;
        private bool _disposed;

        public Cursor Arrow
        {
            get { return _arrow != null ? _arrow : Cursors.Default; }
        }

        public Cursor Hand
        {
            get { return _hand != null ? _hand : Cursors.Hand; }
        }

        public bool HasCustomCursors
        {
            get { return _hArrow != IntPtr.Zero && _hHand != IntPtr.Zero; }
        }

        public AeroCursorSet()
        {
            CreateCursor(RenderArrowBitmap32(), 3, 2, out _hArrow, out _arrow);
            CreateCursor(RenderHandBitmap32(), 10, 3, out _hHand, out _hand);
        }

        private static void CreateCursor(Bitmap bmp32, int hotX, int hotY, out IntPtr hCursor, out Cursor cursor)
        {
            hCursor = IntPtr.Zero;
            cursor = null;
            if (bmp32 == null)
                return;

            IntPtr hColor = IntPtr.Zero;
            IntPtr hMask = IntPtr.Zero;
            try
            {
                hColor = bmp32.GetHbitmap(Color.FromArgb(0, 0, 0, 0));
                using (Bitmap maskBmp = new Bitmap(bmp32.Width, bmp32.Height, PixelFormat.Format32bppArgb))
                {
                    hMask = maskBmp.GetHbitmap(Color.FromArgb(0, 0, 0, 0));
                }

                ICONINFO info = new ICONINFO();
                info.fIcon = false;
                info.xHotspot = hotX;
                info.yHotspot = hotY;
                info.hbmMask = hMask;
                info.hbmColor = hColor;

                hCursor = CreateIconIndirect(ref info);
                if (hCursor != IntPtr.Zero)
                {
                    cursor = new Cursor(hCursor);
                }
            }
            catch
            {
                if (hCursor != IntPtr.Zero)
                {
                    DestroyIcon(hCursor);
                    hCursor = IntPtr.Zero;
                }
                cursor = null;
            }
            finally
            {
                if (hColor != IntPtr.Zero) DeleteObject(hColor);
                if (hMask != IntPtr.Zero) DeleteObject(hMask);
                bmp32.Dispose();
            }
        }

        private static Bitmap RenderSupersampled32(Action<Graphics> paint128)
        {
            using (Bitmap hi = new Bitmap(128, 128, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(hi))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.Clear(Color.Transparent);
                    paint128(g);
                }

                Bitmap dst = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(dst))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.Clear(Color.Transparent);
                    g.DrawImage(hi, new Rectangle(0, 0, 32, 32), new Rectangle(0, 0, 128, 128), GraphicsUnit.Pixel);
                }
                return dst;
            }
        }

        internal static Bitmap RenderArrowBitmap32()
        {
            return RenderSupersampled32(PaintArrow128);
        }

        internal static Bitmap RenderHandBitmap32()
        {
            return RenderSupersampled32(PaintHand128);
        }

        private static void PaintArrow128(Graphics g)
        {
            // Hotspot at (3, 2) in 32x32 => (12, 8) in 128x128
            PointF[] pts = new PointF[]
            {
                new PointF(12f, 8f),
                new PointF(12f, 98f),
                new PointF(35f, 77f),
                new PointF(51f, 114f),
                new PointF(67f, 107f),
                new PointF(51f, 71f),
                new PointF(84f, 71f)
            };

            using (GraphicsPath shape = new GraphicsPath())
            {
                shape.AddPolygon(pts);

                // Soft cyan outer crystal aura
                using (Pen glowWide = new Pen(Color.FromArgb(46, 72, 218, 255), 14f))
                using (Pen glowMid = new Pen(Color.FromArgb(74, 110, 232, 255), 8f))
                {
                    glowWide.LineJoin = LineJoin.Round;
                    glowMid.LineJoin = LineJoin.Round;
                    g.DrawPath(glowWide, shape);
                    g.DrawPath(glowMid, shape);
                }

                // Translucent Frutiger Aero ice-aqua to sapphire crystal body
                using (LinearGradientBrush body = new LinearGradientBrush(
                    new PointF(10f, 8f),
                    new PointF(76f, 114f),
                    Color.FromArgb(236, 198, 246, 255),
                    Color.FromArgb(228, 14, 96, 198)))
                {
                    ColorBlend cb = new ColorBlend(3);
                    cb.Colors = new Color[]
                    {
                        Color.FromArgb(242, 212, 250, 255),
                        Color.FromArgb(226, 46, 186, 255),
                        Color.FromArgb(230, 14, 84, 182)
                    };
                    cb.Positions = new float[] { 0f, 0.45f, 1f };
                    body.InterpolationColors = cb;
                    g.FillPath(body, shape);
                }

                // Clipped upper-left glass specular highlight & lower cyan caustic bounce
                GraphicsState state = g.Save();
                try
                {
                    g.SetClip(shape);

                    // Sharp diagonal glass facet reflection along upper-left edge
                    PointF[] facet = new PointF[]
                    {
                        new PointF(12f, 8f),
                        new PointF(12f, 86f),
                        new PointF(40f, 52f),
                        new PointF(78f, 66f)
                    };
                    using (LinearGradientBrush spec = new LinearGradientBrush(
                        new PointF(12f, 8f),
                        new PointF(64f, 68f),
                        Color.FromArgb(220, 255, 255, 255),
                        Color.FromArgb(18, 255, 255, 255)))
                    {
                        g.FillPolygon(spec, facet);
                    }

                    // Bottom aqua internal glow bounce
                    using (LinearGradientBrush bounce = new LinearGradientBrush(
                        new RectangleF(10f, 60f, 76f, 56f),
                        Color.FromArgb(0, 120, 245, 255),
                        Color.FromArgb(135, 130, 248, 255),
                        LinearGradientMode.Vertical))
                    {
                        g.FillRectangle(bounce, 10f, 60f, 76f, 56f);
                    }
                }
                finally
                {
                    g.Restore(state);
                }

                // Crisp dark-sapphire outer contour + bright ice-white inner rim
                using (Pen darkRim = new Pen(Color.FromArgb(225, 8, 30, 68), 6.2f))
                using (Pen lightRim = new Pen(Color.FromArgb(248, 224, 252, 255), 3.0f))
                {
                    darkRim.LineJoin = LineJoin.Round;
                    lightRim.LineJoin = LineJoin.Round;
                    g.DrawPath(darkRim, shape);
                    g.DrawPath(lightRim, shape);
                }
            }
        }

        private static void PaintHand128(Graphics g)
        {
            // Hotspot at (10, 3) in 32x32 => (40, 12) in 128x128 (index fingertip)
            using (GraphicsPath hand = new GraphicsPath())
            {
                // Index finger tip arc (centered at x=40, y=18, r=9)
                hand.AddArc(31f, 10f, 18f, 18f, 180f, 180f);
                // Down right side of index finger to middle knuckle
                hand.AddLine(49f, 19f, 49f, 46f);
                // Middle finger bump
                hand.AddArc(49f, 38f, 17f, 16f, 180f, 180f);
                // Ring finger bump
                hand.AddArc(66f, 42f, 16f, 16f, 180f, 180f);
                // Pinky finger bump
                hand.AddArc(82f, 48f, 15f, 16f, 180f, 180f);
                // Right palm side smoothly curving into wrist
                hand.AddBezier(97f, 56f, 99f, 82f, 91f, 102f, 80f, 114f);
                // Cuff bottom
                hand.AddLine(80f, 114f, 42f, 114f);
                // Left wrist curving up into thumb
                hand.AddBezier(42f, 114f, 34f, 100f, 24f, 92f, 14f, 75f);
                // Rounded thumb tip
                hand.AddArc(10f, 57f, 18f, 18f, 140f, 155f);
                // Thumb inner web up to index finger base
                hand.AddLine(25f, 59f, 31f, 65f);
                hand.AddLine(31f, 65f, 31f, 19f);
                hand.CloseFigure();

                // Soft cyan outer crystal aura
                using (Pen glowWide = new Pen(Color.FromArgb(46, 72, 218, 255), 14f))
                using (Pen glowMid = new Pen(Color.FromArgb(74, 110, 232, 255), 8f))
                {
                    glowWide.LineJoin = LineJoin.Round;
                    glowMid.LineJoin = LineJoin.Round;
                    g.DrawPath(glowWide, hand);
                    g.DrawPath(glowMid, hand);
                }

                // Translucent Frutiger Aero crystal-aqua body
                using (LinearGradientBrush body = new LinearGradientBrush(
                    new PointF(14f, 10f),
                    new PointF(92f, 116f),
                    Color.FromArgb(240, 206, 248, 255),
                    Color.FromArgb(228, 14, 92, 194)))
                {
                    ColorBlend cb = new ColorBlend(3);
                    cb.Colors = new Color[]
                    {
                        Color.FromArgb(242, 212, 250, 255),
                        Color.FromArgb(228, 46, 190, 255),
                        Color.FromArgb(230, 14, 84, 182)
                    };
                    cb.Positions = new float[] { 0f, 0.48f, 1f };
                    body.InterpolationColors = cb;
                    g.FillPath(body, hand);
                }

                // Clipped upper glass specular highlight & subtle finger creases
                GraphicsState state = g.Save();
                try
                {
                    g.SetClip(hand);

                    RectangleF glossRect = new RectangleF(10f, 10f, 88f, 56f);
                    using (LinearGradientBrush spec = new LinearGradientBrush(
                        glossRect,
                        Color.FromArgb(215, 255, 255, 255),
                        Color.FromArgb(14, 255, 255, 255),
                        LinearGradientMode.Vertical))
                    {
                        g.FillEllipse(spec, 16f, 6f, 74f, 66f);
                    }

                    using (LinearGradientBrush bounce = new LinearGradientBrush(
                        new RectangleF(24f, 76f, 74f, 40f),
                        Color.FromArgb(0, 120, 245, 255),
                        Color.FromArgb(135, 130, 248, 255),
                        LinearGradientMode.Vertical))
                    {
                        g.FillRectangle(bounce, 24f, 76f, 74f, 40f);
                    }

                    // Subtle etched glass finger crease lines for instant readability
                    using (Pen crease = new Pen(Color.FromArgb(155, 10, 48, 104), 3.4f))
                    {
                        crease.StartCap = LineCap.Round;
                        crease.EndCap = LineCap.Round;
                        g.DrawLine(crease, 49f, 46f, 49f, 68f);
                        g.DrawLine(crease, 66f, 49f, 66f, 71f);
                        g.DrawLine(crease, 82f, 55f, 82f, 74f);
                    }
                }
                finally
                {
                    g.Restore(state);
                }

                // Crisp dark-sapphire outer contour + bright ice-white inner highlight
                using (Pen darkRim = new Pen(Color.FromArgb(225, 8, 30, 68), 6.2f))
                using (Pen lightRim = new Pen(Color.FromArgb(248, 224, 252, 255), 3.0f))
                {
                    darkRim.LineJoin = LineJoin.Round;
                    lightRim.LineJoin = LineJoin.Round;
                    g.DrawPath(darkRim, hand);
                    g.DrawPath(lightRim, hand);
                }
            }
        }

        internal static Bitmap RenderPreviewBitmap()
        {
            Bitmap preview = new Bitmap(360, 176, PixelFormat.Format32bppArgb);
            using (Bitmap arrow = RenderArrowBitmap32())
            using (Bitmap hand = RenderHandBitmap32())
            using (Graphics g = Graphics.FromImage(preview))
            using (LinearGradientBrush bg = new LinearGradientBrush(
                new Rectangle(0, 0, preview.Width, preview.Height),
                AeroTheme.CanvasTop,
                AeroTheme.CanvasBottom,
                LinearGradientMode.Vertical))
            using (Font f = new Font("Segoe UI Semibold", 8.5f, FontStyle.Regular))
            using (Pen border = new Pen(AeroTheme.CardBorder, 1f))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillRectangle(bg, 0, 0, preview.Width, preview.Height);
                g.DrawRectangle(border, 0, 0, preview.Width - 1, preview.Height - 1);

                // 4x nearest-neighbor pixel zoom + 1x native side-by-side
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(arrow, new Rectangle(18, 28, 128, 128));
                g.DrawImage(hand, new Rectangle(194, 28, 128, 128));

                g.DrawImageUnscaled(arrow, 150, 122);
                g.DrawImageUnscaled(hand, 324, 122);

                TextRenderer.DrawText(g, "Aero Arrow (32x32, 4x + 1x)", f, new Rectangle(12, 6, 172, 20), AeroTheme.CyanGlow, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                TextRenderer.DrawText(g, "Aero Hand (32x32, 4x + 1x)", f, new Rectangle(188, 6, 168, 20), AeroTheme.CyanGlow, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            }
            return preview;
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;

            if (_arrow != null)
            {
                _arrow.Dispose();
                _arrow = null;
            }
            if (_hand != null)
            {
                _hand.Dispose();
                _hand = null;
            }
            if (_hArrow != IntPtr.Zero)
            {
                DestroyIcon(_hArrow);
                _hArrow = IntPtr.Zero;
            }
            if (_hHand != IntPtr.Zero)
            {
                DestroyIcon(_hHand);
                _hHand = IntPtr.Zero;
            }
        }
    }
}
