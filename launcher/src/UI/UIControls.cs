using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace ClearSkyCoop.Launcher
{
    public enum ButtonVariant
    {
        PrimaryCyan,
        PrimaryGreen,
        Secondary,
        Danger,
        Nav
    }

    internal static class ControlPaintKit
    {
        public static void FocusRing(Graphics g, Rectangle rect, bool visible)
        {
            if (!visible) return;
            int inset = Math.Max(1, Theme.S(2));
            Rectangle r = new Rectangle(rect.X + inset, rect.Y + inset,
                Math.Max(1, rect.Width - inset * 2), Math.Max(1, rect.Height - inset * 2));
            using (Pen halo = new Pen(Theme.BgWell, Theme.SF(2)))
                g.DrawRectangle(halo, r);
            using (Pen pen = new Pen(Theme.Ink, Theme.SF(1.5f)))
                g.DrawRectangle(pen, r);
        }

        public static void Bevel(Graphics g, Rectangle rect)
        {
            using (Pen pen = new Pen(Theme.EdgeLight, Theme.SF(1)))
                g.DrawLine(pen, rect.Left + 2, rect.Top + 1, rect.Right - 3, rect.Top + 1);
        }

        public static void HazardWedge(Graphics g, Rectangle rect) { }
    }

    public class ModernButton : Button
    {
        private bool _hovered;
        private bool _pressed;
        private bool _activeNav;

        public ButtonVariant Variant { get; set; }
        public IconType Icon { get; set; }
        public int BorderRadius { get; set; }
        public string SubText { get; set; }
        public string BadgeText { get; set; }

        public bool IsActiveNav
        {
            get { return _activeNav; }
            set { _activeNav = value; Invalidate(); }
        }

        public ModernButton()
        {
            Variant = ButtonVariant.Secondary;
            Icon = IconType.None;
            BorderRadius = 2;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            Font = Theme.FontRegularBold;
            ForeColor = Theme.Ink;
            Height = Theme.S(34);
            UseMnemonic = false;
        }

        protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hovered = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _pressed = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            Color parentBg = Parent != null ? Parent.BackColor : Theme.BgPanel;
            using (SolidBrush clear = new SolidBrush(parentBg)) g.FillRectangle(clear, ClientRectangle);

            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            Color fill = Theme.BgPanelRaised;
            Color edge = Theme.LineStrong;
            Color text = Theme.Ink;
            Color accent = Theme.AccentSignal;
            bool subtleText = false;

            switch (Variant)
            {
                case ButtonVariant.PrimaryCyan:
                    fill = _pressed ? Theme.AccentSignalDim : (_hovered ? Theme.AccentSignalHi : Theme.AccentSignal);
                    edge = Theme.AccentSignalHi;
                    text = _pressed ? Theme.Ink : Theme.OnAccent;
                    accent = text;
                    break;
                case ButtonVariant.PrimaryGreen:
                    fill = _pressed ? Theme.AccentHazardDim : (_hovered ? Theme.AccentHazardHi : Theme.AccentHazard);
                    edge = Theme.AccentHazardHi;
                    text = _pressed ? Theme.Ink : Theme.OnAccent;
                    accent = text;
                    break;
                case ButtonVariant.Danger:
                    fill = _hovered ? Theme.AccentAlertDim : Theme.BgHeader;
                    edge = Theme.AccentAlert;
                    text = Theme.AccentAlertHi;
                    accent = Theme.AccentAlertHi;
                    break;
                case ButtonVariant.Nav:
                    fill = _activeNav ? Theme.BgPanelRaised : (_hovered ? Theme.BgPanelHover : Color.Transparent);
                    edge = Color.Transparent;
                    accent = _activeNav ? Theme.AccentSignal : Theme.InkFaint;
                    text = _activeNav ? Theme.Ink : Theme.InkDim;
                    subtleText = true;
                    break;
                default:
                    fill = _pressed ? Theme.BgWell : (_hovered ? Theme.BgPanelHover : Theme.BgPanelRaised);
                    edge = _hovered ? Theme.LineStrong : Theme.Line;
                    text = _hovered ? Theme.Ink : Theme.InkDim;
                    accent = Theme.InkDim;
                    break;
            }

            if (!Enabled)
            {
                fill = Theme.BgHeader;
                edge = Theme.Line;
                accent = Theme.InkFaint;
                text = Theme.InkFaint;
            }

            if (fill != Color.Transparent)
                Theme.DrawPlate(g, rect, fill, edge, BorderRadius);

            if (Variant == ButtonVariant.Nav && _activeNav)
            {
                using (SolidBrush marker = new SolidBrush(Theme.AccentSignal))
                    g.FillRectangle(marker, 0, Theme.S(8), Theme.S(3), Height - Theme.S(16));
            }

            int iconSize = Theme.S(15);
            int textX = 0;
            if (Variant == ButtonVariant.Nav)
            {
                textX = Theme.S(38);
                if (Icon != IconType.None)
                    Theme.DrawVectorIcon(g, Icon,
                        new Rectangle(Theme.S(12), (Height - iconSize) / 2, iconSize, iconSize), accent);
            }
            else if (Icon != IconType.None)
            {
                SizeF measured = g.MeasureString(Text, Font);
                int content = iconSize + Theme.S(8) + (int)measured.Width;
                int start = Math.Max(Theme.S(8), (Width - content) / 2);
                Theme.DrawVectorIcon(g, Icon,
                    new Rectangle(start, (Height - iconSize) / 2, iconSize, iconSize), accent);
                textX = start + iconSize + Theme.S(8);
            }

            using (StringFormat sf = new StringFormat
            {
                Alignment = (Variant == ButtonVariant.Nav || Icon != IconType.None) ? StringAlignment.Near : StringAlignment.Center,
                LineAlignment = StringAlignment.Center
            })
            {
                int reserve = string.IsNullOrEmpty(BadgeText) ? 0 : Theme.S(40);
                Rectangle textRect = new Rectangle(textX, 0,
                    Math.Max(Theme.S(8), Width - textX - reserve), Height);
                using (SolidBrush textBrush = new SolidBrush(text))
                    g.DrawString(Text, Font, textBrush, textRect, sf);
            }

            if (!string.IsNullOrEmpty(BadgeText))
            {
                SizeF badgeSize = g.MeasureString(BadgeText, Theme.FontSmall);
                int bw = (int)Math.Ceiling(badgeSize.Width) + Theme.S(12);
                int bx = Width - bw - Theme.S(8);
                int by = (Height - Theme.S(18)) / 2;
                Theme.DrawPlate(g, new Rectangle(bx, by, bw, Theme.S(18)),
                    Theme.BgHeader, Theme.Line, 2);
                using (SolidBrush bt = new SolidBrush(subtleText ? Theme.InkFaint : text))
                    g.DrawString(BadgeText, Theme.FontSmall, bt, bx + Theme.S(6), by + Theme.S(2));
            }

            ControlPaintKit.FocusRing(g, rect, Focused && ShowFocusCues);
        }
    }

    public class ModernCard : Panel
    {
        private string _title = "";
        private string _subtitle = "";
        private string _headerTag = "";

        public string Title
        {
            get { return _title; }
            set { _title = value; UpdateHeaderPadding(); Invalidate(); }
        }
        public string Subtitle
        {
            get { return _subtitle; }
            set { _subtitle = value; UpdateHeaderPadding(); Invalidate(); }
        }
        public string HeaderTag
        {
            get { return _headerTag; }
            set { _headerTag = value; Invalidate(); }
        }
        public int BorderRadius { get; set; }
        public Color BorderColor { get; set; }
        public Color CardBackground { get; set; }
        public Color TopAccentColor { get; set; }
        public bool ShowCornerReticles { get; set; }

        public int HeaderHeight
        {
            get
            {
                if (!string.IsNullOrEmpty(_subtitle)) return 46;
                if (!string.IsNullOrEmpty(_title)) return 30;
                return 10;
            }
        }

        public ModernCard()
        {
            BorderRadius = 2;
            BorderColor = Theme.Line;
            CardBackground = Theme.BgPanel;
            TopAccentColor = Color.Transparent;
            ShowCornerReticles = false;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.BgPanel;
            UpdateHeaderPadding();
        }

        private void UpdateHeaderPadding()
        {
            Padding = Theme.SP(16, HeaderHeight, 16, 12);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color outer = Parent != null ? Parent.BackColor : Theme.BgRoot;
            using (SolidBrush bg = new SolidBrush(outer)) e.Graphics.FillRectangle(bg, ClientRectangle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            Theme.DrawPlate(g, rect, CardBackground, BorderColor, BorderRadius);

            int hh = Theme.S(HeaderHeight);
            if (!string.IsNullOrEmpty(_title) && hh > 4)
            {
                using (SolidBrush strip = new SolidBrush(Theme.BgHeader))
                    g.FillRectangle(strip, 1, 1, Width - 3, hh - 1);
                using (Pen rule = new Pen(Theme.Line, Theme.SF(1)))
                    g.DrawLine(rule, 1, hh, Width - 2, hh);

                if (TopAccentColor != Color.Transparent)
                {
                    using (SolidBrush bar = new SolidBrush(TopAccentColor))
                        g.FillRectangle(bar, 1, 1, Theme.S(3), hh - 1);
                }

                using (SolidBrush title = new SolidBrush(Theme.Ink))
                    g.DrawString(_title, Theme.FontRegularBold, title, Theme.S(14), Theme.S(8));

                if (!string.IsNullOrEmpty(_subtitle))
                {
                    using (SolidBrush sub = new SolidBrush(Theme.InkDim))
                        g.DrawString(_subtitle, Theme.FontSmall, sub, Theme.S(14), Theme.S(26));
                }
                if (!string.IsNullOrEmpty(_headerTag))
                {
                    SizeF tagSize = g.MeasureString(_headerTag, Theme.FontMicro);
                    using (SolidBrush tag = new SolidBrush(Theme.InkFaint))
                        g.DrawString(_headerTag, Theme.FontMicro, tag,
                            Width - tagSize.Width - Theme.S(14), Theme.S(9));
                }
            }
        }
    }

    public class ModernTextBox : UserControl
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);
        private const int EM_SETCUEBANNER = 0x1501;

        private TextBox _innerBox;
        private bool _focused;
        private string _placeholder = "";

        public string Placeholder
        {
            get { return _placeholder; }
            set
            {
                _placeholder = value ?? "";
                ApplyCueBanner();
                Invalidate();
            }
        }
        public new string AccessibleName
        {
            get { return base.AccessibleName; }
            set { base.AccessibleName = value; if (_innerBox != null) _innerBox.AccessibleName = value; }
        }
        public bool UseMonospace
        {
            get { return _innerBox != null && _innerBox.Font.Name == Theme.FontMono.Name; }
            set { if (_innerBox != null) _innerBox.Font = value ? Theme.FontMono : Theme.FontRegular; }
        }
        public override string Text
        {
            get { return _innerBox.Text; }
            set { _innerBox.Text = value; Invalidate(); }
        }
        public new event EventHandler TextChanged;
        public new event KeyEventHandler KeyDown;
        public new event KeyEventHandler KeyUp;
        public new event KeyPressEventHandler KeyPress;
        public new event EventHandler Leave;

        public new bool Focus() { return _innerBox != null ? _innerBox.Focus() : base.Focus(); }
        public void SelectAll() { if (_innerBox != null) _innerBox.SelectAll(); }

        private void ApplyCueBanner()
        {
            if (_innerBox != null && _innerBox.IsHandleCreated)
                SendMessage(_innerBox.Handle, EM_SETCUEBANNER, IntPtr.Zero, _placeholder ?? "");
        }

        public ModernTextBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Theme.BgWell;
            Height = Theme.S(34);
            Padding = Theme.SP(8, 7, 8, 7);
            _innerBox = new TextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = Theme.BgWell,
                ForeColor = Theme.Ink,
                Font = Theme.FontRegular,
                Dock = DockStyle.Fill
            };
            _innerBox.HandleCreated += (s, e) => ApplyCueBanner();
            _innerBox.GotFocus += (s, e) =>
            {
                _focused = true;
                if (!string.IsNullOrEmpty(base.AccessibleName)) _innerBox.AccessibleName = base.AccessibleName;
                Invalidate();
            };
            _innerBox.LostFocus += (s, e) => { _focused = false; Invalidate(); };
            _innerBox.Leave += (s, e) => { if (Leave != null) Leave(this, e); };
            _innerBox.TextChanged += (s, e) => { if (TextChanged != null) TextChanged(this, e); Invalidate(); };
            _innerBox.KeyDown += (s, e) => { if (KeyDown != null) KeyDown(this, e); };
            _innerBox.KeyUp += (s, e) => { if (KeyUp != null) KeyUp(this, e); };
            _innerBox.KeyPress += (s, e) => { if (KeyPress != null) KeyPress(this, e); };
            Controls.Add(_innerBox);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (_innerBox != null && !string.IsNullOrEmpty(base.AccessibleName))
                _innerBox.AccessibleName = base.AccessibleName;
            ApplyCueBanner();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color outer = Parent != null ? Parent.BackColor : Theme.BgPanel;
            using (SolidBrush bg = new SolidBrush(outer)) e.Graphics.FillRectangle(bg, ClientRectangle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            Theme.DrawPlate(g: e.Graphics, rect: rect, fill: Theme.BgWell,
                edge: _focused ? Theme.AccentSignalHi : Theme.Line, cut: 2);
            base.OnPaint(e);
        }
    }

    // Plain on/off switch with a readable text state.
    public class TacticalToggle : Control
    {
        private bool _checked;
        private bool _hovered;

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked != value)
                {
                    _checked = value;
                    Invalidate();
                    if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
                }
            }
        }
        public Color AccentColor { get; set; }
        public event EventHandler CheckedChanged;

        public TacticalToggle()
        {
            AccentColor = Theme.AccentSignal;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.CheckButton;
            Height = Theme.S(28);
            Cursor = Cursors.Hand;
            Font = Theme.FontSmall;
            ForeColor = Theme.InkDim;
            BackColor = Theme.BgPanel;
        }

        protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e) { Focus(); Checked = !Checked; base.OnClick(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                Checked = !Checked;
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            base.OnKeyDown(e);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            Color parentBg = Parent != null ? Parent.BackColor : Theme.BgPanel;
            using (SolidBrush clear = new SolidBrush(parentBg)) g.FillRectangle(clear, ClientRectangle);

            int tw = Theme.S(36), th = Theme.S(18);
            Rectangle track = new Rectangle(Theme.S(4), (Height - th) / 2, tw, th);
            Theme.DrawPlate(g, track, _checked ? AccentColor : Theme.BgWell,
                _hovered || Focused ? Theme.AccentSignal : Theme.LineStrong, 2);

            string state = _checked ? "ON" : "OFF";
            using (StringFormat sf = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center
            })
            using (SolidBrush st = new SolidBrush(_checked ? Theme.OnAccent : Theme.InkFaint))
                g.DrawString(state, Theme.FontMicro, st, track, sf);

            using (SolidBrush text = new SolidBrush(_hovered || Focused ? Theme.Ink : Theme.InkDim))
            {
                using (StringFormat sf = new StringFormat { LineAlignment = StringAlignment.Center })
                    g.DrawString(Text, Font, text,
                        new Rectangle(track.Right + Theme.S(10), 0, Math.Max(0, Width - track.Right - Theme.S(14)), Height), sf);
            }
            ControlPaintKit.FocusRing(g, new Rectangle(0, 0, Width - 1, Height - 1), Focused && ShowFocusCues);
        }
    }

    // Numeric well with focusable -/+ buttons for keyboard and UIA parity.
    public class TacticalPortStepper : UserControl
    {
        private TextBox _tbPort;
        private ModernButton _btnMinus;
        private ModernButton _btnPlus;
        private int _value = 27016, _min = 1024, _max = 65535;
        private bool _boxFocused;

        public new string AccessibleName
        {
            get { return base.AccessibleName; }
            set { base.AccessibleName = value; if (_tbPort != null) _tbPort.AccessibleName = value; }
        }
        public int Minimum { get { return _min; } set { _min = value; } }
        public int Maximum { get { return _max; } set { _max = value; } }
        public int Value
        {
            get { return _value; }
            set
            {
                int clamped = Math.Max(_min, Math.Min(_max, value));
                if (_value != clamped)
                {
                    _value = clamped;
                    if (_tbPort != null && _tbPort.Text != _value.ToString()) _tbPort.Text = _value.ToString();
                    Invalidate();
                    if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
                }
                else if (_tbPort != null && _tbPort.Text != _value.ToString()) _tbPort.Text = _value.ToString();
            }
        }
        public event EventHandler ValueChanged;

        private static ModernButton CreateStepButton(string text, string accName, DockStyle dock)
        {
            return new ModernButton
            {
                Text = text,
                AccessibleName = accName,
                Dock = dock,
                Width = Theme.S(30),
                BorderRadius = 0,
                Variant = ButtonVariant.Secondary,
                Font = Theme.FontMonoBold,
                TabStop = true
            };
        }

        public TacticalPortStepper()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Size = Theme.SS(142, 32);
            BackColor = Theme.BgWell;
            Padding = new Padding(1);

            _btnMinus = CreateStepButton("-", "Decrease port", DockStyle.Left);
            _btnMinus.Click += (s, e) => Value = _value - 1;

            _btnPlus = CreateStepButton("+", "Increase port", DockStyle.Right);
            _btnPlus.Click += (s, e) => Value = _value + 1;

            Panel center = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.BgWell,
                Padding = Theme.SP(4, 6, 4, 6)
            };

            _tbPort = new TextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = Theme.BgWell,
                ForeColor = Theme.Ink,
                Font = Theme.FontMonoBold,
                TextAlign = HorizontalAlignment.Center,
                Text = _value.ToString(),
                Dock = DockStyle.Fill
            };
            _tbPort.GotFocus += (s, e) => { _boxFocused = true; Invalidate(); };
            _tbPort.LostFocus += (s, e) => { _boxFocused = false; CommitText(); Invalidate(); };
            _tbPort.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { CommitText(); e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Up) { Value = _value + 1; e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Down) { Value = _value - 1; e.SuppressKeyPress = true; }
            };
            center.Controls.Add(_tbPort);

            Controls.Add(center);
            Controls.Add(_btnMinus);
            Controls.Add(_btnPlus);
        }

        private void CommitText()
        {
            int parsed;
            if (int.TryParse(_tbPort.Text.Trim(), out parsed)) Value = parsed;
            else _tbPort.Text = _value.ToString();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color bg = Parent != null ? Parent.BackColor : Theme.BgPanel;
            using (SolidBrush b = new SolidBrush(bg)) e.Graphics.FillRectangle(b, ClientRectangle);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            Theme.DrawPlate(e.Graphics, rect, Theme.BgWell, _boxFocused ? Theme.AccentSignalHi : Theme.Line, 2);
        }
    }

    // Stamped readout: single label and value, exposed to UIA via Text/AccessibleName.
    public class StatusReadout : Control
    {
        private string _caption = "";
        private string _value = "";

        public Color LedColor { get; set; }
        public bool LedOn { get; set; }
        public string Caption
        {
            get { return _caption; }
            set { _caption = value ?? ""; SyncAccessibleText(); Invalidate(); }
        }
        public string Value
        {
            get { return _value; }
            set { _value = value ?? ""; SyncAccessibleText(); Invalidate(); }
        }

        private void SyncAccessibleText()
        {
            string combined = string.IsNullOrEmpty(_caption) ? _value : (_caption + ": " + _value);
            base.Text = combined;
            AccessibleName = combined;
        }

        public StatusReadout()
        {
            LedColor = Theme.AccentSignal;
            LedOn = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Height = Theme.S(42);
            BackColor = Theme.BgPanel;
            Font = Theme.FontMonoSmall;
            ForeColor = Theme.Ink;
            AccessibleRole = AccessibleRole.StaticText;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using (SolidBrush bg = new SolidBrush(BackColor)) e.Graphics.FillRectangle(bg, ClientRectangle);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            using (SolidBrush cap = new SolidBrush(Theme.InkDim))
                g.DrawString(_caption, Theme.FontMicro, cap, Theme.S(8), Theme.S(2));
            using (SolidBrush val = new SolidBrush(LedOn ? Theme.Ink : Theme.InkDim))
                g.DrawString(_value, Font, val, Theme.S(8), Theme.S(20));
            using (Pen rule = new Pen(Theme.Line, Theme.SF(1)))
                g.DrawLine(rule, Theme.S(8), Height - 1, Width - 1, Height - 1);
        }
    }

    // Flat status tag. AccentColor controls the left marker only.
    public class StatusPillBadge : Control
    {
        public Color AccentColor { get; set; }
        public Color FillColor { get; set; }

        public StatusPillBadge()
        {
            AccentColor = Theme.AccentSignal;
            FillColor = Theme.BgHeader;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AutoSize = true;
            Font = Theme.FontSmall;
            ForeColor = Theme.Ink;
            BackColor = Theme.BgHeader;
            Height = Theme.S(26);
            Margin = Theme.SP(0, 4, 8, 0);
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            using (Graphics g = CreateGraphics())
            {
                int w = (int)Math.Ceiling(g.MeasureString(Text, Font).Width) + Theme.S(28);
                return new Size(Math.Max(Theme.S(90), w), Theme.S(26));
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color parent = Parent != null ? Parent.BackColor : Theme.BgHeader;
            using (SolidBrush bg = new SolidBrush(parent)) e.Graphics.FillRectangle(bg, ClientRectangle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Theme.DrawPlate(g, r, FillColor, Theme.Line, 2);
            using (SolidBrush marker = new SolidBrush(AccentColor))
                g.FillRectangle(marker, 0, Theme.S(4), Theme.S(3), Height - Theme.S(8));
            using (SolidBrush text = new SolidBrush(Theme.Ink))
            {
                using (StringFormat sf = new StringFormat { LineAlignment = StringAlignment.Center })
                    g.DrawString(Text ?? "", Font, text,
                        new Rectangle(Theme.S(10), 0, Width - Theme.S(14), Height), sf);
            }
            ControlPaintKit.FocusRing(g, r, Focused && ShowFocusCues);
        }
    }

    public class TitleBarControl : Panel
    {
        [DllImport("user32.dll")] public static extern int SendMessage(IntPtr hWnd, int Msg, int wParam, int lParam);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        public const int WM_NCLBUTTONDOWN = 0xA1;
        public const int HT_CAPTION = 0x2;

        private Form _parentForm;
        private Button _btnClose, _btnMax, _btnMin;

        private Button CreateCaption(string glyph, string accName)
        {
            Button btn = new Button
            {
                Text = glyph,
                AccessibleName = accName,
                Font = new Font("Consolas", Theme.SF(11), FontStyle.Regular),
                ForeColor = Theme.InkDim,
                BackColor = Theme.BgRail,
                FlatStyle = FlatStyle.Flat,
                Size = new Size(Theme.S(40), Theme.S(43)),
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Right,
                Cursor = Cursors.Hand,
                TabStop = false,
                UseMnemonic = false
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.FlatAppearance.MouseOverBackColor = Theme.BgPanelHover;
            btn.FlatAppearance.MouseDownBackColor = Theme.BgPanelRaised;
            btn.MouseEnter += (s, e) => btn.ForeColor = accName == "Close" ? Theme.AccentAlertHi : Theme.Ink;
            btn.MouseLeave += (s, e) => btn.ForeColor = Theme.InkDim;
            return btn;
        }

        public TitleBarControl(Form parent)
        {
            _parentForm = parent;
            Dock = DockStyle.Top;
            Height = Theme.S(44);
            Padding = new Padding(0, 0, 0, 1);
            BackColor = Theme.BgRail;

            _btnClose = CreateCaption("×", "Close");
            _btnClose.Click += (s, e) => _parentForm.Close();
            _btnMax = CreateCaption("□", "Maximize");
            _btnMax.Click += (s, e) => ToggleMaximize();
            _btnMin = CreateCaption("–", "Minimize");
            _btnMin.Click += (s, e) => _parentForm.WindowState = FormWindowState.Minimized;

            Controls.Add(_btnMin);
            Controls.Add(_btnMax);
            Controls.Add(_btnClose);
            MouseDown += OnTitleBarMouseDown;
            DoubleClick += (s, e) => ToggleMaximize();
        }

        private void ToggleMaximize()
        {
            if (_parentForm.WindowState == FormWindowState.Maximized)
            {
                _parentForm.WindowState = FormWindowState.Normal;
                _btnMax.Text = "□";
            }
            else
            {
                _parentForm.WindowState = FormWindowState.Maximized;
                _btnMax.Text = "▣";
            }
        }

        private void OnTitleBarMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && e.Clicks == 1)
            {
                ReleaseCapture();
                SendMessage(_parentForm.Handle, WM_NCLBUTTONDOWN, HT_CAPTION, 0);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            Theme.DrawBeaconMark(g, new Rectangle(Theme.S(12), Theme.S(10), Theme.S(24), Theme.S(24)));
            using (StringFormat sf = new StringFormat { LineAlignment = StringAlignment.Center })
            using (SolidBrush word = new SolidBrush(Theme.Ink))
            {
                int textRight = Math.Max(Theme.S(120), Width - Theme.S(130));
                g.DrawString("S.T.A.L.K.E.R.: Clear Sky — Co-op", Theme.FontRegularBold, word,
                    new Rectangle(Theme.S(46), 0, textRight - Theme.S(46), Height), sf);
            }
            using (Pen rule = new Pen(Theme.Line, Theme.SF(1)))
                g.DrawLine(rule, 0, Height - 1, Width, Height - 1);
            base.OnPaint(e);
        }
    }
}
