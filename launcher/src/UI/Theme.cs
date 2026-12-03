using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ClearSkyCoop.Launcher
{
    public enum IconType
    {
        None,
        Radar,
        Bolt,
        Gear,
        Wrench,
        Play,
        Refresh,
        Folder,
        Copy,
        User,
        Shield,
        Signal
    }

    // Plain, high-contrast visual system. Flat surfaces, muted accents,
    // no motion, no decorative textures. This is the single token layer.
    public static class Theme
    {
        // ---------- DPI ----------
        public static float Scale { get; private set; } = 1f;

        static Theme()
        {
            InitScale(96f);
        }

        public static void InitScale(float dpi)
        {
            float fallback = dpi > 0 ? dpi / 96f : 1f;
            string overrideValue = Environment.GetEnvironmentVariable("CLEARSKY_UI_SCALE");
            float parsed;
            if (float.TryParse(overrideValue, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out parsed) && parsed >= 0.5f && parsed <= 3f)
            {
                fallback = parsed;
            }
            Scale = Math.Max(0.5f, Math.Min(3f, fallback));
            BuildFonts();
        }

        public static int S(double value) { return (int)Math.Round(value * Scale); }
        public static float SF(double value) { return (float)(value * Scale); }
        public static Padding SP(int left, int top, int right, int bottom)
        {
            return new Padding(S(left), S(top), S(right), S(bottom));
        }
        public static Size SS(double w, double h) { return new Size(S(w), S(h)); }
        public static Point PT(double x, double y) { return new Point(S(x), S(y)); }

        public static void ScaleControlTree(Control root)
        {
            if (Scale == 1f) return;
            ScaleOne(root);
        }

        private static void ScaleOne(Control c)
        {
            c.Padding = ScalePadding(c.Padding);
            c.Margin = ScalePadding(c.Margin);
            if (!(c is Form))
            {
                c.Size = SS(c.Width, c.Height);
                if (c.Dock == DockStyle.None && !(c is TableLayoutPanel))
                    c.Location = PT(c.Location.X, c.Location.Y);
            }
            c.MinimumSize = new Size(S(c.MinimumSize.Width), S(c.MinimumSize.Height));
            if (c.MaximumSize.Width > 0 || c.MaximumSize.Height > 0)
                c.MaximumSize = new Size(c.MaximumSize.Width > 0 ? S(c.MaximumSize.Width) : 0,
                                         c.MaximumSize.Height > 0 ? S(c.MaximumSize.Height) : 0);

            TableLayoutPanel table = c as TableLayoutPanel;
            if (table != null)
            {
                foreach (ColumnStyle col in table.ColumnStyles)
                    if (col.SizeType == SizeType.Absolute) col.Width = SF(col.Width);
                foreach (RowStyle row in table.RowStyles)
                    if (row.SizeType == SizeType.Absolute) row.Height = SF(row.Height);
            }
            foreach (Control child in c.Controls) ScaleOne(child);
        }

        private static Padding ScalePadding(Padding p)
        {
            return new Padding(S(p.Left), S(p.Top), S(p.Right), S(p.Bottom));
        }

        // ---------- Palette ----------
        // Every text/background pair used below is >= 4.5:1.
        public static readonly Color BgRoot        = Color.FromArgb(14, 20, 24);
        public static readonly Color BgRail        = Color.FromArgb(18, 26, 32);
        public static readonly Color BgPanel       = Color.FromArgb(24, 35, 42);
        public static readonly Color BgPanelRaised = Color.FromArgb(32, 46, 55);
        public static readonly Color BgPanelHover  = Color.FromArgb(38, 55, 66);
        public static readonly Color BgHeader      = Color.FromArgb(16, 24, 32);
        public static readonly Color BgWell        = Color.FromArgb(10, 16, 20);

        public static readonly Color Line          = Color.FromArgb(44, 62, 73);
        public static readonly Color LineStrong    = Color.FromArgb(74, 100, 115);
        public static readonly Color LineSoft      = Color.FromArgb(28, 40, 48);
        public static readonly Color EdgeLight     = Color.FromArgb(109, 135, 149);

        public static readonly Color Ink           = Color.FromArgb(233, 240, 242);
        public static readonly Color InkDim        = Color.FromArgb(184, 200, 206);
        public static readonly Color InkFaint      = Color.FromArgb(139, 160, 170);

        public static readonly Color AccentSignal      = Color.FromArgb(127, 179, 204);
        public static readonly Color AccentSignalHi    = Color.FromArgb(169, 207, 224);
        public static readonly Color AccentSignalDim   = Color.FromArgb(62, 102, 122);
        public static readonly Color AccentHazard      = Color.FromArgb(201, 164, 76);
        public static readonly Color AccentHazardHi    = Color.FromArgb(224, 196, 126);
        public static readonly Color AccentHazardDim   = Color.FromArgb(107, 88, 44);
        public static readonly Color AccentAlert       = Color.FromArgb(201, 116, 99);
        public static readonly Color AccentAlertHi     = Color.FromArgb(227, 155, 139);
        public static readonly Color AccentAlertDim    = Color.FromArgb(107, 58, 50);
        public static readonly Color AccentOlive       = Color.FromArgb(143, 167, 143);
        public static readonly Color AccentOliveDim    = Color.FromArgb(74, 90, 74);
        public static readonly Color OnAccent          = Color.FromArgb(11, 18, 22);

        // Compatibility aliases retained so logic and harnesses stay unchanged.
        public static readonly Color BgDarkest       = BgRoot;
        public static readonly Color BgSidebar       = BgRail;
        public static readonly Color BgCard          = BgPanel;
        public static readonly Color BgCardElevated  = BgPanelRaised;
        public static readonly Color BgCardHover     = BgPanelHover;
        public static readonly Color BgInput         = BgWell;
        public static readonly Color Border          = Line;
        public static readonly Color BorderLight     = LineStrong;
        public static readonly Color BorderFocus     = AccentSignal;
        public static readonly Color AccentAmber      = AccentHazard;
        public static readonly Color AccentAmberHi    = AccentHazardHi;
        public static readonly Color AccentAmberDim   = AccentHazardDim;
        public static readonly Color AccentCyan       = AccentSignal;
        public static readonly Color AccentCyanDark   = AccentSignalDim;
        public static readonly Color AccentCyanHover  = AccentSignalHi;
        public static readonly Color AccentGreen      = AccentSignal;
        public static readonly Color AccentGreenDark  = AccentSignalDim;
        public static readonly Color AccentGreenHover = AccentSignalHi;
        public static readonly Color AccentRust       = AccentAlert;
        public static readonly Color AccentRustHi     = AccentAlertHi;
        public static readonly Color AccentRed        = AccentAlert;
        public static readonly Color AccentRedHover   = AccentAlertHi;

        public static readonly Color TextPrimary   = Ink;
        public static readonly Color TextSecondary = InkDim;
        public static readonly Color TextMuted     = InkFaint;
        public static Font FontAppTitle { get { return FontWordmark; } }

        // ---------- Typography ----------
        public static Font FontDisplay, FontWordmark, FontTitle, FontSubtitle;
        public static Font FontRegular, FontRegularBold, FontSmall, FontSmallBold;
        public static Font FontBadge, FontHeroBtn, FontMono, FontMonoBold, FontMonoSmall, FontMicro;

        private static void BuildFonts()
        {
            FontDisplay    = new Font("Segoe UI Semibold", 18f * Scale, FontStyle.Regular);
            FontWordmark   = new Font("Segoe UI Semibold", 15f * Scale, FontStyle.Regular);
            FontTitle      = new Font("Segoe UI Semibold", 15f * Scale, FontStyle.Regular);
            FontSubtitle   = new Font("Segoe UI", 11f * Scale, FontStyle.Regular);
            FontRegular    = new Font("Segoe UI", 9.5f * Scale, FontStyle.Regular);
            FontRegularBold = new Font("Segoe UI Semibold", 9.5f * Scale, FontStyle.Regular);
            FontSmall      = new Font("Segoe UI", 9f * Scale, FontStyle.Regular);
            FontSmallBold  = new Font("Segoe UI Semibold", 9f * Scale, FontStyle.Regular);
            FontBadge      = new Font("Segoe UI Semibold", 8.5f * Scale, FontStyle.Regular);
            FontHeroBtn    = new Font("Segoe UI Semibold", 12f * Scale, FontStyle.Regular);
            FontMono       = new Font("Consolas", 9f * Scale, FontStyle.Regular);
            FontMonoBold   = new Font("Consolas", 9f * Scale, FontStyle.Bold);
            FontMonoSmall  = new Font("Consolas", 8.5f * Scale, FontStyle.Regular);
            FontMicro      = new Font("Segoe UI", 8f * Scale, FontStyle.Regular);
        }

        // ---------- Drawing primitives ----------
        // Flat rectangles with a small corner radius; no cut metal or textures.
        public static GraphicsPath CreateClippedPath(Rectangle rect, int cut)
        {
            GraphicsPath path = new GraphicsPath();
            int r = Math.Max(0, Math.Min(S(cut), Math.Min(rect.Width, rect.Height) / 4));
            if (r <= 0)
            {
                path.AddRectangle(rect);
                return path;
            }
            path.AddArc(rect.Left, rect.Top, r * 2, r * 2, 180, 90);
            path.AddArc(rect.Right - r * 2, rect.Top, r * 2, r * 2, 270, 90);
            path.AddArc(rect.Right - r * 2, rect.Bottom - r * 2, r * 2, r * 2, 0, 90);
            path.AddArc(rect.Left, rect.Bottom - r * 2, r * 2, r * 2, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static GraphicsPath CreateRoundedPath(Rectangle rect, int radius)
        {
            return CreateClippedPath(rect, radius);
        }

        public static void DrawPlate(Graphics g, Rectangle rect, Color fill, Color edge, int cut)
        {
            using (GraphicsPath path = CreateClippedPath(rect, cut))
            using (SolidBrush brush = new SolidBrush(fill))
            {
                g.FillPath(brush, path);
                if (edge.A > 0)
                    using (Pen pen = new Pen(edge, SF(1))) g.DrawPath(pen, path);
            }
        }

        // Kept for API compatibility; renders a plain solid strip.
        public static void DrawHazardBand(Graphics g, Rectangle rect, Color a, Color b, int pitch)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;
            using (SolidBrush brush = new SolidBrush(b)) g.FillRectangle(brush, rect);
        }

        // Kept for API compatibility. Decorative marks are intentionally omitted.
        public static void DrawRivet(Graphics g, Point p) { }
        public static void DrawScanlines(Graphics g, Rectangle rect, int step, Color color) { }
        public static void DrawGrid(Graphics g, Rectangle rect, int cell, Color color) { }

        // Plain text, no artificial letter spacing.
        public static void DrawTracked(Graphics g, string text, Font font, Color color, int x, int y, int tracking)
        {
            if (string.IsNullOrEmpty(text)) return;
            using (SolidBrush brush = new SolidBrush(color)) g.DrawString(text, font, brush, x, y);
        }

        public static int TrackedWidth(Graphics g, string text, Font font, int tracking)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            return (int)Math.Ceiling(g.MeasureString(text, font).Width);
        }

        public static void DrawLed(Graphics g, Rectangle r, Color color, bool filled)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (SolidBrush brush = new SolidBrush(filled ? color : LineStrong))
                g.FillEllipse(brush, r);
            using (Pen pen = new Pen(BgWell, SF(1))) g.DrawEllipse(pen, r);
        }

        public static void DrawBadge(Graphics g, string text, int x, int y, Color bgColor, Color textColor)
        {
            SizeF size = g.MeasureString(text, FontBadge);
            Rectangle rect = new Rectangle(x, y, (int)Math.Ceiling(size.Width) + S(16),
                                           (int)Math.Ceiling(size.Height) + S(8));
            DrawPlate(g, rect, bgColor, Line, 2);
            using (SolidBrush brush = new SolidBrush(textColor))
                g.DrawString(text, FontBadge, brush, x + S(8), y + S(4));
        }

        // Simple identity mark: tile with "CS" and a single status dot.
        public static void DrawBeaconMark(Graphics g, Rectangle bounds, Color? tint = null)
        {
            Color active = tint ?? AccentSignal;
            DrawPlate(g, bounds, BgPanelRaised, LineStrong, 2);
            using (SolidBrush text = new SolidBrush(Ink))
            {
                using (StringFormat sf = new StringFormat
                {
                    Alignment = StringAlignment.Center,
                    LineAlignment = StringAlignment.Center
                })
                {
                    g.DrawString("CS", FontMicro, text, bounds, sf);
                }
            }
            int dot = Math.Max(S(3), 2);
            using (SolidBrush dotBrush = new SolidBrush(active))
            {
                g.FillEllipse(dotBrush,
                    bounds.Right - dot - S(2), bounds.Bottom - dot - S(2), dot, dot);
            }
        }

        public static void DrawVectorIcon(Graphics g, IconType icon, Rectangle rect, Color color)
        {
            if (icon == IconType.None) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int cx = rect.X + rect.Width / 2;
            int cy = rect.Y + rect.Height / 2;
            using (Pen pen = new Pen(color, Math.Max(SF(1), SF(rect.Height * 0.08f))))
            using (SolidBrush brush = new SolidBrush(color))
            {
                switch (icon)
                {
                    case IconType.Radar:
                        g.DrawRectangle(pen, cx - S(6), cy - S(6), S(12), S(12));
                        g.DrawLine(pen, cx - S(6), cy + S(2), cx, cy - S(3));
                        g.DrawLine(pen, cx, cy - S(3), cx + S(6), cy + S(3));
                        break;
                    case IconType.Bolt:
                        g.FillPolygon(brush, new[] {
                            new Point(cx + S(1), cy - S(7)), new Point(cx - S(5), cy + S(1)),
                            new Point(cx - S(1), cy + S(1)), new Point(cx - S(2), cy + S(7)),
                            new Point(cx + S(5), cy - S(1)), new Point(cx + S(1), cy - S(1)) });
                        break;
                    case IconType.Gear:
                        g.DrawRectangle(pen, cx - S(5), cy - S(5), S(10), S(10));
                        g.DrawRectangle(pen, cx - S(2), cy - S(2), S(4), S(4));
                        break;
                    case IconType.Wrench:
                        g.DrawLine(pen, cx - S(6), cy + S(6), cx + S(4), cy - S(4));
                        g.DrawRectangle(pen, cx + S(3), cy - S(8), S(5), S(5));
                        break;
                    case IconType.Play:
                        g.FillPolygon(brush, new[] {
                            new Point(cx - S(4), cy - S(6)), new Point(cx + S(6), cy),
                            new Point(cx - S(4), cy + S(6)) });
                        break;
                    case IconType.Refresh:
                        g.DrawArc(pen, cx - S(6), cy - S(6), S(12), S(12), 35, 280);
                        g.FillPolygon(brush, new[] {
                            new Point(cx + S(3), cy - S(8)), new Point(cx + S(7), cy - S(3)),
                            new Point(cx + S(1), cy - S(3)) });
                        break;
                    case IconType.Folder:
                        g.DrawRectangle(pen, cx - S(7), cy - S(3), S(14), S(10));
                        g.DrawLine(pen, cx - S(7), cy - S(3), cx - S(3), cy - S(7));
                        break;
                    case IconType.Copy:
                        g.DrawRectangle(pen, cx - S(6), cy - S(6), S(8), S(9));
                        g.DrawRectangle(pen, cx - S(2), cy - S(2), S(8), S(9));
                        break;
                    case IconType.User:
                        g.DrawRectangle(pen, cx - S(3), cy - S(7), S(6), S(6));
                        g.DrawArc(pen, cx - S(7), cy, S(14), S(11), 190, 160);
                        break;
                    case IconType.Shield:
                        g.DrawPolygon(pen, new[] {
                            new Point(cx, cy - S(7)), new Point(cx + S(6), cy - S(4)),
                            new Point(cx + S(5), cy + S(3)), new Point(cx, cy + S(7)),
                            new Point(cx - S(5), cy + S(3)), new Point(cx - S(6), cy - S(4)) });
                        break;
                    case IconType.Signal:
                        g.FillRectangle(brush, cx - S(2), cy + S(3), S(4), S(4));
                        g.DrawArc(pen, cx - S(5), cy - S(1), S(10), S(10), 225, 90);
                        g.DrawArc(pen, cx - S(8), cy - S(5), S(16), S(16), 225, 90);
                        break;
                }
            }
        }
    }
}
