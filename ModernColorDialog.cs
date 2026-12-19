using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace EndlessDesktop;

public class ModernColorDialog : Form
{
    private int _alpha = 255;
    private double _h, _s = 1, _v = 1;
    private bool _sync;

    private readonly SvField _field;
    private readonly HueBar _hue;
    private readonly AlphaBar _alphaBar;
    private readonly Panel _preview = new();
    private readonly ModernTextBox _hex = new() { Width = 120 };
    private readonly Label _lbl = new();
    private readonly FlowLayoutPanel _presets;

    /// Пресеты цветов: тема может задать --color-presets: #fff, #000, ...
    private static Color[] CurrentPresets()
    {
        string? raw = Css.CssSkin.TokenText("color-presets");
        if (!string.IsNullOrWhiteSpace(raw))
        {
            var list = new List<Color>();
            var resolver = new Css.CssValueResolver(CssTheme.Current.RawVariables, new List<Css.CssDiagnostic>(),
                new Css.CssPosition(CssTheme.Current.Source, 1, 1));
            foreach (var part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (resolver.TryColor(part, out var c)) list.Add(c);
            if (list.Count > 0) return list.ToArray();
        }
        return PresetColors;
    }

    private static readonly Color[] PresetColors =
    {
        Color.White, Color.Black, Color.FromArgb(96, 205, 255), Color.FromArgb(255, 50, 150),
        Color.FromArgb(255, 200, 87), Color.FromArgb(123, 228, 149), Color.FromArgb(180, 120, 255),
        Color.FromArgb(250, 220, 100), Color.FromArgb(200, 30, 30, 35), Color.FromArgb(0, 120, 215)
    };

    public Color Color
    {
        get => Color.FromArgb(_alpha, Hsv(_h, _s, _v));
        set { _alpha = value.A; ToHsv(value, out _h, out _s, out _v); SyncAll(); }
    }

    public ModernColorDialog()
    {
        FormBorderStyle = FormBorderStyle.None;
        Size = new Size(340, 430);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Sx.BgDark;
        Font = Sx.FontBody;
        TopMost = true;
        ShowInTaskbar = false;
        DialogHelpers.EnableFadeIn(this);

        var body = new Panel { Dock = DockStyle.Fill, BackColor = Sx.BgDark, Padding = new Padding(18, 10, 18, 8) };

        _field = new SvField { Location = new Point(18, 10), Size = new Size(250, 150) };
        _field.Changed += (s, e) => { if (_sync) return; _s = _field.Sat; _v = _field.Val; SyncRest(); };

        _hue = new HueBar { Location = new Point(276, 10), Size = new Size(22, 150) };
        _hue.Changed += (s, e) => { if (_sync) return; _h = _hue.Hue; _field.Hue = _h; SyncRest(); };

        _preview.Location = new Point(18, 172);
        _preview.Size = new Size(46, 30);
        _preview.Paint += (s, e) =>
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(0, 0, _preview.Width - 1, _preview.Height - 1);
            int swatchRadius = Css.CssSkin.Int("swatch", "border-radius", 6);
            using (var p = Sx.Round(r, swatchRadius)) { g.SetClip(p); Sx.Checker(g, r); g.ResetClip(); }
            using (var p = Sx.Round(r, swatchRadius)) using (var b = new SolidBrush(Color)) g.FillPath(b, p);
            using (var p = Sx.Round(r, swatchRadius)) using (var pen = new Pen(Sx.BorderDark)) g.DrawPath(pen, p);
        };

        _hex.Location = new Point(74, 172);
        _hex.Inner.PlaceholderText = "#AARRGGBB";
        _hex.Inner.LostFocus += (s, e) => ApplyHex();
        _hex.Inner.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { ApplyHex(); e.SuppressKeyPress = true; } };

        _lbl.AutoSize = true;
        _lbl.ForeColor = Sx.TextMuted;
        _lbl.BackColor = Sx.BgDark;
        _lbl.Location = new Point(206, 180);

        _alphaBar = new AlphaBar { Location = new Point(18, 214), Size = new Size(280, 24) };
        _alphaBar.Changed += (s, e) => { if (_sync) return; _alpha = _alphaBar.Value; SyncRest(); };

        _presets = new FlowLayoutPanel { Location = new Point(18, 248), Size = new Size(282, 62), BackColor = Sx.BgDark };
        Css.CssStateBinder.Attach(_presets, "color-presets");
        RebuildPresets();

        var ok = new RoundButton { Text = "OK", Variant = RoundButton.Style.Primary, Width = 130, Height = 34, Location = new Point(18, 320) };
        ok.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };
        var cancel = new RoundButton { Text = Lang.Get("Cancel"), Width = 130, Height = 34, Location = new Point(168, 320) };
        cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };

        body.Controls.AddRange(new Control[] { _field, _hue, _preview, _hex, _lbl, _alphaBar, _presets, ok, cancel });
        Controls.Add(body);
        Controls.Add(DialogHelpers.CreateTitleBar(this, Lang.Get("Color")));

        Load += (s, e) => { DialogHelpers.ApplyRoundedCorners(this); SyncAll(); };
        KeyPreview = true;
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
        CssTheme.MediaChanged += OnMediaChanged;
        FormClosed += (s, e) => CssTheme.MediaChanged -= OnMediaChanged;
    }

    private void OnMediaChanged()
    {
        if (IsDisposed) return;
        if (InvokeRequired) { BeginInvoke(new Action(OnMediaChanged)); return; }
        RebuildPresets();
        Invalidate(true);
    }

    private void RebuildPresets()
    {
        _presets.SuspendLayout();
        _presets.Controls.Clear();
        foreach (var c in CurrentPresets())
        {
            var sw = new ColorSwatch { SelectedColor = c, Width = 46, Height = 24, Margin = new Padding(0, 0, 6, 6) };
            sw.Click += (s, e) => Color = c;
            _presets.Controls.Add(sw);
        }
        _presets.ResumeLayout();
    }

    private void SyncAll()
    {
        _sync = true;
        _field.Hue = _h;
        _field.SetSV(_s, _v);
        _hue.Hue = _h;
        _alphaBar.BaseColor = Hsv(_h, _s, _v);
        _alphaBar.Value = _alpha;
        SyncRest();
        _sync = false;
    }

    private void SyncRest()
    {
        var c = Color;
        _hex.Text = "#" + c.ToArgb().ToString("X8");
        _lbl.Text = $"A {_alpha}";
        _alphaBar.BaseColor = Hsv(_h, _s, _v);
        _alphaBar.Invalidate();
        _preview.Invalidate();
    }

    private void ApplyHex()
    {
        string t = _hex.Text.Trim().TrimStart('#');
        if (t.Length == 6) t = "FF" + t;
        if (t.Length == 8 && int.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int a))
            Color = Color.FromArgb(a);
        else
            SyncRest();
    }

    internal static Color Hsv(double h, double s, double v)
    {
        h = Math.Clamp(h, 0, 359.999);
        s = Math.Clamp(s, 0, 1);
        v = Math.Clamp(v, 0, 1);
        int hi = (int)Math.Floor(h / 60) % 6;
        double f = h / 60 - Math.Floor(h / 60);
        int vv = (int)Math.Round(v * 255);
        int p = (int)Math.Round(v * (1 - s) * 255);
        int q = (int)Math.Round(v * (1 - f * s) * 255);
        int t = (int)Math.Round(v * (1 - (1 - f) * s) * 255);
        return hi switch
        {
            0 => Color.FromArgb(vv, t, p),
            1 => Color.FromArgb(q, vv, p),
            2 => Color.FromArgb(p, vv, t),
            3 => Color.FromArgb(p, q, vv),
            4 => Color.FromArgb(t, p, vv),
            _ => Color.FromArgb(vv, p, q)
        };
    }

    internal static void ToHsv(Color c, out double h, out double s, out double v)
    {
        int max = Math.Max(c.R, Math.Max(c.G, c.B));
        int min = Math.Min(c.R, Math.Min(c.G, c.B));
        h = c.GetHue();
        s = max == 0 ? 0 : 1d - (double)min / max;
        v = max / 255d;
    }

    private sealed class SvField : Control
    {
        public double Hue;
        public double Sat = 1;
        public double Val = 1;
        public event EventHandler? Changed;

        public SvField()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Cross;
        }

        public void SetSV(double s, double v) { Sat = Math.Clamp(s, 0, 1); Val = Math.Clamp(v, 0, 1); Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Pick(e.Location); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (e.Button == MouseButtons.Left) Pick(e.Location); }

        private void Pick(Point p)
        {
            Sat = Math.Clamp(p.X / (double)Math.Max(1, Width), 0, 1);
            Val = 1 - Math.Clamp(p.Y / (double)Math.Max(1, Height), 0, 1);
            Invalidate();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            using (var b = new LinearGradientBrush(r, Color.White, Hsv(Hue, 1, 1), LinearGradientMode.Horizontal)) g.FillRectangle(b, r);
            using (var b = new LinearGradientBrush(r, Color.Transparent, Color.Black, LinearGradientMode.Vertical)) g.FillRectangle(b, r);
            using (var pen = new Pen(Sx.BorderDark)) g.DrawRectangle(pen, r);
            int cx = (int)(Sat * (Width - 1)), cy = (int)((1 - Val) * (Height - 1));
            g.DrawEllipse(Pens.Black, cx - 5, cy - 5, 10, 10);
            g.DrawEllipse(Pens.White, cx - 4, cy - 4, 8, 8);
        }
    }

    private sealed class HueBar : Control
    {
        private double _hue;
        public double Hue { get => _hue; set { _hue = Math.Clamp(value, 0, 359.9); Invalidate(); } }
        public event EventHandler? Changed;

        public HueBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Pick(e.Y); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (e.Button == MouseButtons.Left) Pick(e.Y); }

        private void Pick(int y)
        {
            _hue = Math.Clamp(y / (double)Math.Max(1, Height - 1), 0, 1) * 359.9;
            Invalidate();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var r = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            using (var b = new LinearGradientBrush(r, Color.Red, Color.Red, LinearGradientMode.Vertical))
            {
                b.InterpolationColors = new ColorBlend
                {
                    Colors = new[] { Color.Red, Color.Yellow, Color.Lime, Color.Cyan, Color.Blue, Color.Magenta, Color.Red },
                    Positions = new[] { 0f, 1f / 6, 2f / 6, 0.5f, 4f / 6, 5f / 6, 1f }
                };
                g.FillRectangle(b, r);
            }
            using (var pen = new Pen(Sx.BorderDark)) g.DrawRectangle(pen, r);
            int y = (int)(_hue / 359.9 * (Height - 1));
            g.DrawLine(Pens.Black, 0, y - 1, Width, y - 1);
            g.DrawLine(Pens.White, 0, y, Width, y);
            g.DrawLine(Pens.Black, 0, y + 1, Width, y + 1);
        }
    }

    private sealed class AlphaBar : Control
    {
        private int _val = 255;
        public Color BaseColor { get; set; } = Color.White;
        public int Value { get => _val; set { _val = Math.Clamp(value, 0, 255); Invalidate(); } }
        public event EventHandler? Changed;

        public AlphaBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Pick(e.X); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (e.Button == MouseButtons.Left) Pick(e.X); }

        private void Pick(int x)
        {
            _val = (int)(Math.Clamp(x / (double)Math.Max(1, Width - 1), 0, 1) * 255);
            Invalidate();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            int bandRadius = Css.CssSkin.Int(Css.CssDom.SliderTrack, "border-radius", 5);
            using (var p = Sx.Round(r, bandRadius)) { g.SetClip(p); Sx.Checker(g, r); g.ResetClip(); }
            using (var p = Sx.Round(r, bandRadius))
            using (var b = new LinearGradientBrush(r, Color.Transparent, BaseColor, LinearGradientMode.Horizontal)) g.FillPath(b, p);
            using (var p = Sx.Round(r, bandRadius)) using (var pen = new Pen(Sx.BorderDark)) g.DrawPath(pen, p);
            int x = (int)(_val / 255f * (Width - 2));
            using (var tb = new SolidBrush(Color.White)) g.FillEllipse(tb, x - 5, 3, 12, Height - 7);
            using (var tp = new Pen(Color.FromArgb(90, 0, 0, 0))) g.DrawEllipse(tp, x - 5, 3, 12, Height - 7);
        }
    }
}
