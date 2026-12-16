using System;
using System.Collections.Generic;

namespace EndlessDesktop.Css;

/// <summary>
/// DOM-карта классов: стабильные классы и data-атрибуты для всех элементов интерфейса.
/// Одна точка правды — её используют и код оформления, и документация docs/theming.md.
/// </summary>
public static class CssDom
{
    // ── корень и фон ──
    public const string Canvas = "canvas";
    public const string CanvasGrid = "canvas-grid";
    public const string CanvasAxes = "canvas-axes";
    public const string Wallpaper = "wallpaper";
    public const string Hover = "is-hover";
    public const string Selected = "is-selected";
    public const string Active = "is-active";
    public const string Disabled = "is-disabled";
    public const string Focused = "is-focused";

    // ── окна ──
    public const string Window = "window";
    public const string WindowFrame = "window-frame";
    public const string WindowTitlebar = "window-titlebar";
    public const string WindowTitle = "window-title";
    public const string WindowButton = "window-button";
    public const string WindowButtonClose = "window-button-close";
    public const string WindowButtonMinimize = "window-button-minimize";
    public const string WindowButtonOpen = "window-button-open";
    public const string WindowButtonPin = "window-button-pin";
    public const string WindowGrip = "window-grip";
    public const string WindowShadow = "window-shadow";

    // ── виджеты ──
    public const string Widget = "widget";
    public const string WidgetBody = "widget-body";
    public const string WidgetTitle = "widget-title";

    // ── зоны ──
    public const string Zone = "zone";
    public const string ZoneTitle = "zone-title";
    public const string ZoneGrip = "zone-grip";

    // ── панели холста ──
    public const string Hud = "hud";
    public const string Minimap = "minimap";
    public const string MinimapViewport = "minimap-viewport";
    public const string SnapGuide = "snap-guide";
    public const string PaintPanel = "paint-panel";
    public const string PaintTool = "paint-tool";

    // ── диалоги ──
    public const string Dialog = "dialog";
    public const string DialogTitlebar = "dialog-titlebar";
    public const string DialogTitle = "dialog-title";
    public const string DialogFooter = "dialog-footer";
    public const string DialogBody = "dialog-body";
    public const string Card = "card";
    public const string Header = "header";

    // ── элементы управления ──
    public const string Button = "button";
    public const string ButtonPrimary = "button-primary";
    public const string ButtonSecondary = "button-secondary";
    public const string ButtonDanger = "button-danger";
    public const string ButtonClose = "button-close";
    public const string Tab = "tab";
    public const string TabActive = "tab-active";
    public const string Menu = "menu";
    public const string MenuItem = "menu-item";
    public const string Tooltip = "tooltip";
    public const string Badge = "badge";
    public const string Progress = "progress";
    public const string ProgressFill = "progress-fill";
    public const string Slider = "slider";
    public const string SliderTrack = "slider-track";
    public const string SliderThumb = "slider-thumb";
    public const string Checkbox = "checkbox";
    public const string CheckboxBox = "checkbox-box";
    public const string CheckboxCheck = "checkbox-check";
    public const string Toggle = "toggle";
    public const string TextInput = "text-input";
    public const string TextField = "text-field";
    public const string Scrollbar = "scrollbar";
    public const string ScrollbarThumb = "scrollbar-thumb";
    public const string List = "list";
    public const string ListItem = "list-item";

    /// Таблица классов для документации: класс → где применяется.
    public static IReadOnlyList<(string Class, string Where, string Notes)> Table { get; } = new[]
    {
        (Canvas, "корневой холст (Form1)", "фон, сетка, оси"),
        (Wallpaper, "слой обоев под окнами", "background-image, data:-URI"),
        (Window, "каждое окно на холсте", "data-state=shown|minimized|foreground"),
        (WindowFrame, "рамка превью окна", "border, box-shadow; состояние :hover/:selected"),
        (WindowTitlebar, "плашка заголовка окна", "появляется при наведении или --show-titlebar"),
        (WindowTitle, "текст заголовка окна", "color, font-size"),
        (WindowButtonClose, "кнопка закрытия окна", "по умолчанию красная, :hover/:active"),
        (WindowButtonMinimize, "кнопка сворачивания", "реагирует на :hover/:active"),
        (WindowButtonOpen, "кнопка «открыть» на плашке", "accent-фон"),
        (WindowButtonPin, "кнопка закрепления", ":checked, когда окно закреплено"),
        (WindowGrip, "угол изменения размера", "курсор и подсветка при наведении"),
        (Widget, "виджет мода на холсте", "data-widget-id"),
        (Zone, "рабочая зона", "фон, границы, заголовок"),
        (Hud, "индикатор масштаба", "скрывается по настройке"),
        (Minimap, "миникарта", "viewport-рамка внутри"),
        (Dialog, "все модальные диалоги", "фон, скругление, тень"),
        (DialogTitlebar, "заголовок диалога", "перетаскивание, кнопка закрытия"),
        (Card, "карточки настроек", "фон --card, скругление --radius"),
        (Button, "все кнопки", "варианты через button-primary/secondary/danger"),
        (Tab, "вкладки настроек", "tab-active для выбранной"),
        (Menu, "контекстное меню", "menu-shadow, скругление"),
        (Tooltip, "всплывающие подсказки", "tooltip-bg/tooltip-text"),
        (Badge, "бейджи и счётчики", "badge-bg/badge-text"),
        (Progress, "индикаторы прогресса", "progress-bg/progress-fill"),
        (Slider, "ползунки (ModernNumeric)", "slider-track/slider-thumb"),
        (Checkbox, "чекбоксы и переключатели", ":checked, :disabled"),
        (TextInput, "поля ввода (TextField/ModernTextBox)", ":focus, :focus-visible"),
        (Scrollbar, "полосы прокрутки", "кастомная отрисовка в списках"),
        (List, "списки (палитра команд, меню)", "list-item :hover/:selected"),
    };

    /// data-атрибуты, которые выставляет приложение.
    public static IReadOnlyList<(string Attribute, string Values, string Where)> Attributes { get; } = new[]
    {
        ("data-state", "shown | minimized | foreground", "окно на холсте"),
        ("data-window-id", "hwnd:<hex>", "окно на холсте"),
        ("data-kind", "primary | secondary | danger", "кнопка"),
        ("data-widget-id", "строка", "виджет"),
        ("data-zone-id", "строка", "зона"),
        ("data-theme", "dark | light", "корень"),
        ("data-reduced-motion", "true | false", "корень"),
        ("data-forced-colors", "true | false", "корень"),
    };
}
