using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace EndlessDesktop.Css;

/// <summary>
/// Связывает состояние WinForms-контрола с CSS-состоянием (:hover, :focus, :active, :disabled, :checked)
/// и перерисовывает контрол при изменении.
///
/// focus-visible выставляется ТОЛЬКО при фокусе с клавиатуры (Tab/стрелки/горячие клавиши):
/// клик мышью даёт обычный :focus. Для стандартных контролов применяются только те свойства,
/// которые WinForms реально умеет (BackColor/ForeColor/Font); остальное документировано.
/// </summary>
public static class CssStateBinder
{
    private sealed class Hook
    {
        public CssState State;
        public bool KeyboardFocus;
        public Control? Owner;
    }

    private static readonly Dictionary<Control, Hook> Hooks = new();
    private static readonly object Gate = new();

    /// Подключает отслеживание состояний у контрола (идемпотентно).
    public static void Attach(Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        lock (Gate)
        {
            if (Hooks.ContainsKey(control)) return;
        }

        var hook = new Hook { Owner = control };
        lock (Gate) Hooks[control] = hook;

        control.MouseEnter += (s, e) => Update(control, hook, CssState.Hover, true);
        control.MouseLeave += (s, e) => Update(control, hook, CssState.Hover, false);
        control.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) Update(control, hook, CssState.Active, true); };
        control.MouseUp += (s, e) => Update(control, hook, CssState.Active, false);
        control.EnabledChanged += (s, e) => Update(control, hook, CssState.Disabled, !control.Enabled);

        // Фокус: клавиатурный vs мышиный.
        control.KeyDown += (s, e) => { hook.KeyboardFocus = true; Update(control, hook, CssState.FocusVisible, true); };
        control.MouseDown += (s, e) => { hook.KeyboardFocus = false; Update(control, hook, CssState.FocusVisible, false); };
        control.Enter += (s, e) =>
        {
            Update(control, hook, CssState.Focus, true);
            Update(control, hook, CssState.FocusVisible, hook.KeyboardFocus);
        };
        control.Leave += (s, e) =>
        {
            Update(control, hook, CssState.Focus, false);
            Update(control, hook, CssState.FocusVisible, false);
        };

        if (control is CheckBox check)
            check.CheckedChanged += (s, e) => Update(control, hook, CssState.Checked, check.Checked);
        if (control is RadioButton radio)
            radio.CheckedChanged += (s, e) => Update(control, hook, CssState.Checked, radio.Checked);

        control.Disposed += (s, e) => Detach(control);

        Update(control, hook, CssState.Disabled, !control.Enabled);
        if (control is CheckBox initial) Update(control, hook, CssState.Checked, initial.Checked);
        if (control is RadioButton initialRadio) Update(control, hook, CssState.Checked, initialRadio.Checked);
    }

    /// Снимает обработчики и забывает контрол (вызывается и из Disposed).
    public static void Detach(Control control)
    {
        lock (Gate) Hooks.Remove(control);
    }

    /// Текущее состояние контрола (для отрисовки).
    public static CssState StateOf(Control control)
    {
        lock (Gate) return Hooks.TryGetValue(control, out var hook) ? hook.State : CssState.None;
    }

    /// Выставляет флаг и перерисовывает контрол только при реальном изменении.
    private static void Update(Control control, Hook hook, CssState flag, bool on)
    {
        var before = hook.State;
        hook.State = on ? hook.State | flag : hook.State & ~flag;
        if (before == hook.State) return;
        if (control.IsDisposed) return;
        try { control.Invalidate(); } catch { }
    }

    /// Дополняет состояние приложения-специфичными флагами (закреплено, раскрыто).
    public static CssState Compose(Control control, CssState extra)
        => StateOf(control) | extra;

    /// Применяет вычисленный стиль к стандартному контролу: только реально поддерживаемые свойства.
    /// Возвращает список свойств, которые WinForms не умеет применить (для документации/лога).
    public static List<string> ApplyToControl(CssStyleEngine engine, CssElement element, Control control)
    {
        var style = engine.Compute(element);
        var unsupported = new List<string>();

        if (style["background"] is { } background)
        {
            if (engine.TryColor(style, "background", out var bg, control.BackColor)) control.BackColor = bg;
        }
        if (style["color"] is { } color)
        {
            if (engine.TryColor(style, "color", out var fg, control.ForeColor)) control.ForeColor = fg;
        }
        if (style["font-size"] is { } fontSize)
        {
            if (engine.TryNumber(style, "font-size", out var size, control.Font.Size))
                control.Font = new Font(control.Font.FontFamily, (float)size, control.Font.Style);
        }

        foreach (var property in style.Values.Keys)
        {
            switch (property)
            {
                case "background":
                case "color":
                case "font-size":
                    break;
                // Эти свойства требуют кастомной отрисовки: для стандартного контрола не имитируем.
                default:
                    unsupported.Add(property);
                    break;
            }
        }
        return unsupported;
    }
}
