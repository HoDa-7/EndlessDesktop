using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Diagnostics.CodeAnalysis;

namespace EndlessDesktop;

public static class Sx
{
    public static Color BgDark = Color.FromArgb(32, 32, 32);
    public static Color SidebarDark = Color.FromArgb(26, 26, 26);
    public static Color CardDark = Color.FromArgb(41, 41, 41);
    public static Color BorderDark = Color.FromArgb(55, 55, 55);
    public static Color TextPrimary = Color.FromArgb(245, 245, 245);
    public static Color TextMuted = Color.FromArgb(160, 160, 160);
    public static Color Accent = Color.FromArgb(96, 205, 255);
    public static Color AccentHover = Color.FromArgb(120, 215, 255);
    public static Color AccentPress = Color.FromArgb(80, 190, 240);
    public static Color InputBg = Color.FromArgb(45, 45, 45);
    public static Color HoverItem = Color.FromArgb(46, 46, 46);
    public static Color SelectedItem = Color.FromArgb(56, 56, 56);

    public static Font FontBody = new("Segoe UI", 9.5f);
    public static Font FontBodyBold = new("Segoe UI Semibold", 9.5f, FontStyle.Bold);
    public static Font FontHeader = new("Segoe UI", 18f, FontStyle.Regular);
    public static Font FontSubheader = new("Segoe UI Semibold", 11f, FontStyle.Bold);
    public static Font FontSmall = new("Segoe UI", 8.5f);
    public static Font IconFont = new("Segoe MDL2 Assets", 13f, GraphicsUnit.Pixel);
    public static Font IconFontSmall = new("Segoe MDL2 Assets", 10f, GraphicsUnit.Pixel);

    public static GraphicsPath RoundRect(Rectangle r, int radius)
    {
        var p = new GraphicsPath();
        if (radius <= 0) { p.AddRectangle(r); return p; }
        int d = radius * 2;
        if (r.Width < d || r.Height < d) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }

    public static Color ColorFromHsv(double hue, double saturation, double value)
    {
        int hi = Convert.ToInt32(Math.Floor(hue / 60)) % 6;
        double f = hue / 60 - Math.Floor(hue / 60);
        value *= 255;
        int v = Convert.ToInt32(value);
        int p = Convert.ToInt32(value * (1 - saturation));
        int q = Convert.ToInt32(value * (1 - f * saturation));
        int t = Convert.ToInt32(value * (1 - (1 - f) * saturation));

        return hi switch
        {
            0 => Color.FromArgb(255, v, t, p),
            1 => Color.FromArgb(255, q, v, p),
            2 => Color.FromArgb(255, p, v, t),
            3 => Color.FromArgb(255, p, q, v),
            4 => Color.FromArgb(255, t, p, v),
            _ => Color.FromArgb(255, v, p, q)
        };
    }

    public static void ColorToHsv(Color color, out double hue, out double saturation, out double value)
    {
        int max = Math.Max(color.R, Math.Max(color.G, color.B));
        int min = Math.Min(color.R, Math.Min(color.G, color.B));
        hue = color.GetHue();
        saturation = (max == 0) ? 0 : 1d - (1d * min / max);
        value = max / 255d;
    }
}

internal static class FontCache
{
    private static readonly Dictionary<(string, float, FontStyle, int), Font> _cache = new();
    private static readonly Queue<(string, float, FontStyle, int)> _fifo = new();
    private const int Max = 200;

    public static Font Get(string name, float size, FontStyle style = FontStyle.Regular, GraphicsUnit unit = GraphicsUnit.Point)
    {
        var key = (name ?? "Segoe UI", size, style, (int)unit);
        if (_cache.TryGetValue(key, out var f)) return f;

        try { f = new Font(name ?? "Segoe UI", size, style, unit); } // ФИКС CS8604
        catch { f = new Font("Segoe UI", size, style, unit); }

        _cache[key] = f;
        _fifo.Enqueue(key);

        while (_fifo.Count > Max)
        {
            var old = _fifo.Dequeue();
            if (_cache.Remove(old, out var oldFont) && !ReferenceEquals(oldFont, f)) oldFont.Dispose();
        }
        return f;
    }

    public static void Dispose()
    {
        foreach (var f in _cache.Values) f.Dispose();
        _cache.Clear();
        _fifo.Clear();
    }
}

internal class ComboDropDownForm : Form
{
    public event Action<string>? ItemSelected;
    private readonly CustomScrollPanel _scrollPanel;

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public ComboDropDownForm(string[] items)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = Sx.CardDark;
        TopMost = true;
        DoubleBuffered = true;
        Padding = new Padding(10);

        _scrollPanel = new CustomScrollPanel { Dock = DockStyle.Fill, BackColor = Sx.CardDark, Padding = new Padding(0, 4, 0, 4) };

        int y = 4;
        foreach (var item in items)
        {
            var lbl = new Label
            {
                Text = item,
                Font = Sx.FontBody,
                ForeColor = Color.White,
                BackColor = Sx.CardDark,
                Location = new Point(0, y),
                AutoSize = false,
                Width = 300,
                Height = 32,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(10, 0, 0, 0),
                Cursor = Cursors.Hand
            };
            lbl.Click += (s, e) => { ItemSelected?.Invoke(item); Close(); };
            lbl.MouseEnter += (s, e) => lbl.BackColor = Sx.HoverItem;
            lbl.MouseLeave += (s, e) => lbl.BackColor = Sx.CardDark;
            _scrollPanel.Content.Controls.Add(lbl);
            y += 32;
        }

        Controls.Add(_scrollPanel);
        Deactivate += (s, e) => Close();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try { int pref = 2; DwmSetWindowAttribute(Handle, 33, ref pref, sizeof(int)); } catch { }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        foreach (Control c in _scrollPanel.Content.Controls) c.Width = Width - Padding.Horizontal;
        ApplyRoundRegion();
    }

    private void ApplyRoundRegion()
    {
        Region?.Dispose();
        Region = new Region(Sx.RoundRect(new Rectangle(0, 0, Width, Height), 12));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Sx.RoundRect(r, 10);
        using var brush = new SolidBrush(Sx.CardDark);
        g.FillPath(brush, path);
        using var pen = new Pen(Sx.BorderDark);
        g.DrawPath(pen, path);
    }
}

public class ModernSearchCombo : Control
{
    public TextBox Inner { get; }
    private bool _hover;
    private string[] _items = Array.Empty<string>();
    private ComboDropDownForm? _openDropdown;

    public new event EventHandler? TextChanged;

    [AllowNull]
    public override string Text
    {
        get => Inner.Text;
        set => Inner.Text = value ?? string.Empty;
    }

    public ModernSearchCombo()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Inner = new TextBox { BorderStyle = BorderStyle.None, BackColor = Sx.InputBg, ForeColor = Color.White, Font = Sx.FontBody };
        Inner.GotFocus += (s, e) => Invalidate();
        Inner.LostFocus += (s, e) => Invalidate();
        Inner.TextChanged += (s, e) => TextChanged?.Invoke(this, e);
        Controls.Add(Inner);
        Height = 32;
        Cursor = Cursors.Hand;
    }

    public void SetItems(string[] items) => _items = items;

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Inner != null) Inner.SetBounds(10, (Height - Inner.PreferredHeight) / 2, Width - 34, Inner.PreferredHeight);
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.X >= Width - 30) ShowDropdown();
        else Inner.Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Down && _openDropdown is not { Visible: true }) ShowDropdown();
    }

    private void ShowDropdown()
    {
        if (_openDropdown is { Visible: true }) return;

        string query = Inner.Text.ToLower().Trim();
        var filtered = _items;
        if (!string.IsNullOrEmpty(query) && !_items.Any(x => x.ToLower() == query))
            filtered = _items.Where(x => x.ToLower().Contains(query)).ToArray();

        if (filtered.Length == 0) return;

        _openDropdown = new ComboDropDownForm(filtered);

        int desiredHeight = Math.Min(250, filtered.Length * 32 + 20);
        _openDropdown.Height = desiredHeight;
        _openDropdown.Width = Width;

        var screen = Screen.FromControl(this);
        var downPoint = PointToScreen(new Point(0, Height));
        bool fitsBelow = downPoint.Y + desiredHeight <= screen.WorkingArea.Bottom;

        _openDropdown.Location = fitsBelow
            ? downPoint
            : PointToScreen(new Point(0, -desiredHeight));

        _openDropdown.ItemSelected += (text) => { Text = text; };
        _openDropdown.FormClosed += (s, e) => _openDropdown = null;
        _openDropdown.Show();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);

        using (var path = Sx.RoundRect(r, 6))
        using (var brush = new SolidBrush(Sx.InputBg))
            g.FillPath(brush, path);

        var borderColor = Inner.Focused ? Sx.Accent : (_hover ? Color.FromArgb(75, 75, 75) : Sx.BorderDark);
        using var pen = new Pen(borderColor, Inner.Focused ? 1.5f : 1f);
        using var path2 = Sx.RoundRect(r, 6);
        g.DrawPath(pen, path2);

        var iconRect = new Rectangle(Width - 26, 0, 20, Height);
        TextRenderer.DrawText(g, "\uE70D", Sx.IconFontSmall, iconRect, Sx.TextMuted,
            TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
    }
}

public class CustomScrollPanel : Panel
{
    public Panel Content { get; private set; }
    private readonly Panel _thumb;
    private float _scrollValue;
    private float _targetScrollValue;
    private int _scrollMax;
    private bool _isDragging;
    private int _dragStartY;
    private float _dragStartValue;
    private bool _recalcPending;
    private readonly System.Windows.Forms.Timer _animTimer;

    public CustomScrollPanel()
    {
        DoubleBuffered = true;
        BackColor = Sx.BgDark;
        SetStyle(ControlStyles.Selectable, true);
        TabStop = true;

        Content = new Panel { Location = Point.Empty, BackColor = Color.Transparent, Width = 800, Height = 800 };
        Controls.Add(Content);

        _animTimer = new System.Windows.Forms.Timer { Interval = 16 };
        _animTimer.Tick += (s, e) =>
        {
            float diff = _targetScrollValue - _scrollValue;
            if (Math.Abs(diff) < 0.5f) { _scrollValue = _targetScrollValue; _animTimer.Stop(); }
            else _scrollValue += diff * 0.12f;
            Content.Location = new Point(0, -(int)Math.Round(_scrollValue));
            UpdateThumbPosition();
        };

        _thumb = new Panel { Width = 6, Visible = false };
        _thumb.Paint += (s, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = Sx.RoundRect(new Rectangle(0, 0, _thumb.Width, _thumb.Height), 3);
            using var b = new SolidBrush(Color.FromArgb(120, 120, 120));
            e.Graphics.FillPath(b, path);
        };
        Controls.Add(_thumb);

        _thumb.MouseDown += (s, e) => { _isDragging = true; _dragStartY = e.Y; _dragStartValue = _scrollValue; _thumb.Capture = true; };
        _thumb.MouseMove += (s, e) =>
        {
            if (!_isDragging) return;
            int dy = e.Y - _dragStartY;
            float ratio = (float)dy / Math.Max(1, Height - _thumb.Height - 20);
            _scrollValue = _dragStartValue + ratio * _scrollMax;
            _scrollValue = Math.Clamp(_scrollValue, 0, _scrollMax);
            _targetScrollValue = _scrollValue;
            Content.Location = new Point(0, -(int)Math.Round(_scrollValue));
            UpdateThumbPosition();
        };
        _thumb.MouseUp += (s, e) => { _isDragging = false; _thumb.Capture = false; };

        MouseWheel += (s, e) => { _targetScrollValue -= e.Delta * 0.6f; _targetScrollValue = Math.Clamp(_targetScrollValue, 0, _scrollMax); if (!_animTimer.Enabled) _animTimer.Start(); };
        Content.MouseWheel += (s, e) => { _targetScrollValue -= e.Delta * 0.6f; _targetScrollValue = Math.Clamp(_targetScrollValue, 0, _scrollMax); if (!_animTimer.Enabled) _animTimer.Start(); };

        Content.ControlAdded += (s, e) => { if (e.Control != null) HookWheel(e.Control); QueueRecalc(); };
        Content.ControlRemoved += (s, e) => QueueRecalc();
    }

    private void HookWheel(Control c)
    {
        if (c is not TextBoxBase && c is not NumericUpDown && c is not ComboBox && c is not ListBox)
            c.MouseWheel += ChildWheel;
        foreach (Control ch in c.Controls) HookWheel(ch);
    }

    private void ChildWheel(object? sender, MouseEventArgs e) { _targetScrollValue -= e.Delta * 0.6f; _targetScrollValue = Math.Clamp(_targetScrollValue, 0, _scrollMax); if (!_animTimer.Enabled) _animTimer.Start(); }

    private void QueueRecalc()
    {
        if (_recalcPending) return;
        _recalcPending = true;
        if (IsHandleCreated) BeginInvoke(new Action(() => { _recalcPending = false; RecalcContent(); }));
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); _recalcPending = false; RecalcContent(); }

    public void RecalcContent()
    {
        int maxBottom = 0;
        foreach (Control c in Content.Controls)
            if (c.Visible) maxBottom = Math.Max(maxBottom, c.Bottom);

        int desired = Math.Max(Height, maxBottom + 24);
        if (Content.Height != desired) Content.Height = desired;

        _scrollMax = Math.Max(0, Content.Height - Height);
        _scrollValue = Math.Clamp(_scrollValue, 0, _scrollMax);
        _targetScrollValue = Math.Clamp(_targetScrollValue, 0, _scrollMax);

        Content.Location = new Point(0, -(int)Math.Round(_scrollValue));
        UpdateThumbPosition();
    }

    private void UpdateThumbPosition()
    {
        if (_scrollMax > 0)
        {
            _thumb.Visible = true;
            _thumb.Height = Math.Max(30, (int)((float)Height / Content.Height * Height));
            int trackHeight = Height - _thumb.Height - 20;
            int thumbY = 10 + (int)(_scrollValue / _scrollMax * trackHeight);
            _thumb.Location = new Point(Width - 10, thumbY);
            _thumb.BringToFront();
        }
        else _thumb.Visible = false;
    }

    protected override void OnResize(EventArgs eventargs) { base.OnResize(eventargs); Content.Width = Width; RecalcContent(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); }
}

public class ToggleSwitch : Control
{
    private bool _checked;
    private float _animPos;
    private readonly System.Windows.Forms.Timer _animTimer;

    public bool Checked { get => _checked; set { if (_checked != value) { _checked = value; _animTimer.Start(); Invalidate(); CheckedChanged?.Invoke(this, EventArgs.Empty); } } }
    public event EventHandler? CheckedChanged;

    public ToggleSwitch()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Size = new Size(40, 22);
        Cursor = Cursors.Hand;
        _animTimer = new System.Windows.Forms.Timer { Interval = 16 };
        _animTimer.Tick += (s, e) =>
        {
            float target = _checked ? 1f : 0f;
            float diff = target - _animPos;
            _animPos += diff * 0.35f;
            if (Math.Abs(diff) < 0.01f) { _animPos = target; _animTimer.Stop(); }
            Invalidate();
        };
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _animTimer.Stop(); _animTimer.Dispose(); }
        base.Dispose(disposing);
    }

    protected override void OnClick(EventArgs e) { base.OnClick(e); Checked = !Checked; }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int h = Height - 1, w = Width - 1;
        var track = new Rectangle(0, 0, w, h);
        using var bg = new SolidBrush(_checked ? Sx.Accent : Color.FromArgb(70, 70, 70));
        using var path = new GraphicsPath();
        path.AddArc(track.X, track.Y, h, h, 90, 180);
        path.AddArc(track.Right - h, track.Y, h, h, 270, 180);
        path.CloseFigure();
        g.FillPath(bg, path);
        int thumb = h - 2;
        int tx = (int)(_animPos * (w - thumb - 2)) + 1;
        var thumbR = new Rectangle(tx, 1, thumb, thumb);
        using var tb = new SolidBrush(Color.White);
        g.FillEllipse(tb, thumbR);
    }
}

public class SidebarItem : Control
{
    public string Glyph = "";
    private bool _selected;
    public bool Selected { get => _selected; set { if (_selected != value) { _selected = value; Invalidate(); } } }
    private bool _hover;
    public event EventHandler? ItemClicked;

    public SidebarItem()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Height = 40;
        Cursor = Cursors.Hand;
        BackColor = Sx.SidebarDark;
    }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnClick(EventArgs e) { ItemClicked?.Invoke(this, e); base.OnClick(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var r = new Rectangle(8, 2, Width - 16, Height - 4);

        if (Selected)
        {
            using var bg = new SolidBrush(Sx.SelectedItem);
            using var path = Sx.RoundRect(r, 6);
            g.FillPath(bg, path);
            using var accent = new SolidBrush(Sx.Accent);
            g.FillRectangle(accent, r.X, r.Y + 8, 3, r.Height - 16);
        }
        else if (_hover)
        {
            using var bg = new SolidBrush(Sx.HoverItem);
            using var path = Sx.RoundRect(r, 6);
            g.FillPath(bg, path);
        }

        var fg = Selected ? Sx.TextPrimary : Sx.TextMuted;
        var iconRect = new Rectangle(r.X + 12, r.Y, 24, r.Height);
        TextRenderer.DrawText(g, Glyph, Sx.IconFont, iconRect, fg, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
        var textRect = new Rectangle(r.X + 42, r.Y, r.Width - 50, r.Height);
        TextRenderer.DrawText(g, Text, Sx.FontBody, textRect, fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }
}

public class RoundButton : Control
{
    public enum Style { Primary, Secondary }
    public Style Variant { get; set; } = Style.Secondary;
    private bool _hover, _pressed;

    public RoundButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Size = new Size(120, 32);
        Cursor = Cursors.Hand;
    }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _pressed = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        Color bg, fg;
        if (Variant == Style.Primary) { bg = _pressed ? Sx.AccentPress : (_hover ? Sx.AccentHover : Sx.Accent); fg = Color.Black; }
        else { bg = _pressed ? Color.FromArgb(50, 50, 50) : (_hover ? Color.FromArgb(54, 54, 54) : Color.FromArgb(45, 45, 45)); fg = Color.White; }

        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = Sx.RoundRect(r, 6))
        using (var brush = new SolidBrush(bg))
            g.FillPath(brush, path);

        if (Variant == Style.Secondary)
        {
            using var pen = new Pen(Color.FromArgb(70, 70, 70));
            using var path = Sx.RoundRect(r, 6);
            g.DrawPath(pen, path);
        }
        TextRenderer.DrawText(g, Text, Sx.FontBody, r, fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

public class ColorSwatch : Control
{
    public Color SelectedColor { get; set; } = Color.White;
    private bool _hover;

    public ColorSwatch()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Size = new Size(60, 24);
        Cursor = Cursors.Hand;
    }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);

        using (var path = Sx.RoundRect(r, 6))
        {
            g.SetClip(path);
            int size = 6;
            using (var b1 = new SolidBrush(Color.FromArgb(200, 200, 200)))
            using (var b2 = new SolidBrush(Color.FromArgb(255, 255, 255)))
            {
                for (int y = r.Y; y < r.Bottom; y += size)
                    for (int x = r.X; x < r.Right; x += size)
                    {
                        var rect = new Rectangle(x, y, Math.Min(size, r.Right - x), Math.Min(size, r.Bottom - y));
                        g.FillRectangle(((x / size) + (y / size)) % 2 == 0 ? b1 : b2, rect);
                    }
            }
            g.ResetClip();
        }

        using (var path = Sx.RoundRect(r, 6))
        using (var brush = new SolidBrush(SelectedColor))
            g.FillPath(brush, path);

        using var pen = new Pen(_hover ? Sx.Accent : Color.FromArgb(80, 80, 80));
        using var path2 = Sx.RoundRect(r, 6);
        g.DrawPath(pen, path2);
    }
}

public class RoundedPanel : Panel
{
    public int Radius { get; set; } = 8;
    public Color FillColor { get; set; } = Sx.CardDark;
    public Color BorderColor { get; set; } = Color.Transparent;

    public RoundedPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);

        using (var path = Sx.RoundRect(r, Radius))
        using (var brush = new SolidBrush(FillColor))
            g.FillPath(brush, path);

        if (BorderColor != Color.Transparent)
        {
            using var pen = new Pen(BorderColor);
            using var path = Sx.RoundRect(r, Radius);
            g.DrawPath(pen, path);
        }
        base.OnPaint(e);
    }
}

public class ModernTextBox : Control
{
    public TextBox Inner { get; }
    private bool _hover;

    public ModernTextBox()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Inner = new TextBox { BorderStyle = BorderStyle.None, BackColor = Sx.InputBg, ForeColor = Color.White, Font = Sx.FontBody };
        Inner.GotFocus += (s, e) => Invalidate();
        Inner.LostFocus += (s, e) => Invalidate();
        Controls.Add(Inner);
        Height = 32;
    }

    [AllowNull]
    public override string Text
    {
        get => Inner.Text;
        set => Inner.Text = value ?? string.Empty;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Inner != null) Inner.SetBounds(10, (Height - Inner.PreferredHeight) / 2, Width - 20, Inner.PreferredHeight);
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Inner.Focus(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);

        using (var path = Sx.RoundRect(r, 6))
        using (var brush = new SolidBrush(Sx.InputBg))
            g.FillPath(brush, path);

        var borderColor = Inner.Focused ? Sx.Accent : (_hover ? Color.FromArgb(75, 75, 75) : Sx.BorderDark);
        using var pen = new Pen(borderColor, Inner.Focused ? 1.5f : 1f);
        using var path2 = Sx.RoundRect(r, 6);
        g.DrawPath(pen, path2);
    }
}

public class ModernNumeric : Control
{
    public TextBox Inner { get; }
    public event EventHandler? ValueChanged;

    private readonly decimal _min, _max;
    private decimal _value;
    private bool _hover, _hoverUp, _hoverDown;

    public decimal Value
    {
        get => _value;
        set
        {
            decimal newVal = Math.Clamp(value, _min, _max);
            if (_value != newVal) { _value = newVal; Inner.Text = _value.ToString("0.##"); ValueChanged?.Invoke(this, EventArgs.Empty); }
        }
    }

    public ModernNumeric(decimal min, decimal max)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Height = 32;
        _min = min;
        _max = max;
        _value = min;

        Inner = new TextBox { BorderStyle = BorderStyle.None, BackColor = Sx.InputBg, ForeColor = Color.White, Font = Sx.FontBody, Text = _value.ToString("0.##") };
        Inner.GotFocus += (s, e) => Invalidate();
        Inner.LostFocus += (s, e) => Invalidate();
        Inner.TextChanged += (s, e) =>
        {
            if (decimal.TryParse(Inner.Text, out decimal v))
                if (_value != v) { _value = Math.Clamp(v, _min, _max); ValueChanged?.Invoke(this, EventArgs.Empty); }
        };
        Inner.KeyPress += (s, e) =>
        {
            if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar) && e.KeyChar != '.') e.Handled = true;
            if (e.KeyChar == '.' && Inner.Text.Contains('.')) e.Handled = true;
        };
        Inner.Leave += (s, e) => { Inner.Text = _value.ToString("0.##"); };
        Controls.Add(Inner);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Inner != null) Inner.SetBounds(10, (Height - Inner.PreferredHeight) / 2, Width - 40, Inner.PreferredHeight);
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _hoverUp = false; _hoverDown = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        bool hoverUp = new Rectangle(Width - 30, 2, 28, Height / 2 - 2).Contains(e.Location);
        bool hoverDown = new Rectangle(Width - 30, Height / 2, 28, Height / 2 - 2).Contains(e.Location);
        if (hoverUp != _hoverUp || hoverDown != _hoverDown) { _hoverUp = hoverUp; _hoverDown = hoverDown; Invalidate(); }
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.X >= Width - 30)
        {
            if (e.Y < Height / 2) Value += 1;
            else Value -= 1;
        }
        else Inner.Focus();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);

        using (var path = Sx.RoundRect(r, 6))
        using (var brush = new SolidBrush(Sx.InputBg))
            g.FillPath(brush, path);

        var borderColor = Inner.Focused ? Sx.Accent : (_hover ? Color.FromArgb(75, 75, 75) : Sx.BorderDark);
        using var pen = new Pen(borderColor, Inner.Focused ? 1.5f : 1f);
        using var path2 = Sx.RoundRect(r, 6);
        g.DrawPath(pen, path2);

        var upRect = new Rectangle(Width - 30, 2, 28, Height / 2 - 2);
        var downRect = new Rectangle(Width - 30, Height / 2, 28, Height / 2 - 2);

        if (_hoverUp) { using var b = new SolidBrush(Color.FromArgb(60, 60, 60)); using var p = Sx.RoundRect(upRect, 4); g.FillPath(b, p); }
        if (_hoverDown) { using var b = new SolidBrush(Color.FromArgb(60, 60, 60)); using var p = Sx.RoundRect(downRect, 4); g.FillPath(b, p); }

        var fg = Color.FromArgb(200, 200, 200);
        TextRenderer.DrawText(g, "\uE70E", Sx.IconFontSmall, upRect, fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        TextRenderer.DrawText(g, "\uE70D", Sx.IconFontSmall, downRect, fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

public class ModernCombo : Control
{
    private readonly string[] _items;
    private int _selectedIndex;
    private bool _hover;
    public event EventHandler? SelectedIndexChanged;
    private static readonly ModernMenuRenderer SharedRenderer = new();

    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int newIndex = Math.Max(0, Math.Min(value, _items.Length - 1));
            if (_selectedIndex != newIndex) { _selectedIndex = newIndex; Invalidate(); SelectedIndexChanged?.Invoke(this, EventArgs.Empty); }
        }
    }

    public ModernCombo(string[] items)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Height = 32;
        _items = items;
        Cursor = Cursors.Hand;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        var menu = new ModernContextMenuStrip { Renderer = SharedRenderer, Font = Sx.FontBody, ShowImageMargin = false, BackColor = Color.Transparent };
        menu.Closed += (s, ev) => menu.Dispose();
        for (int i = 0; i < _items.Length; i++)
        {
            int idx = i;
            var item = new ToolStripMenuItem(_items[i]);
            if (i == _selectedIndex) item.Font = Sx.FontBodyBold;
            item.Click += (s, ev) => { SelectedIndex = idx; };
            menu.Items.Add(item);
        }
        menu.Show(this, new Point(0, Height + 2));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);

        using (var path = Sx.RoundRect(r, 6))
        using (var brush = new SolidBrush(Sx.InputBg))
            g.FillPath(brush, path);

        var borderColor = _hover ? Color.FromArgb(75, 75, 75) : Sx.BorderDark;
        using var pen = new Pen(borderColor);
        using var path2 = Sx.RoundRect(r, 6);
        g.DrawPath(pen, path2);

        if (_items.Length > 0)
        {
            var textRect = new Rectangle(10, 0, Width - 34, Height);
            TextRenderer.DrawText(g, _items[_selectedIndex], Sx.FontBody, textRect, Color.White,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }

        var iconRect = new Rectangle(Width - 26, 0, 20, Height);
        TextRenderer.DrawText(g, "\uE70D", Sx.IconFontSmall, iconRect, Sx.TextMuted,
            TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
    }
}

public class CloseButton : Control
{
    private bool _hover;

    public CloseButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Size = new Size(40, 40);
        Cursor = Cursors.Hand;
    }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (_hover)
        {
            using var brush = new SolidBrush(Color.FromArgb(232, 17, 35));
            using var path = Sx.RoundRect(new Rectangle(6, 6, Width - 12, Height - 12), 4);
            g.FillPath(brush, path);
        }
        var fg = _hover ? Color.White : Sx.TextMuted;
        TextRenderer.DrawText(g, "\uE8BB", Sx.IconFontSmall, ClientRectangle, fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

public class FormatButton : Control
{
    public string Glyph { get; set; } = "";
    private bool _checked;
    public bool Checked { get => _checked; set { _checked = value; Invalidate(); } }
    private bool _hover;

    public FormatButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Size = new Size(28, 28);
        Cursor = Cursors.Hand;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);

        if (_checked)
        {
            using var bg = new SolidBrush(Sx.Accent);
            using var path = Sx.RoundRect(r, 4);
            g.FillPath(bg, path);
        }
        else if (_hover)
        {
            using var bg = new SolidBrush(Sx.HoverItem);
            using var path = Sx.RoundRect(r, 4);
            g.FillPath(bg, path);
        }

        var fg = _checked ? Color.Black : Sx.TextPrimary;
        TextRenderer.DrawText(g, Glyph, Sx.IconFont, ClientRectangle, fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

internal class ColorField : Control
{
    private double _hue, _saturation = 1, _value = 1;
    public event EventHandler? ColorChanged;
    public Color SelectedColor => Sx.ColorFromHsv(_hue, _saturation, _value);
    public double Hue { get => _hue; set { _hue = Math.Clamp(value, 0, 360); Invalidate(); } }

    public ColorField()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Size = new Size(200, 150);
        Cursor = Cursors.Cross;
    }

    public void SetColor(Color c) { Sx.ColorToHsv(c, out _hue, out _saturation, out _value); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); UpdateFromMouse(e.X, e.Y); }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (e.Button == MouseButtons.Left) UpdateFromMouse(e.X, e.Y); }
    private void UpdateFromMouse(int x, int y) { _saturation = (double)Math.Clamp(x, 0, Width) / Width; _value = 1.0 - ((double)Math.Clamp(y, 0, Height) / Height); Invalidate(); ColorChanged?.Invoke(this, EventArgs.Empty); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var baseColor = Sx.ColorFromHsv(_hue, 1, 1);
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var brushWhite = new LinearGradientBrush(rect, Color.White, baseColor, LinearGradientMode.Horizontal))
            g.FillRectangle(brushWhite, rect);
        using (var brushBlack = new LinearGradientBrush(rect, Color.Transparent, Color.Black, LinearGradientMode.Vertical))
            g.FillRectangle(brushBlack, rect);
        int cx = (int)(_saturation * Width), cy = (int)((1.0 - _value) * Height);
        g.DrawEllipse(Pens.Black, cx - 4, cy - 4, 8, 8);
        g.DrawEllipse(Pens.White, cx - 5, cy - 5, 10, 10);
    }
}

internal class HueSlider : Control
{
    private double _hue;
    public event EventHandler? HueChanged;
    public double Hue { get => _hue; set { _hue = Math.Clamp(value, 0, 360); Invalidate(); } }

    public HueSlider()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Width = 20;
        Cursor = Cursors.Hand;
    }

    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); UpdateFromMouse(e.Y); }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (e.Button == MouseButtons.Left) UpdateFromMouse(e.Y); }
    private void UpdateFromMouse(int y) { _hue = ((double)Math.Clamp(y, 0, Height) / Height) * 360.0; Invalidate(); HueChanged?.Invoke(this, EventArgs.Empty); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var brush = new LinearGradientBrush(rect, Color.Red, Color.Red, LinearGradientMode.Vertical);
        brush.InterpolationColors = new ColorBlend
        {
            Colors = new[] { Color.Red, Color.Yellow, Color.Lime, Color.Cyan, Color.Blue, Color.Magenta, Color.Red },
            Positions = new[] { 0f, 1f / 6, 2f / 6, 3f / 6, 4f / 6, 5f / 6, 1f }
        };
        g.FillRectangle(brush, rect);
        int thumbY = (int)((_hue / 360.0) * Height);
        g.DrawLine(Pens.White, 0, thumbY, Width, thumbY);
        g.DrawLine(Pens.Black, 0, thumbY - 1, Width, thumbY - 1);
        g.DrawLine(Pens.Black, 0, thumbY + 1, Width, thumbY + 1);
    }
}

internal class AlphaSlider : Control
{
    private int _value = 255;
    public event EventHandler? ValueChanged;
    public Color BaseColor { get; set; } = Color.White;
    public int Value { get => _value; set { if (_value != value) { _value = Math.Clamp(value, 0, 255); Invalidate(); ValueChanged?.Invoke(this, EventArgs.Empty); } } }

    public AlphaSlider()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Height = 24;
        Cursor = Cursors.Hand;
    }

    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); UpdateFromMouse(e.X); }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (e.Button == MouseButtons.Left) UpdateFromMouse(e.X); }
    private void UpdateFromMouse(int x) => Value = (int)((float)Math.Clamp(x, 0, Width) / Width * 255);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        int size = 8;

        using (var b1 = new SolidBrush(Color.FromArgb(200, 200, 200)))
        using (var b2 = new SolidBrush(Color.FromArgb(255, 255, 255)))
        {
            for (int y = r.Y; y < r.Bottom; y += size)
                for (int x = r.X; x < r.Right; x += size)
                {
                    var rect = new Rectangle(x, y, Math.Min(size, r.Right - x), Math.Min(size, r.Bottom - y));
                    g.FillRectangle(((x / size) + (y / size)) % 2 == 0 ? b1 : b2, rect);
                }
        }

        using (var brush = new LinearGradientBrush(r, Color.Transparent, BaseColor, LinearGradientMode.Horizontal))
        using (var path = Sx.RoundRect(r, 4))
            g.FillPath(brush, path);

        using (var pen = new Pen(Color.FromArgb(100, 100, 100)))
        using (var path = Sx.RoundRect(r, 4))
            g.DrawPath(pen, path);

        int thumbX = (int)((float)Value / 255 * (Width - 1));
        var thumbRect = new Rectangle(thumbX - 6, 2, 12, Height - 4);
        g.FillEllipse(Brushes.White, thumbRect);
    }
}

public class ModernColorDialog : Form
{
    public Color Color
    {
        get => Color.FromArgb(_alpha, _color);
        set { _alpha = value.A; _color = Color.FromArgb(255, value); UpdateControls(); }
    }

    private int _alpha = 255;
    private Color _color = Color.White;
    private ColorField _colorField = null!;
    private HueSlider _hueSlider = null!;
    private AlphaSlider _alphaSlider = null!;
    private ModernTextBox _hexBox = null!;
    private ModernNumeric _alphaNum = null!;
    private Panel _preview = null!;
    private bool _isUpdating;

    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public ModernColorDialog()
    {
        FormBorderStyle = FormBorderStyle.None;
        Size = new Size(320, 390);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Sx.BgDark;
        Font = Sx.FontBody;
        TopMost = true;

        var titleBar = new Panel { Dock = DockStyle.Top, Height = 40, BackColor = Sx.SidebarDark };
        titleBar.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)0x2, IntPtr.Zero); } };
        titleBar.Controls.Add(new Label { Text = "Выбор цвета", ForeColor = Sx.TextPrimary, Font = Sx.FontSubheader, Location = new Point(15, 10), AutoSize = true });
        var btnClose = new CloseButton { Location = new Point(Width - 44, 2) };
        btnClose.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
        titleBar.Controls.Add(btnClose);

        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20) };

        _colorField = new ColorField { Location = new Point(20, 10), Size = new Size(220, 150) };
        _colorField.ColorChanged += (s, e) => { if (_isUpdating) return; _isUpdating = true; _color = _colorField.SelectedColor; UpdateUI(); _isUpdating = false; };
        panel.Controls.Add(_colorField);

        _hueSlider = new HueSlider { Location = new Point(250, 10), Height = 150 };
        _hueSlider.HueChanged += (s, e) => { if (_isUpdating) return; _isUpdating = true; _colorField.Hue = _hueSlider.Hue; _color = _colorField.SelectedColor; UpdateUI(); _isUpdating = false; };
        panel.Controls.Add(_hueSlider);

        _preview = new Panel { Location = new Point(20, 180), Size = new Size(40, 32) };
        _preview.Paint += (s, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(0, 0, _preview.Width - 1, _preview.Height - 1);
            int size = 6;
            using (var b1 = new SolidBrush(Color.FromArgb(200, 200, 200)))
            using (var b2 = new SolidBrush(Color.FromArgb(255, 255, 255)))
            {
                for (int y = r.Y; y < r.Bottom; y += size)
                    for (int x = r.X; x < r.Right; x += size)
                    {
                        var rect = new Rectangle(x, y, Math.Min(size, r.Right - x), Math.Min(size, r.Bottom - y));
                        e.Graphics.FillRectangle(((x / size) + (y / size)) % 2 == 0 ? b1 : b2, rect);
                    }
            }
            using var path = Sx.RoundRect(r, 6);
            using var b = new SolidBrush(Color);
            e.Graphics.FillPath(b, path);
            using var p = new Pen(Sx.BorderDark);
            e.Graphics.DrawPath(p, path);
        };
        panel.Controls.Add(_preview);

        _hexBox = new ModernTextBox { Width = 100, Location = new Point(70, 180) };
        _hexBox.Inner.TextChanged += HexBox_TextChanged;
        panel.Controls.Add(_hexBox);

        _alphaSlider = new AlphaSlider { Location = new Point(20, 230), Width = 220 };
        _alphaSlider.ValueChanged += (s, e) => { if (_isUpdating) return; _isUpdating = true; _alpha = _alphaSlider.Value; _alphaNum.Value = _alpha; UpdateUI(); _isUpdating = false; };
        panel.Controls.Add(_alphaSlider);

        _alphaNum = new ModernNumeric(0, 255) { Width = 60, Location = new Point(250, 226) };
        _alphaNum.ValueChanged += (s, e) => { if (_isUpdating) return; _isUpdating = true; _alpha = (int)_alphaNum.Value; _alphaSlider.Value = _alpha; UpdateUI(); _isUpdating = false; };
        panel.Controls.Add(_alphaNum);

        var btnOk = new RoundButton { Text = "ОК", Variant = RoundButton.Style.Primary, Width = 120, Height = 36, Location = new Point(20, 280) };
        btnOk.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };
        var btnCancel = new RoundButton { Text = "Отмена", Variant = RoundButton.Style.Secondary, Width = 120, Height = 36, Location = new Point(160, 280) };
        btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
        panel.Controls.Add(btnOk);
        panel.Controls.Add(btnCancel);

        Controls.Add(panel);
        Controls.Add(titleBar);

        Load += (s, e) => { try { int pref = 2; DwmSetWindowAttribute(Handle, 33, ref pref, sizeof(int)); } catch { } };
    }

    private void UpdateUI()
    {
        _hexBox.Text = $"#{_alpha:X2}{_color.R:X2}{_color.G:X2}{_color.B:X2}";
        _alphaSlider.BaseColor = _color;
        _alphaSlider.Invalidate();
        _preview.Invalidate();
    }

    private void UpdateControls()
    {
        if (_colorField == null) return;
        _isUpdating = true;
        _colorField.SetColor(_color);
        _hueSlider.Hue = _colorField.Hue;
        _alphaSlider.Value = _alpha;
        _alphaNum.Value = _alpha;
        UpdateUI();
        _isUpdating = false;
    }

    private void HexBox_TextChanged(object? sender, EventArgs e)
    {
        if (_isUpdating) return;
        string hex = _hexBox.Text.TrimStart('#');

        if (hex.Length == 8 && int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out int val8))
        {
            _isUpdating = true;
            _alpha = (val8 >> 24) & 0xFF;
            _color = Color.FromArgb(255, (val8 >> 16) & 0xFF, (val8 >> 8) & 0xFF, val8 & 0xFF);
            _colorField.SetColor(_color);
            _hueSlider.Hue = _colorField.Hue;
            _alphaSlider.Value = _alpha;
            _alphaNum.Value = _alpha;
            UpdateUI();
            _isUpdating = false;
        }
        else if (hex.Length == 6 && int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out int val6))
        {
            _isUpdating = true;
            _color = Color.FromArgb(255, (val6 >> 16) & 0xFF, (val6 >> 8) & 0xFF, val6 & 0xFF);
            _colorField.SetColor(_color);
            _hueSlider.Hue = _colorField.Hue;
            UpdateUI();
            _isUpdating = false;
        }
    }
}