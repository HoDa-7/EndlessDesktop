using System;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace EndlessDesktop;

/// Тёмное поле ввода с рамкой и подсказкой. Не зависит от внутренних контролов приложения.
public sealed class TextField : Panel
{
    private readonly TextBox _box;
    private bool _focused;

    public TextBox Box => _box;
    public string Placeholder { get => _box.PlaceholderText; set => _box.PlaceholderText = value; }
    public bool Multiline { get => _box.Multiline; set { _box.Multiline = value; Relayout(); } }
    [AllowNull]
    public override string Text { get => _box.Text; set => _box.Text = value ?? ""; }
    public new event EventHandler? TextChanged { add => _box.TextChanged += value; remove => _box.TextChanged -= value; }

    public TextField()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
               | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Sx.InputBg;

        // Поле создаётся ДО установки размеров: Height/Width вызывают OnResize → Relayout,
        // а там уже используется _box (иначе — NullReferenceException в конструкторе,
        // из-за которой не открывались Настройки, редактор модов и редактор зон).
        _box = new TextBox
        {
            BorderStyle = BorderStyle.None,
            BackColor = Sx.InputBg,
            ForeColor = Sx.TextPrimary,
            Font = Sx.FontBody
        };
        _box.GotFocus += (s, e) => { _focused = true; Invalidate(); };
        _box.LostFocus += (s, e) => { _focused = false; Invalidate(); };
        Controls.Add(_box);
        Css.CssStateBinder.Attach(this, Css.CssDom.TextInput + " " + Css.CssDom.TextField);

        Height = 32;
        Width = 220;
        Relayout();
    }

    private void Relayout()
    {
        if (_box == null) return;   // вызов из OnResize во время конструирования
        int pad = 9;
        if (_box.Multiline)
        {
            _box.SetBounds(pad, pad, Math.Max(20, Width - pad * 2), Math.Max(20, Height - pad * 2));
            _box.ScrollBars = ScrollBars.Vertical;
            _box.AcceptsReturn = true;
        }
        else
        {
            _box.SetBounds(pad, Math.Max(2, (Height - _box.PreferredHeight) / 2), Math.Max(20, Width - pad * 2), _box.PreferredHeight);
        }
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Relayout(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _box.Focus(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var state = Css.CssStateBinder.StateOf(this);
        string classes = Css.CssStateBinder.ClassesOf(this);
        int radius = Css.CssSkin.Int(classes, "border-radius", 6, state, "input");
        using var path = new GraphicsPath();
        DrawHelper.RoundRectInto(path, new Rectangle(0, 0, Width - 1, Height - 1), radius);
        Color border = Css.CssSkin.Color(classes, "border-color", _focused ? Sx.Accent : Sx.BorderDark,
            _focused ? state | Css.CssState.Focus : state, "input");
        using var pen = new Pen(border, _focused ? 1.6f : 1f);
        g.DrawPath(pen, path);
    }
}
