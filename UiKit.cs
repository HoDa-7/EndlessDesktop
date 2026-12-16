using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;

namespace EndlessDesktop;

public static class Sx
{
    public static Color BgDark = Color.FromArgb(24, 24, 28);
    public static Color SidebarDark = Color.FromArgb(18, 18, 22);
    public static Color CardDark = Color.FromArgb(33, 33, 39);
    public static Color InputBg = Color.FromArgb(44, 44, 51);
    public static Color BorderDark = Color.FromArgb(58, 58, 66);
    public static Color TextPrimary = Color.FromArgb(238, 238, 243);
    public static Color TextMuted = Color.FromArgb(152, 152, 162);
    public static Color Accent = Color.FromArgb(96, 205, 255);
    public static Color AccentHover = Color.FromArgb(120, 215, 255);
    public static Color AccentPress = Color.FromArgb(80, 190, 240);
    public static Color HoverItem = Color.FromArgb(44, 44, 51);
    public static Color SelectedItem = Color.FromArgb(48, 54, 64);
    public static Color Danger = Color.FromArgb(200, 62, 62);

    // ── расширенный набор токенов (этап 5) ──
    public static Color AccentText = Css.CssDefaults.AccentText;
    public static Color FocusRing = Css.CssDefaults.FocusRing;
    public static Color Link = Css.CssDefaults.Link;
    public static Color SelectionBg = Css.CssDefaults.SelectionBg;
    public static Color SelectionText = Css.CssDefaults.SelectionText;
    public static Color DisabledColor = Css.CssDefaults.Disabled;
    public static float DisabledOpacity = Css.CssDefaults.DisabledOpacity;
    public static Color Success = Css.CssDefaults.Success;
    public static Color WarningColor = Css.CssDefaults.Warning;
    public static Color ErrorColor = Css.CssDefaults.Error;
    public static Color InfoColor = Css.CssDefaults.Info;
    public static Color WindowBorderColor = Css.CssDefaults.WindowBorderColor;
    public static Color Divider = Css.CssDefaults.Divider;
    public static Color ShadowColor = Css.CssDefaults.ShadowColor;
    public static int ShadowBlur = Css.CssDefaults.ShadowBlur;
    public static int BackdropBlur = Css.CssDefaults.BackdropBlur;
    public static Color ScrollbarBg = Css.CssDefaults.ScrollbarBg;
    public static Color ScrollbarThumb = Css.CssDefaults.ScrollbarThumb;
    public static Color ScrollbarThumbHover = Css.CssDefaults.ScrollbarThumbHover;
    public static Color TooltipBg = Css.CssDefaults.TooltipBg;
    public static Color TooltipText = Css.CssDefaults.TooltipText;
    public static Color BadgeBg = Css.CssDefaults.BadgeBg;
    public static Color BadgeText = Css.CssDefaults.BadgeText;
    public static Color ProgressBg = Css.CssDefaults.ProgressBg;
    public static Color ProgressFill = Css.CssDefaults.ProgressFill;
    public static Color SliderTrack = Css.CssDefaults.SliderTrack;
    public static Color SliderThumb = Css.CssDefaults.SliderThumb;
    public static Color CheckboxBg = Css.CssDefaults.CheckboxBg;
    public static Color CheckboxCheck = Css.CssDefaults.CheckboxCheck;
    public static Color TabBg = Css.CssDefaults.TabBg;
    public static Color TabActiveBg = Css.CssDefaults.TabActiveBg;
    public static Color MenuShadow = Css.CssDefaults.MenuShadow;
    public static Color IconColor = Css.CssDefaults.IconColor;
    public static Color IconColorHover = Css.CssDefaults.IconColorHover;

    public static float FontSizeBase = Css.CssDefaults.FontSizeBase;
    public static float FontSizeSmall = Css.CssDefaults.FontSizeSmall;
    public static float LineHeight = Css.CssDefaults.LineHeight;
    public static float LetterSpacing = Css.CssDefaults.LetterSpacing;
    public static int FontWeightBold = Css.CssDefaults.FontWeightBold;
    public static int SpacingDense = Css.CssDefaults.SpacingDense;
    public static int SpacingLoose = Css.CssDefaults.SpacingLoose;
    public static int TransitionDurationMs = Css.CssDefaults.TransitionDurationMs;

    public static readonly Font FontBody = new("Segoe UI", 9.5f);
    public static readonly Font FontBodyBold = new("Segoe UI Semibold", 9.5f, FontStyle.Bold);
    public static readonly Font FontHeader = new("Segoe UI Semibold", 15f);
    public static readonly Font FontSubheader = new("Segoe UI Semibold", 10.5f);
    public static readonly Font FontSmall = new("Segoe UI", 8.5f);
    public static readonly Font IconFont = new("Segoe MDL2 Assets", 13f, GraphicsUnit.Pixel);
    public static readonly Font IconFontSmall = new("Segoe MDL2 Assets", 10f, GraphicsUnit.Pixel);

    public static void ApplyAccent(Color c)
    {
        Accent = c;
        AccentHover = Color.FromArgb(c.A, Math.Min(255, c.R + 24), Math.Min(255, c.G + 12), Math.Min(255, c.B + 12));
        AccentPress = Color.FromArgb(c.A, Math.Max(0, c.R - 18), Math.Max(0, c.G - 16), Math.Max(0, c.B - 16));
    }

    /// Применяет CSS-тему (темы сообщества) ко всей палитре интерфейса.
    /// Вызывается при старте и после изменения темы в Настройках; пустая тема возвращает цвета по умолчанию.
    public static void ApplyTheme(CssTheme.Values v)
    {
        BgDark = v.Bg;
        SidebarDark = v.Sidebar;
        CardDark = v.Card;
        InputBg = v.Input;
        BorderDark = v.Border;
        TextPrimary = v.Text;
        TextMuted = v.TextMuted;
        Danger = v.Danger;
        HoverItem = v.Hover;
        SelectedItem = v.Selected;
        ApplyAccent(v.Accent);

        Radius = Math.Clamp(v.Radius, 0, 40);
        PlateRadius = Math.Clamp(v.PlateRadius, 0, 40);
        Spacing = Math.Clamp(v.Spacing, 2, 80);

        // Расширенный набор токенов (этап 5): цвета, размеры, типографика.
        AccentText = v.AccentText;
        AccentHover = v.AccentHover;
        AccentPress = v.AccentActive;
        FocusRing = v.FocusRing;
        Link = v.Link;
        SelectionBg = v.SelectionBg;
        SelectionText = v.SelectionText;
        DisabledColor = v.Disabled;
        DisabledOpacity = v.DisabledOpacity;
        Success = v.Success;
        WarningColor = v.Warning;
        ErrorColor = v.Error;
        InfoColor = v.Info;
        WindowBorderColor = v.WindowBorderColor;
        Divider = v.Divider;
        ShadowColor = v.ShadowColor;
        ShadowBlur = v.ShadowBlur;
        BackdropBlur = v.BackdropBlur;
        ScrollbarBg = v.ScrollbarBg;
        ScrollbarThumb = v.ScrollbarThumb;
        ScrollbarThumbHover = v.ScrollbarThumbHover;
        TooltipBg = v.TooltipBg;
        TooltipText = v.TooltipText;
        BadgeBg = v.BadgeBg;
        BadgeText = v.BadgeText;
        ProgressBg = v.ProgressBg;
        ProgressFill = v.ProgressFill;
        SliderTrack = v.SliderTrack;
        SliderThumb = v.SliderThumb;
        CheckboxBg = v.CheckboxBg;
        CheckboxCheck = v.CheckboxCheck;
        TabBg = v.TabBg;
        TabActiveBg = v.TabActiveBg;
        MenuShadow = v.MenuShadow;
        IconColor = v.IconColor;
        IconColorHover = v.IconColorHover;

        FontSizeBase = v.FontSizeBase;
        FontSizeSmall = v.FontSizeSmall;
        LineHeight = v.LineHeight;
        LetterSpacing = v.LetterSpacing;
        FontWeightBold = v.FontWeightBold;
        SpacingDense = v.SpacingDense;
        SpacingLoose = v.SpacingLoose;
        TransitionDurationMs = v.TransitionDurationMs;
    }

    /// Радиусы и отступы вынесены из кода: их можно менять CSS-темой.
    public static int Radius = 7;
    public static int PlateRadius = 12;
    public static int Spacing = 16;

    public static GraphicsPath Round(Rectangle r, int radius)
    {
        var p = new GraphicsPath();
        if (r.Width <= 0 || r.Height <= 0) return p;
        int d = Math.Max(0, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void Checker(Graphics g, Rectangle r)
    {
        const int s = 6;
        using var b1 = new SolidBrush(Color.FromArgb(190, 190, 195));
        using var b2 = new SolidBrush(Color.White);
        for (int y = r.Y; y < r.Bottom; y += s)
            for (int x = r.X; x < r.Right; x += s)
                g.FillRectangle(((x / s) + (y / s)) % 2 == 0 ? b1 : b2, new Rectangle(x, y, Math.Min(s, r.Right - x), Math.Min(s, r.Bottom - y)));
    }
}

public class RoundButton : Control
{
    public enum Style { Primary, Secondary, Danger }
    private Style _variant = Style.Secondary;
    private bool _hover, _down;
    public Style Variant { get => _variant; set { _variant = value; Invalidate(); } }

    public RoundButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent; Size = new Size(120, 34); Cursor = Cursors.Hand; Font = Sx.FontBody;
        // CSS-состояния (:hover/:focus-visible/:active/:disabled) — перерисовка через binder.
        Css.CssStateBinder.Attach(this);
    }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _down = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        // Состояние CSS может дополнительно подсветить кнопку (например, :focus-visible).
        var state = Css.CssStateBinder.StateOf(this);
        Color bg = _variant switch
        {
            Style.Primary => _down ? Sx.AccentPress : _hover ? Sx.AccentHover : Sx.Accent,
            Style.Danger => _down ? Color.FromArgb(160, 45, 45) : _hover ? Color.FromArgb(220, 75, 75) : Sx.Danger,
            _ => _down ? Color.FromArgb(52, 52, 60) : _hover ? Sx.HoverItem : Sx.CardDark
        };
        if (!Enabled) bg = Color.FromArgb(45, 45, 50);
        using (var path = Sx.Round(r, 7))
        using (var b = new SolidBrush(bg)) g.FillPath(b, path);
        if (_variant == Style.Secondary) { using var path = Sx.Round(r, 7); using var pen = new Pen(Sx.BorderDark); g.DrawPath(pen, path); }

        // Кольцо фокуса рисуется только для клавиатурного фокуса (focus-visible), как в CSS.
        if (state.HasFlag(Css.CssState.FocusVisible) && Enabled)
        {
            using var ring = new Pen(Sx.FocusRing, 2f);
            using var path = Sx.Round(Rectangle.Inflate(r, -1, -1), 6);
            g.DrawPath(ring, path);
        }

        Color fg = !Enabled ? Sx.TextMuted : _variant == Style.Primary ? Color.FromArgb(14, 18, 24) : Sx.TextPrimary;
        TextRenderer.DrawText(g, Text, Font, r, fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}

public class CloseButton : Control
{
    private bool _hover;
    public CloseButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Size = new Size(40, 36); Cursor = Cursors.Hand;
    }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        if (_hover) { using var b = new SolidBrush(Color.FromArgb(232, 17, 35)); using var p = Sx.Round(new Rectangle(5, 4, Width - 10, Height - 8), 5); g.FillPath(b, p); }
        using var pen = new Pen(_hover ? Color.White : Sx.TextMuted, 1.6f);
        int cx = Width / 2, cy = Height / 2, s = 5;
        g.DrawLine(pen, cx - s, cy - s, cx + s, cy + s);
        g.DrawLine(pen, cx + s, cy - s, cx - s, cy + s);
    }
}

public class ModernTextBox : Panel
{
    public TextBox Inner { get; }
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public override string Text { get => Inner.Text; set => Inner.Text = value ?? ""; }
    public ModernTextBox()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Height = 32; Width = 200; BackColor = Sx.InputBg; Padding = new Padding(9, 6, 9, 4);
        Inner = new TextBox { BorderStyle = BorderStyle.None, BackColor = Sx.InputBg, ForeColor = Sx.TextPrimary, Font = Sx.FontBody, Dock = DockStyle.Fill };
        Inner.GotFocus += (s, e) => Invalidate();
        Inner.LostFocus += (s, e) => Invalidate();
        Controls.Add(Inner);
        Css.CssStateBinder.Attach(this);
    }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Inner.Focus(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Sx.Round(new Rectangle(0, 0, Width - 1, Height - 1), 6);
        using var pen = new Pen(Inner.Focused ? Sx.Accent : Sx.BorderDark, Inner.Focused ? 1.5f : 1f);
        g.DrawPath(pen, path);
    }
}

public class ToggleSwitch : Control
{
    private bool _checked; private float _pos;
    private readonly System.Windows.Forms.Timer _anim = new() { Interval = 15 };
    public bool Checked { get => _checked; set { if (_checked == value) return; _checked = value; _anim.Start(); CheckedChanged?.Invoke(this, EventArgs.Empty); Invalidate(); } }
    public event EventHandler? CheckedChanged;
    public ToggleSwitch()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent; Size = new Size(44, 24); Cursor = Cursors.Hand;
        _anim.Tick += (s, e) =>
        {
            float t = _checked ? 1f : 0f, d = t - _pos;
            _pos += d * 0.35f;
            if (Math.Abs(d) < 0.01f) { _pos = t; _anim.Stop(); }
            Invalidate();
        };
    }
    protected override void OnClick(EventArgs e) { Checked = !Checked; base.OnClick(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        int h = Height - 2, w = Width - 2;
        using (var path = Sx.Round(new Rectangle(1, 1, w, h), h / 2))
        using (var b = new SolidBrush(_checked ? Sx.Accent : Color.FromArgb(72, 72, 80))) g.FillPath(b, path);
        int knob = h - 4;
        int x = 3 + (int)(_pos * (w - knob - 4));
        using var kb = new SolidBrush(_checked ? Color.FromArgb(16, 20, 26) : Color.White);
        g.FillEllipse(kb, x, 3, knob, knob);
    }
    protected override void Dispose(bool d) { if (d) { _anim.Stop(); _anim.Dispose(); } base.Dispose(d); }
}

public class ModernNumeric : Control
{
    public TextBox Inner { get; }
    private readonly decimal _min, _max;
    private decimal _value;
    private bool _hover, _up, _dn;
    public event EventHandler? ValueChanged;
    public decimal Value
    {
        get => _value;
        set
        {
            var v = Math.Clamp(value, _min, _max);
            if (_value == v) { Inner.Text = v.ToString("0.####", CultureInfo.InvariantCulture); return; }
            _value = v; Inner.Text = v.ToString("0.####", CultureInfo.InvariantCulture);
            ValueChanged?.Invoke(this, EventArgs.Empty); Invalidate();
        }
    }
    public ModernNumeric(decimal min, decimal max)
    {
        _min = min; _max = max > min ? max : min + 1; _value = min;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;

        // Inner создаётся ДО установки размеров: Height вызывает OnResize, который кладёт Inner по месту.
        // Раньше здесь падало с NullReferenceException, и диалоги (Настройки, зоны) не открывались.
        Inner = new TextBox { BorderStyle = BorderStyle.None, BackColor = Sx.InputBg, ForeColor = Sx.TextPrimary, Font = Sx.FontBody, Text = _value.ToString("0.####", CultureInfo.InvariantCulture) };
        Inner.GotFocus += (s, e) => Invalidate();
        Inner.LostFocus += (s, e) => { Commit(); Invalidate(); };
        Inner.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { Commit(); e.SuppressKeyPress = true; } };
        Inner.KeyPress += (s, e) =>
        {
            if (char.IsControl(e.KeyChar) || char.IsDigit(e.KeyChar)) return;
            if (e.KeyChar is '.' or ',' ) { e.Handled = Inner.Text.Contains('.') || Inner.Text.Contains(','); return; }
            if (e.KeyChar == '-' && _min < 0) { e.Handled = Inner.Text.Contains('-'); return; }
            e.Handled = true;
        };
        Controls.Add(Inner);

        Height = 32; Width = 110;
    }
    private void Commit()
    {
        string t = Inner.Text.Replace(',', '.');
        if (decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out var v)) Value = v;
        else Inner.Text = _value.ToString("0.####", CultureInfo.InvariantCulture);
    }
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Inner == null) return;   // вызов из OnResize во время конструирования
        Inner.SetBounds(9, (Height - Inner.PreferredHeight) / 2, Math.Max(20, Width - 38), Inner.PreferredHeight);
    }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = _up = _dn = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        bool u = e.X >= Width - 28 && e.Y < Height / 2, d = e.X >= Width - 28 && e.Y >= Height / 2;
        if (u != _up || d != _dn) { _up = u; _dn = d; Invalidate(); }
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.X >= Width - 28) Value += e.Y < Height / 2 ? 1 : -1;
        else Inner.Focus();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = Sx.Round(r, 6)) using (var b = new SolidBrush(Sx.InputBg)) g.FillPath(b, path);
        using (var path = Sx.Round(r, 6)) using (var pen = new Pen(Inner.Focused ? Sx.Accent : _hover ? Color.FromArgb(78, 78, 88) : Sx.BorderDark)) g.DrawPath(pen, path);
        var ur = new Rectangle(Width - 28, 2, 26, Height / 2 - 2);
        var dr = new Rectangle(Width - 28, Height / 2, 26, Height / 2 - 2);
        if (_up) { using var b = new SolidBrush(Sx.HoverItem); using var p = Sx.Round(ur, 4); g.FillPath(b, p); }
        if (_dn) { using var b = new SolidBrush(Sx.HoverItem); using var p = Sx.Round(dr, 4); g.FillPath(b, p); }
        TextRenderer.DrawText(g, "\uE70E", Sx.IconFontSmall, ur, Sx.TextMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        TextRenderer.DrawText(g, "\uE70D", Sx.IconFontSmall, dr, Sx.TextMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

public class ColorSwatch : Control
{
    private Color _color = Color.White; private bool _hover;
    public Color SelectedColor { get => _color; set { _color = value; Invalidate(); } }
    public ColorSwatch()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent; Size = new Size(70, 26); Cursor = Cursors.Hand;
    }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = Sx.Round(r, 6)) { g.SetClip(path); Sx.Checker(g, r); g.ResetClip(); }
        using (var path = Sx.Round(r, 6)) using (var b = new SolidBrush(_color)) g.FillPath(b, path);
        using (var path = Sx.Round(r, 6)) using (var pen = new Pen(_hover ? Sx.Accent : Sx.BorderDark)) g.DrawPath(pen, path);
    }
}

public class ModernCombo : Control
{
    private readonly string[] _items;
    private int _index; private bool _hover;
    public event EventHandler? SelectedIndexChanged;
    public int SelectedIndex
    {
        get => _index;
        set
        {
            if (_items.Length == 0) return;
            int v = Math.Clamp(value, 0, _items.Length - 1);
            if (_index == v) return;
            _index = v; Invalidate(); SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }
    public string SelectedText => _items.Length > 0 ? _items[_index] : "";
    public ModernCombo(string[] items)
    {
        _items = items ?? Array.Empty<string>();
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent; Height = 32; Width = 190; Cursor = Cursors.Hand;
    }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        if (_items.Length == 0) return;
        var menu = new ModernContextMenuStrip();
        for (int i = 0; i < _items.Length; i++)
        {
            int idx = i;
            var item = new ToolStripMenuItem(_items[i]) { Font = i == _index ? Sx.FontBodyBold : Sx.FontBody };
            item.Click += (s, ev) => SelectedIndex = idx;
            menu.Items.Add(item);
        }
        menu.Show(this, new Point(0, Height + 2));
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = Sx.Round(r, 6)) using (var b = new SolidBrush(Sx.InputBg)) g.FillPath(b, path);
        using (var path = Sx.Round(r, 6)) using (var pen = new Pen(_hover ? Color.FromArgb(78, 78, 88) : Sx.BorderDark)) g.DrawPath(pen, path);
        TextRenderer.DrawText(g, SelectedText, Sx.FontBody, new Rectangle(10, 0, Width - 34, Height), Sx.TextPrimary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, "\uE70D", Sx.IconFontSmall, new Rectangle(Width - 26, 0, 20, Height), Sx.TextMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

public class ModernContextMenuStrip : ContextMenuStrip
{
    public ModernContextMenuStrip()
    {
        Renderer = new ModernMenuRenderer();
        BackColor = Sx.CardDark; ForeColor = Sx.TextPrimary; Font = Sx.FontBody;
        ShowImageMargin = false; Padding = new Padding(4); DropShadowEnabled = false;

        // Скруглённая форма меню (стандартная рамка Windows — прямоугольная).
        Opened += (s, e) => ApplyRoundedRegion();
        SizeChanged += (s, e) => ApplyRoundedRegion();
    }

    private void ApplyRoundedRegion()
    {
        if (!IsHandleCreated || Width < 24 || Height < 24) return;
        using var path = Sx.Round(new Rectangle(0, 0, Width, Height), 12);
        var old = Region;
        Region = new Region(path);
        old?.Dispose();
    }
}

public class ModernMenuRenderer : ToolStripProfessionalRenderer
{
    public ModernMenuRenderer() : base(new ModernColorTable()) { RoundedEdges = false; }
    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { using var b = new SolidBrush(Sx.CardDark); e.Graphics.FillRectangle(b, e.AffectedBounds); }
    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var p = new Pen(Sx.BorderDark);
        using var path = Sx.Round(new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1), 12);
        e.Graphics.DrawPath(p, path);
    }
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected || !e.Item.Enabled) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Sx.Round(new Rectangle(3, 1, e.Item.Width - 6, e.Item.Height - 2), 6);
        using var b = new SolidBrush(Sx.SelectedItem);
        e.Graphics.FillPath(b, path);
    }
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { e.TextColor = e.Item.Enabled ? Sx.TextPrimary : Sx.TextMuted; base.OnRenderItemText(e); }
    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Sx.TextMuted; base.OnRenderArrow(e); }
    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) { using var p = new Pen(Sx.BorderDark); int y = e.Item.Height / 2; e.Graphics.DrawLine(p, 10, y, e.Item.Width - 10, y); }
    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var b = new SolidBrush(Sx.Accent);
        e.Graphics.FillEllipse(b, e.ImageRectangle.X + 4, e.ImageRectangle.Y + 6, 8, 8);
    }
    private sealed class ModernColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Sx.CardDark;
        public override Color ImageMarginGradientBegin => Sx.CardDark;
        public override Color ImageMarginGradientMiddle => Sx.CardDark;
        public override Color ImageMarginGradientEnd => Sx.CardDark;
        public override Color MenuBorder => Sx.BorderDark;
        public override Color MenuItemBorder => Color.Transparent;
        public override Color MenuItemSelected => Sx.SelectedItem;
        public override Color MenuItemSelectedGradientBegin => Sx.SelectedItem;
        public override Color MenuItemSelectedGradientEnd => Sx.SelectedItem;
        public override Color MenuItemPressedGradientBegin => Sx.SelectedItem;
        public override Color MenuItemPressedGradientEnd => Sx.SelectedItem;
        public override Color SeparatorDark => Sx.BorderDark;
        public override Color SeparatorLight => Sx.BorderDark;
        public override Color CheckBackground => Sx.Accent;
        public override Color CheckSelectedBackground => Sx.AccentHover;
        public override Color CheckPressedBackground => Sx.AccentPress;
    }
}

public class CustomScrollPanel : Panel, IMessageFilter
{
    public Panel Content { get; }
    private float _offset, _target;
    private int _contentH = 100;
    private readonly System.Windows.Forms.Timer _anim = new() { Interval = 15 };
    private bool _drag; private int _dragY; private float _dragStart;
    private const int BarW = 8, WM_MOUSEWHEEL = 0x20A;

    public CustomScrollPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Sx.BgDark;
        Content = new Panel { BackColor = Sx.BgDark, Location = Point.Empty, Width = 400, Height = 400 };
        Controls.Add(Content);
        Content.ControlAdded += (s, e) => { Hook(e.Control!); Recalc(); };
        Content.ControlRemoved += (s, e) => Recalc();
        _anim.Tick += (s, e) =>
        {
            float d = _target - _offset;
            _offset += d * 0.28f;
            if (Math.Abs(d) < 0.5f) { _offset = _target; _anim.Stop(); }
            Apply(); Invalidate();
        };
        Application.AddMessageFilter(this);
    }

    private void Hook(Control c)
    {
        c.LocationChanged += (s, e) => Recalc();
        c.SizeChanged += (s, e) => Recalc();
        c.VisibleChanged += (s, e) => Recalc();
        c.ControlAdded += (s, e) => Hook(e.Control!);
        foreach (Control ch in c.Controls) Hook(ch);
    }

    public void Recalc()
    {
        int bottom = 0;
        foreach (Control c in Content.Controls) if (c.Visible) bottom = Math.Max(bottom, c.Bottom);
        _contentH = Math.Max(ClientSize.Height, bottom + 28);
        Content.Height = _contentH;
        int max = Math.Max(0, _contentH - ClientSize.Height);
        _target = Math.Clamp(_target, 0, max);
        _offset = Math.Clamp(_offset, 0, max);
        Apply(); Invalidate();
    }

    private void Apply() => Content.Location = new Point(0, -(int)Math.Round(_offset));

    private void ScrollBy(float d)
    {
        _target = Math.Clamp(_target + d, 0, Math.Max(0, _contentH - ClientSize.Height));
        if (!_anim.Enabled) _anim.Start();
    }

    public bool PreFilterMessage(ref Message m)
    {
        if (m.Msg != WM_MOUSEWHEEL || !IsHandleCreated || !Visible || !ContainsFocus && !ClientRectangle.Contains(PointToClient(Cursor.Position))) return false;
        if (!ClientRectangle.Contains(PointToClient(Cursor.Position))) return false;
        int delta = (short)((long)m.WParam >> 16);
        ScrollBy(-delta * 0.55f);
        return true;
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Content.Width = Math.Max(120, ClientSize.Width - BarW - 14); Recalc(); }
    private Rectangle Track => new(Width - BarW - 5, 6, BarW, Height - 12);
    private Rectangle Thumb()
    {
        if (_contentH <= ClientSize.Height) return Rectangle.Empty;
        var t = Track;
        int h = Math.Max(34, (int)(t.Height * ClientSize.Height / (float)_contentH));
        int y = t.Y + (int)((t.Height - h) * (_offset / Math.Max(1, _contentH - ClientSize.Height)));
        return new Rectangle(t.X, y, t.Width, h);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        var th = Thumb();
        if (th.Contains(e.Location)) { _drag = true; _dragY = e.Y; _dragStart = _offset; }
        else if (Track.Contains(e.Location)) ScrollBy(e.Y < th.Y ? -ClientSize.Height * 0.8f : ClientSize.Height * 0.8f);
        Focus();
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_drag || _contentH <= ClientSize.Height) return;
        float ratio = _contentH / (float)Math.Max(1, Track.Height);
        _offset = _target = Math.Clamp(_dragStart + (e.Y - _dragY) * ratio, 0, _contentH - ClientSize.Height);
        Apply(); Invalidate();
    }
    protected override void OnMouseUp(MouseEventArgs e) { _drag = false; base.OnMouseUp(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var th = Thumb();
        if (th.IsEmpty) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Sx.Round(th, BarW / 2);
        using var b = new SolidBrush(_drag ? Sx.Accent : Color.FromArgb(90, 90, 100));
        e.Graphics.FillPath(b, path);
    }
    protected override void Dispose(bool d)
    {
        if (d) { Application.RemoveMessageFilter(this); _anim.Stop(); _anim.Dispose(); }
        base.Dispose(d);
    }
}
