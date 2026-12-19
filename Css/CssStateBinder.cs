using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace EndlessDesktop.Css;

/// <summary>
/// Связывает состояние WinForms-контрола с CSS-состоянием (:hover, :focus, :active, :disabled, :checked)
/// и перерисовывает/перекрашивает контрол при изменении.
///
/// Фокус с клавиатуры даёт дополнительно :focus-visible. У каждого контрола есть набор классов
/// (<see cref="CssDom"/>), поэтому тема может обращаться к .button-primary, .text-input, .list-item
/// и т.п. Для стандартных контролов применяются только те свойства, которые WinForms реально умеет
/// (BackColor/ForeColor/Font); остальное рисуют кастомные контролы через <see cref="CssSkin"/>.
/// </summary>
public static class CssStateBinder
{
    private sealed class Hook
    {
        public CssState State;
        public bool KeyboardFocus;
        public Control? Owner;
        public string Classes = "";
        /// data-атрибуты контрола (data-kind и т.п.) — видны селекторам [data-kind="danger"].
        public Dictionary<string, string> Attrs = new(StringComparer.OrdinalIgnoreCase);
        /// Последние применённые значения: не перекрашиваем контрол без нужды.
        public Color? AppliedBack, AppliedFore;
        public float AppliedFontSize;
        public string AppliedFontFamily = "";
    }

    private static readonly Dictionary<Control, Hook> Hooks = new();
    private static readonly object Gate = new();
    private static readonly List<Control> Known = new();

    /// Подключает отслеживание состояний у контрола (идемпотентно). Классы берутся по типу контрола.
    public static void Attach(Control control) => Attach(control, null);

    /// Подключает контрол с явным списком классов (через пробел).
    public static void Attach(Control control, string? classes)
    {
        ArgumentNullException.ThrowIfNull(control);
        lock (Gate)
        {
            if (Hooks.TryGetValue(control, out var existing))
            {
                if (!string.IsNullOrWhiteSpace(classes)) existing.Classes = classes!;
                return;
            }
        }

        var hook = new Hook { Owner = control, Classes = classes ?? AutoClasses(control) };
        lock (Gate) { Hooks[control] = hook; Known.Add(control); }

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

        Apply(control);
    }

    /// Подключает дерево контролов и все добавленные позже. Вызывается диалогами в конце конструктора.
    public static void Track(Control root)
    {
        if (root == null) return;
        // Идемпотентность — по факту подключения (Hooks), а не по Tag: Tag занят под данные приложения
        // (например, ключ вкладки у кнопок навигации Настроек). Раньше здесь писали Tag="css-tracked"
        // и затирали эти ключи — все вкладки щёлкали в одну и ту же секцию.
        lock (Gate) { if (Hooks.ContainsKey(root)) return; }
        Attach(root);
        foreach (Control child in root.Controls) Track(child);
        root.ControlAdded += (s, e) => { if (e.Control is { } added) Track(added); };
    }

    /// Снимает обработчики и забывает контрол (вызывается и из Disposed).
    public static void Detach(Control control)
    {
        lock (Gate) { Hooks.Remove(control); Known.Remove(control); }
    }

    /// Текущее состояние контрола (для отрисовки).
    public static CssState StateOf(Control control)
    {
        lock (Gate) return Hooks.TryGetValue(control, out var hook) ? hook.State : CssState.None;
    }

    /// Классы контрола — то, что видят селекторы темы.
    public static string ClassesOf(Control control)
    {
        lock (Gate) return Hooks.TryGetValue(control, out var hook) ? hook.Classes : AutoClasses(control);
    }

    /// Меняет классы контрола (например, при смене варианта кнопки) и сразу переприменяет стиль.
    public static void SetClasses(Control control, string classes)
    {
        lock (Gate)
        {
            if (!Hooks.TryGetValue(control, out var hook)) return;
            if (string.Equals(hook.Classes, classes, StringComparison.Ordinal)) return;
            hook.Classes = classes;
            hook.AppliedBack = null;
            hook.AppliedFore = null;
        }
        Apply(control);
    }

    /// Ставит data-атрибут контролу и переприменяет стиль (например, data-kind="danger").
    public static void SetAttr(Control control, string name, string value)
    {
        lock (Gate)
        {
            if (!Hooks.TryGetValue(control, out var hook)) return;
            if (hook.Attrs.TryGetValue(name, out var old) && string.Equals(old, value, StringComparison.OrdinalIgnoreCase)) return;
            hook.Attrs[name] = value;
            hook.AppliedBack = null;
            hook.AppliedFore = null;
        }
        Apply(control);
    }

    /// Текущие data-атрибуты контрола.
    public static IReadOnlyDictionary<string, string> AttrsOf(Control control)
    {
        lock (Gate)
            return Hooks.TryGetValue(control, out var hook) && hook.Attrs.Count > 0
                ? new Dictionary<string, string>(hook.Attrs, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    /// Дополняет состояние приложения-специфичными флагами (закреплено, раскрыто).
    public static CssState Compose(Control control, CssState extra) => StateOf(control) | extra;

    /// Применяет стиль к стандартному контролу: только реально поддерживаемые WinForms свойства.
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

    /// Применяет CSS-стиль текущего состояния к контролу из реестра.
    /// Для кастомных контролов перекраска ограничена, а перерисовка происходит всегда.
    public static void Apply(Control control)
    {
        if (control.IsDisposed) return;
        Hook? hook;
        lock (Gate) Hooks.TryGetValue(control, out hook);
        string classes = hook?.Classes ?? AutoClasses(control);
        CssState state = hook?.State ?? CssState.None;

        var attrs = hook is not null && hook.Attrs.Count > 0 ? hook.Attrs : null;
        var style = CssSkin.Style(classes, state, TagFor(control), attrs: attrs);
        if (style is not null && hook is not null)
        {
            try
            {
                if (CssSkin.Color(classes, "background", control.BackColor, state, TagFor(control), attrs: attrs) is var bg
                    && style.Has("background") && hook.AppliedBack != bg)
                {
                    control.BackColor = bg;
                    hook.AppliedBack = bg;
                }

                if (style.Has("color")
                    && CssSkin.Color(classes, "color", control.ForeColor, state, TagFor(control), attrs: attrs) is var fg
                    && hook.AppliedFore != fg)
                {
                    control.ForeColor = fg;
                    hook.AppliedFore = fg;
                }

                string family = CssSkin.Text(classes, "font-family", state, TagFor(control), attrs: attrs)?.Trim('"', '\'') is { Length: > 0 } f
                    ? f
                    : control.Font.FontFamily.Name;
                double size = CssSkin.Number(classes, "font-size", control.Font.Size, state, TagFor(control), attrs: attrs);
                if (Math.Abs(size - hook.AppliedFontSize) > 0.01 || !string.Equals(family, hook.AppliedFontFamily, StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        control.Font = new Font(family, (float)size, control.Font.Style);
                        hook.AppliedFontSize = (float)size;
                        hook.AppliedFontFamily = family;
                    }
                    catch { /* нет такого шрифта — оставляем текущий */ }
                }
            }
            catch { /* шрифт/цвет не применился — интерфейс важнее */ }
        }

        if (!control.IsDisposed)
        {
            try { control.Invalidate(); } catch { }
        }
    }

    /// Пересчитывает оформление всех отслеживаемых контролов (после смены темы).
    public static void ReapplyAll()
    {
        List<Control> snapshot;
        lock (Gate) snapshot = new List<Control>(Known);
        foreach (var control in snapshot)
        {
            try { if (!control.IsDisposed) Apply(control); } catch { }
        }
    }

    /// Флаг и перерисовка только при реальном изменении.
    private static void Update(Control control, Hook hook, CssState flag, bool on)
    {
        var before = hook.State;
        hook.State = on ? hook.State | flag : hook.State & ~flag;
        if (before == hook.State) return;
        if (control.IsDisposed) return;
        try { Apply(control); } catch { }
    }

    /// Имя «тега» для селекторов: тип контрола в нижнем регистре, как в CSS-карте.
    public static string TagFor(Control control) => control switch
    {
        RoundButton => "button",
        CloseButton => "button",
        TextField => "input",
        ModernTextBox => "input",
        ModernNumeric => "input",
        ModernCombo => "select",
        ToggleSwitch => "switch",
        ColorSwatch => "span",
        ListBox => "ul",
        Label => "span",
        Panel => "section",
        Form => "form",
        _ => "div"
    };

    /// Классы по типу контрола: базовая карта, которую тема может переопределить своим селектором.
    public static string AutoClasses(Control control) => control switch
    {
        RoundButton b => b.Variant switch
        {
            RoundButton.Style.Primary => CssDom.Button + " " + CssDom.ButtonPrimary,
            RoundButton.Style.Danger => CssDom.Button + " " + CssDom.ButtonDanger,
            _ => CssDom.Button + " " + CssDom.ButtonSecondary
        },
        CloseButton => CssDom.Button + " " + CssDom.ButtonClose,
        TextField => CssDom.TextInput + " " + CssDom.TextField,
        ModernTextBox => CssDom.TextInput + " " + CssDom.TextField,
        ModernNumeric => CssDom.TextInput + " " + CssDom.Slider,
        ModernCombo => CssDom.TextInput,
        ToggleSwitch => CssDom.Toggle + " " + CssDom.Checkbox,
        ColorSwatch => "swatch",
        ListBox => CssDom.List,
        Label => CssDom.ListItem + " label",
        CustomScrollPanel => CssDom.Scrollbar,
        ModernContextMenuStrip => CssDom.Menu,
        FlowLayoutPanel => "row",
        Panel => "panel",
        Form => CssDom.Dialog,
        _ => "control"
    };
}
