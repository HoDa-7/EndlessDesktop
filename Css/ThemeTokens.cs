using System;
using System.Collections.Generic;

namespace EndlessDesktop.Css;

/// <summary>Описание токена темы для редактора: имя, группа, назначение и значение по умолчанию.</summary>
public sealed class ThemeTokenInfo
{
    public ThemeTokenInfo(string name, string group, string description, string defaultValue)
    {
        Name = name; Group = group; Description = description; DefaultValue = defaultValue;
    }

    public string Name { get; }
    public string Group { get; }
    public string Description { get; }
    public string DefaultValue { get; }
    /// CSS-имя переменной, например --bg.
    public string CssName => "--" + Name;
}

/// <summary>
/// Реестр всех токенов, которые читает интерфейс. Единый источник для редактора темы,
/// линтера и документации: линтер предупреждает только о токенах, которых здесь нет.
/// </summary>
public static class ThemeTokens
{
    private static string Hex(System.Drawing.Color c) => $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";

    public static readonly IReadOnlyList<ThemeTokenInfo> All = Build();

    private static List<ThemeTokenInfo> Build()
    {
        var list = new List<ThemeTokenInfo>
        {
            // ── базовые цвета ──
            new("bg", "Цвета", "Фон холста и диалогов", Hex(CssDefaults.Bg)),
            new("sidebar", "Цвета", "Боковая панель диалогов", Hex(CssDefaults.Sidebar)),
            new("card", "Цвета", "Карточки, панели, меню", Hex(CssDefaults.Card)),
            new("input", "Цвета", "Поля ввода", Hex(CssDefaults.Input)),
            new("border", "Цвета", "Рамки элементов", Hex(CssDefaults.Border)),
            new("text", "Цвета", "Основной текст", Hex(CssDefaults.Text)),
            new("text-muted", "Цвета", "Второстепенный текст", Hex(CssDefaults.TextMuted)),
            new("accent", "Цвета", "Акцент (кнопки, выделение)", Hex(CssDefaults.Accent)),
            new("accent-text", "Цвета", "Текст на акцентном фоне", Hex(CssDefaults.AccentText)),
            new("accent-hover", "Цвета", "Акцент под курсором", Hex(CssDefaults.Accent)),
            new("accent-active", "Цвета", "Акцент нажатый", Hex(CssDefaults.Accent)),
            new("danger", "Цвета", "Опасное действие", Hex(CssDefaults.Danger)),
            new("hover", "Цвета", "Фон наведения", Hex(CssDefaults.Hover)),
            new("selected", "Цвета", "Фон выбранного", Hex(CssDefaults.Selected)),
            new("focus-ring", "Цвета", "Кольцо фокуса (focus-visible)", Hex(CssDefaults.FocusRing)),
            new("link", "Цвета", "Ссылки", Hex(CssDefaults.Link)),
            new("selection-bg", "Цвета", "Фон выделения текста", Hex(CssDefaults.SelectionBg)),
            new("selection-text", "Цвета", "Текст выделения", Hex(CssDefaults.SelectionText)),
            new("disabled", "Цвета", "Цвет недоступных элементов", Hex(CssDefaults.Disabled)),
            new("disabled-opacity", "Геометрия", "Прозрачность недоступных элементов (0–1)", "0.45"),
            new("success", "Цвета", "Успех", Hex(CssDefaults.Success)),
            new("warning", "Цвета", "Предупреждение", Hex(CssDefaults.Warning)),
            new("error", "Цвета", "Ошибка", Hex(CssDefaults.Error)),
            new("info", "Цвета", "Информация", Hex(CssDefaults.Info)),
            new("window-border-color", "Цвета", "Рамка окна на холсте", Hex(CssDefaults.WindowBorderColor)),
            new("divider", "Цвета", "Разделители", Hex(CssDefaults.Divider)),
            new("shadow-color", "Цвета", "Цвет теней", "#FF000000"),
            new("scrollbar-bg", "Цвета", "Фон полосы прокрутки", "#00000000"),
            new("scrollbar-thumb", "Цвета", "Ползунок прокрутки", "#FFB4B4B4"),
            new("scrollbar-thumb-hover", "Цвета", "Ползунок под курсором", "#FFE0E0E0"),
            new("tooltip-bg", "Цвета", "Фон всплывающей подсказки", Hex(CssDefaults.TooltipBg)),
            new("tooltip-text", "Цвета", "Текст подсказки", Hex(CssDefaults.TooltipText)),
            new("badge-bg", "Цвета", "Фон бейджа", Hex(CssDefaults.BadgeBg)),
            new("badge-text", "Цвета", "Текст бейджа", Hex(CssDefaults.BadgeText)),
            new("progress-bg", "Цвета", "Фон прогресс-бара", "#FF2C2C33"),
            new("progress-fill", "Цвета", "Заполнение прогресс-бара", Hex(CssDefaults.Accent)),
            new("slider-track", "Цвета", "Дорожка ползунка", "#FF2C2C33"),
            new("slider-thumb", "Цвета", "Бегунок ползунка", Hex(CssDefaults.Accent)),
            new("checkbox-bg", "Цвета", "Фон чекбокса/переключателя", "#FF2C2C33"),
            new("checkbox-check", "Цвета", "Галочка/включённый переключатель", Hex(CssDefaults.Accent)),
            new("tab-bg", "Цвета", "Фон вкладки", "#FF212127"),
            new("tab-active-bg", "Цвета", "Фон активной вкладки", "#FF2C2C33"),
            new("menu-shadow", "Цвета", "Тень меню", "#80000000"),
            new("icon-color", "Цвета", "Цвет иконок", Hex(CssDefaults.Text)),
            new("icon-color-hover", "Цвета", "Цвет иконок под курсором", Hex(CssDefaults.Accent)),
            new("code-bg", "Цвета", "Фон редактора кода", "#FF18181E"),
            new("code-fg", "Цвета", "Текст редактора кода", "#FFDCE0E8"),
            new("code-error", "Цвета", "Ошибки компиляции", "#FFFF9696"),
            new("paint-palette", "Рисование", "Палитра цветов рисования (список цветов через запятую)", ""),
            new("color-presets", "Рисование", "Пресеты цветов в диалоге выбора цвета (список через запятую)", ""),

            // ── геометрия ──
            new("radius", "Геометрия", "Базовое скругление", "7px"),
            new("plate-radius", "Геометрия", "Скругление плашки и диалогов", "12px"),
            new("spacing", "Геометрия", "Базовый отступ", "16px"),
            new("spacing-dense", "Геометрия", "Плотный отступ", "6px"),
            new("spacing-loose", "Геометрия", "Свободный отступ", "24px"),
            new("title-font", "Геометрия", "Размер заголовка окна (px)", "10px"),
            new("plate-height", "Геометрия", "Высота плашки окна (px)", "32px"),
            new("window-border", "Геометрия", "Толщина рамки окна", "1px"),
            new("shadow", "Геометрия", "Сила тени (множитель)", "1"),
            new("opacity", "Геометрия", "Прозрачность (0–255)", "255"),
            new("title-height", "Геометрия", "Высота заголовка диалога (px)", "32px"),
            new("shadow-blur", "Геометрия", "Размытие тени", "16px"),
            new("backdrop-blur", "Геометрия", "Размытие фона панелей", "0px"),

            // ── типографика ──
            new("font-family", "Типографика", "Семейство шрифта интерфейса", "Segoe UI"),
            new("font-family-mono", "Типографика", "Моноширинный шрифт (код)", "Consolas"),
            new("font-size-base", "Типографика", "Базовый размер шрифта", "9.5px"),
            new("font-size-small", "Типографика", "Мелкий шрифт", "8.5px"),
            new("font-size-title", "Типографика", "Размер заголовков", "15px"),
            new("font-size-subheader", "Типографика", "Размер подзаголовков", "10.5px"),
            new("font-weight-normal", "Типографика", "Обычная насыщенность", "400"),
            new("font-weight-semibold", "Типографика", "Полужирная насыщенность", "600"),
            new("font-weight-bold", "Типографика", "Жирная насыщенность", "700"),
            new("line-height", "Типографика", "Межстрочный интервал (множитель)", "1.4"),
            new("letter-spacing", "Типографика", "Межбуквенный интервал (px)", "0px"),

            // ── холст ──
            new("canvas-bg", "Холст", "Фон холста", Hex(CssDefaults.Bg)),
            new("grid-color", "Холст", "Цвет сетки", "#FF3A3A42"),
            new("grid-width", "Холст", "Толщина линий сетки", "1px"),
            new("axis-color", "Холст", "Цвет осей", "#FF4A4A54"),
            new("axis-width", "Холст", "Толщина осей", "1.5px"),
            new("grid-dot", "Холст", "Сетка точками (true/false)", "false"),
            new("snap-guide", "Холст", "Линии прилипания", "#BEFF78C8"),
            new("marquee-fill", "Холст", "Заливка рамки выделения", "#3760CDFF"),
            new("marquee-radius", "Холст", "Скругление рамки выделения", "6px"),
            new("hud-bg", "Холст", "Фон индикатора масштаба", "#BE121216"),
            new("hud-text", "Холст", "Текст индикатора масштаба", "#E6EEEEEF"),
            new("minimap-bg", "Холст", "Фон миникарты", "#AA121216"),
            new("minimap-widget", "Холст", "Виджеты на миникарте", "#AAFFC850"),
            new("zone-title-bg", "Холст", "Фон заголовка зоны", "#26EEEEEF"),
            new("file-label", "Холст", "Подписи файлов", "#E4ECECF2"),
            new("empty-hint", "Холст", "Подсказка пустого холста", "#55EEEEEF"),
            new("empty-hint-title", "Холст", "Заголовок подсказки", "#55EEEEEF"),
            new("wallpaper-image", "Холст", "Обои из темы (url с data:-URI)", "none"),
            new("wallpaper-opacity", "Холст", "Прозрачность обоев (0–1)", "1"),
            new("wallpaper-blur", "Холст", "Размытие обоев (px)", "0px"),

            // ── анимация ──
            new("transition-duration", "Анимация", "Длительность переходов", "180ms"),
            new("transition-easing", "Анимация", "Кривая переходов", "ease-out"),
            new("animation-speed", "Анимация", "Скорость сглаживания наведения (1–20)", "6"),

            // ── служебные ──
            new("theme-name", "Служебные", "Имя темы (метаданные)", ""),
            new("theme-version", "Служебные", "Версия темы (метаданные)", ""),
        };
        return list;
    }

    /// Описание токена по имени (без --) или null.
    public static ThemeTokenInfo? Find(string name)
    {
        foreach (var t in All)
            if (string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)) return t;
        return null;
    }

    /// Значение токена сейчас: из темы (RawVariables), иначе значение по умолчанию.
    public static string CurrentValue(string name)
    {
        if (CssTheme.Current.RawVariables.TryGetValue(name, out var raw) && !string.IsNullOrWhiteSpace(raw)) return raw.Trim();
        return Find(name)?.DefaultValue ?? "";
    }
}
