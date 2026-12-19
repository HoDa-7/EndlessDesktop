using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using EndlessDesktop.Css;

namespace EndlessDesktop;

/// Темы сообщества: обычный CSS-файл с переменными и правилами.
/// Пользователь кладёт .css в %AppData%\EndlessDesktop\themes и выбирает его в Настройках.
///
/// Разбор, селекторы, вычисление значений и проверки живут в EndlessDesktop.Css.
/// Этот класс — совместимый фасад: он превращает разобранную тему в плоский набор значений,
/// который читает интерфейс (Sx.ApplyTheme), и сохраняет прежний API.
public static class CssTheme
{
    /// Итоговые значения, которые читает интерфейс.
    public sealed class Values
    {
        // ── базовые ──
        public Color Bg = CssDefaults.Bg;
        public Color Sidebar = CssDefaults.Sidebar;
        public Color Card = CssDefaults.Card;
        public Color Input = CssDefaults.Input;
        public Color Border = CssDefaults.Border;
        public Color Text = CssDefaults.Text;
        public Color TextMuted = CssDefaults.TextMuted;
        public Color Accent = CssDefaults.Accent;
        public Color Danger = CssDefaults.Danger;
        public Color Hover = CssDefaults.Hover;
        public Color Selected = CssDefaults.Selected;

        public int Radius = 7;
        public int PlateRadius = 12;
        public int Spacing = 16;
        public float TitleFont = 10f;
        public int PlateHeight = 32;
        public int WindowBorder = 1;
        public float ShadowStrength = 1f;
        public int Opacity = 255;

        // ── этап 5: расширенный набор токенов ──
        public Color AccentText = CssDefaults.AccentText;
        public Color AccentHover = CssDefaults.Accent;
        public Color AccentActive = CssDefaults.Accent;
        public Color FocusRing = CssDefaults.FocusRing;
        public Color Link = CssDefaults.Link;
        public Color SelectionBg = CssDefaults.SelectionBg;
        public Color SelectionText = CssDefaults.SelectionText;
        public Color Disabled = CssDefaults.Disabled;
        public float DisabledOpacity = CssDefaults.DisabledOpacity;
        public Color Success = CssDefaults.Success;
        public Color Warning = CssDefaults.Warning;
        public Color Error = CssDefaults.Error;
        public Color Info = CssDefaults.Info;
        public Color WindowBorderColor = CssDefaults.WindowBorderColor;
        public Color Divider = CssDefaults.Divider;
        public Color ShadowColor = CssDefaults.ShadowColor;
        public int ShadowBlur = CssDefaults.ShadowBlur;
        public int BackdropBlur = CssDefaults.BackdropBlur;
        public Color ScrollbarBg = CssDefaults.ScrollbarBg;
        public Color ScrollbarThumb = CssDefaults.ScrollbarThumb;
        public Color ScrollbarThumbHover = CssDefaults.ScrollbarThumbHover;
        public Color TooltipBg = CssDefaults.TooltipBg;
        public Color TooltipText = CssDefaults.TooltipText;
        public Color BadgeBg = CssDefaults.BadgeBg;
        public Color BadgeText = CssDefaults.BadgeText;
        public Color ProgressBg = CssDefaults.ProgressBg;
        public Color ProgressFill = CssDefaults.ProgressFill;
        public Color SliderTrack = CssDefaults.SliderTrack;
        public Color SliderThumb = CssDefaults.SliderThumb;
        public Color CheckboxBg = CssDefaults.CheckboxBg;
        public Color CheckboxCheck = CssDefaults.CheckboxCheck;
        public Color TabBg = CssDefaults.TabBg;
        public Color TabActiveBg = CssDefaults.TabActiveBg;
        public Color MenuShadow = CssDefaults.MenuShadow;
        public Color IconColor = CssDefaults.IconColor;
        public Color IconColorHover = CssDefaults.IconColorHover;

        public float FontSizeBase = CssDefaults.FontSizeBase;
        public float FontSizeSmall = CssDefaults.FontSizeSmall;
        public float LineHeight = CssDefaults.LineHeight;
        public float LetterSpacing = CssDefaults.LetterSpacing;
        public int FontWeightBold = CssDefaults.FontWeightBold;
        public int SpacingDense = CssDefaults.SpacingDense;
        public int SpacingLoose = CssDefaults.SpacingLoose;
        public int TransitionDurationMs = CssDefaults.TransitionDurationMs;

        // ── этап 7: семейство шрифта, роли типографики, скорость анимации ──
        public string FontFamily = CssDefaults.FontFamily;
        public string FontFamilyMono = CssDefaults.FontFamilyMono;
        public float FontSizeTitle = CssDefaults.FontSizeTitle;
        public float FontSizeSubheader = CssDefaults.FontSizeSubheader;
        public int FontWeightNormal = CssDefaults.FontWeightNormal;
        public int FontWeightSemibold = CssDefaults.FontWeightSemibold;
        public int TitleHeight = CssDefaults.TitleHeight;
        public string TransitionEasing = CssDefaults.TransitionEasing;
        public int AnimationSpeed = CssDefaults.AnimationSpeed;

        public bool Loaded;
        public string Source = "";
        /// Диагностика (ошибки/предупреждения) с позицией файл:строка:колонка.
        public List<CssDiagnostic> Diagnostics = new();
        public CssThemeMetadata Metadata = new();
        public Dictionary<string, string> RawVariables = new(StringComparer.OrdinalIgnoreCase);
        public List<CssRule> Rules = new();
        public List<CssKeyframes> Keyframes = new();
        public Dictionary<string, byte[]> Images = new(StringComparer.OrdinalIgnoreCase);
        /// Разобранная тема целиком — из неё CssSkin строит движок каскада для отрисовки.
        public CssCompiledTheme? Compiled;

        public bool HasErrors => Diagnostics.Any(d => d.Severity == CssSeverity.Error);
    }

    public static Values Current { get; private set; } = new();

    public static string ThemesFolder => CssThemeLoader.ThemesFolder;

    /// Все .css-файлы, доступные пользователю (имя файла без расширения).
    public static List<string> Available() => CssThemeLoader.Available();

    /// Загружает тему по имени файла (без .css). Пустая строка или отсутствие файла — значения по умолчанию.
    public static Values Load(string? name)
    {
        var compiled = new CssThemeLoader().Load(name);
        return ApplyCompiled(compiled);
    }

    /// Разбор CSS из строки (используется загрузкой без файла и SelfTest).
    public static Values Parse(string css, string file = "<css>")
    {
        var theme = new CssCompiledTheme { Source = file };
        new CssThemeLoader().LoadText(css, file, theme);
        theme.Diagnostics.AddRange(CssValidator.Validate(theme));
        theme.Loaded = !theme.HasErrors;
        // Предпросмотр и тесты идут тем же путём, что и боевая загрузка: движок видит тему.
        return ApplyCompiled(theme);
    }

    private static Values ApplyCompiled(CssCompiledTheme compiled)
    {
        // Движок хранит тему целиком (с правилами и переменными внутри @media) и сам фильтрует
        // их по контексту, поэтому при смене размера окна файл перечитывать не нужно.
        CssSkin.SetTheme(compiled, CssSkin.Media);
        var values = Compile(compiled, CssSkin.Media);
        Current = values;
        return values;
    }

    /// Пересобранная тема после смены размера окна (@media по окну): плоские токены Sx обновлены,
    /// интерфейс получает уведомление через <see cref="MediaChanged"/>.
    public static void RefreshMedia()
    {
        var compiled = Current.Compiled;
        if (compiled is null) return;
        var values = Compile(compiled, CssSkin.Media);
        Current = values;
        Sx.ApplyTheme(values);
        MediaChanged?.Invoke();
    }

    /// Загружает тему, собранную не из файла (импорт из строки, тест, предпросмотр редактора).
    public static Values ApplyCss(string css, string source = "<editor>")
    {
        var theme = new CssCompiledTheme { Source = source };
        new CssThemeLoader().LoadText(css, source, theme);
        theme.Diagnostics.AddRange(CssValidator.Validate(theme));
        theme.Loaded = !theme.HasErrors;
        return ApplyCompiled(theme);
    }

    /// Событие: контекст @media изменился (размер окна) и Sx уже пересобран.
    public static event Action? MediaChanged;

    /// Превращает разобранную тему в плоские значения интерфейса.
    public static Values Compile(CssCompiledTheme theme)
    {
        var media = CssSkin.BuildMediaContext();
        return Compile(theme, media);
    }

    /// Превращает разобранную тему в плоские значения интерфейса с учётом контекста @media.
    public static Values Compile(CssCompiledTheme theme, CssMediaContext media)
    {
        var variables = theme.EffectiveVariables(media);
        var v = new Values
        {
            Source = theme.Source,
            Diagnostics = theme.Diagnostics,
            Metadata = theme.Metadata,
            RawVariables = new Dictionary<string, string>(variables, StringComparer.OrdinalIgnoreCase),
            Rules = theme.Rules,
            Keyframes = theme.Keyframes,
            Images = theme.Images,
            Loaded = theme.Loaded,
            Compiled = theme
        };

        var resolver = new CssValueResolver(variables, v.Diagnostics, new CssPosition(theme.Source, 1, 1));

        Color C(string name, Color fallback) => resolver.TryColor(Pick(theme, variables, media, name) ?? "", out var c) ? c : fallback;
        float N(string name, float fallback) => resolver.TryNumber(Pick(theme, variables, media, name) ?? "", out var n) ? (float)n : fallback;
        string S(string name, string fallback)
        {
            string? raw = Pick(theme, variables, media, name);
            if (string.IsNullOrWhiteSpace(raw)) return fallback;
            return raw.Trim().Trim('"', '\'').Trim();
        }

        // Базовые цвета.
        v.Bg = C("bg", v.Bg);
        v.Sidebar = C("sidebar", v.Sidebar);
        v.Card = C("card", v.Card);
        v.Input = C("input", v.Input);
        v.Border = C("border", v.Border);
        v.Text = C("text", v.Text);
        v.TextMuted = C("text-muted", v.TextMuted);
        v.Accent = C("accent", v.Accent);
        v.Danger = C("danger", v.Danger);
        v.Hover = C("hover", v.Hover);
        v.Selected = C("selected", v.Selected);

        // Числа и размеры.
        v.Radius = (int)N("radius", v.Radius);
        v.PlateRadius = (int)N("plate-radius", v.PlateRadius);
        v.Spacing = (int)N("spacing", v.Spacing);
        v.TitleFont = N("title-font", v.TitleFont);
        v.PlateHeight = (int)N("plate-height", v.PlateHeight);
        v.WindowBorder = Math.Max(0, (int)N("window-border", v.WindowBorder));
        v.ShadowStrength = N("shadow", v.ShadowStrength);
        v.Opacity = (int)Math.Clamp(N("opacity", v.Opacity), 0, 255);

        // Расширенный набор.
        v.AccentText = C("accent-text", CssDefaults.AccentText);
        v.AccentHover = C("accent-hover", Color.FromArgb(255,
            Math.Min(255, v.Accent.R + 24), Math.Min(255, v.Accent.G + 12), Math.Min(255, v.Accent.B + 12)));
        v.AccentActive = C("accent-active", Color.FromArgb(255,
            Math.Max(0, v.Accent.R - 18), Math.Max(0, v.Accent.G - 16), Math.Max(0, v.Accent.B - 16)));
        v.FocusRing = C("focus-ring", v.Accent);
        v.Link = C("link", v.Link);
        v.SelectionBg = C("selection-bg", v.SelectionBg);
        v.SelectionText = C("selection-text", v.SelectionText);
        v.Disabled = C("disabled", v.Disabled);
        v.DisabledOpacity = N("disabled-opacity", v.DisabledOpacity);
        v.Success = C("success", v.Success);
        v.Warning = C("warning", v.Warning);
        v.Error = C("error", v.Error);
        v.Info = C("info", v.Info);
        v.WindowBorderColor = C("window-border-color", v.Border);
        v.Divider = C("divider", v.Divider);
        v.ShadowColor = C("shadow-color", v.ShadowColor);
        v.ShadowBlur = (int)N("shadow-blur", v.ShadowBlur);
        v.BackdropBlur = (int)N("backdrop-blur", v.BackdropBlur);
        v.ScrollbarBg = C("scrollbar-bg", v.ScrollbarBg);
        v.ScrollbarThumb = C("scrollbar-thumb", v.ScrollbarThumb);
        v.ScrollbarThumbHover = C("scrollbar-thumb-hover", v.ScrollbarThumbHover);
        v.TooltipBg = C("tooltip-bg", v.TooltipBg);
        v.TooltipText = C("tooltip-text", v.TooltipText);
        v.BadgeBg = C("badge-bg", v.BadgeBg);
        v.BadgeText = C("badge-text", v.BadgeText);
        v.ProgressBg = C("progress-bg", v.ProgressBg);
        v.ProgressFill = C("progress-fill", v.ProgressFill);
        v.SliderTrack = C("slider-track", v.SliderTrack);
        v.SliderThumb = C("slider-thumb", v.SliderThumb);
        v.CheckboxBg = C("checkbox-bg", v.CheckboxBg);
        v.CheckboxCheck = C("checkbox-check", v.CheckboxCheck);
        v.TabBg = C("tab-bg", v.TabBg);
        v.TabActiveBg = C("tab-active-bg", v.TabActiveBg);
        v.MenuShadow = C("menu-shadow", v.MenuShadow);
        v.IconColor = C("icon-color", v.IconColor);
        v.IconColorHover = C("icon-color-hover", v.IconColorHover);

        v.FontSizeBase = N("font-size-base", v.FontSizeBase);
        v.FontSizeSmall = N("font-size-small", v.FontSizeSmall);
        v.LineHeight = N("line-height", v.LineHeight);
        v.LetterSpacing = N("letter-spacing", v.LetterSpacing);
        v.FontWeightBold = (int)N("font-weight-bold", v.FontWeightBold);
        v.SpacingDense = (int)N("spacing-dense", v.SpacingDense);
        v.SpacingLoose = (int)N("spacing-loose", v.SpacingLoose);
        v.TransitionDurationMs = (int)N("transition-duration", v.TransitionDurationMs);

        // Типографика по ролям и семейство шрифта: тема может сменить шрифт всего интерфейса.
        v.FontFamily = S("font-family", v.FontFamily);
        v.FontFamilyMono = S("font-family-mono", v.FontFamilyMono);
        v.FontSizeTitle = N("font-size-title", v.FontSizeTitle);
        v.FontSizeSubheader = N("font-size-subheader", v.FontSizeSubheader);
        v.FontWeightNormal = (int)N("font-weight-normal", v.FontWeightNormal);
        v.FontWeightSemibold = (int)N("font-weight-semibold", v.FontWeightSemibold);
        v.TitleHeight = (int)N("title-height", v.TitleHeight);
        v.TransitionEasing = S("transition-easing", v.TransitionEasing);
        v.AnimationSpeed = (int)N("animation-speed", v.AnimationSpeed);

        return v;
    }

    /// Значение токена: правило (по селектору) важнее, чем переменная.
    /// Правила внутри @media учитываются только при подходящем контексте: раньше тема с
    /// `@media (prefers-color-scheme: light)` перекрашивала приложение в светлое всегда.
    private static string? Pick(CssCompiledTheme theme, IReadOnlyDictionary<string, string> variables,
                                CssMediaContext media, string name)
    {
        foreach (var selector in new[] { ".window-plate", ".dialog", ":root", "*" })
        {
            foreach (var rule in theme.Rules)
            {
                if (!string.Equals(rule.Selectors.Text.Trim(), selector, StringComparison.OrdinalIgnoreCase)) continue;
                if (rule.Media is { } query && !CssMediaEvaluator.Matches(query, media)) continue;
                foreach (var decl in rule.Declarations)
                    if (string.Equals(decl.Property, name, StringComparison.OrdinalIgnoreCase)) return decl.Value;
            }
        }
        return variables.TryGetValue(name, out var raw) ? raw : null;
    }

    /// Читает значения одного CSS-свойства для элемента (для селекторов и состояний этапа 4).
    public static string? GetProperty(Values values, string selectorText, string property)
    {
        foreach (var rule in values.Rules)
        {
            if (!string.Equals(rule.Selectors.Text.Trim(), selectorText, StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var decl in rule.Declarations)
                if (string.Equals(decl.Property, property, StringComparison.OrdinalIgnoreCase)) return decl.Value;
        }
        return values.RawVariables.TryGetValue(property, out var raw) ? raw : null;
    }

    /// Пробная тема рядом с приложением — чтобы сообщество могло начать с примера.
    public static void WriteExampleIfMissing()
    {
        try
        {
            Directory.CreateDirectory(ThemesFolder);
            string path = Path.Combine(ThemesFolder, "example.css");
            if (File.Exists(path)) return;
            File.WriteAllText(path, Example);
        }
        catch (Exception ex) { Logger.Error("CssTheme.WriteExample", ex); }
    }

    public const string Example = """
/* EndlessDesktop — пример темы сообщества.
   Скопируйте файл, переименуйте и выберите тему в Настройках → Оформление.
   @theme задаёт метаданные; extends подключает тему-родителя. */

/* @theme { "name": "Example", "author": "EndlessDesktop", "version": "1.0", "dark": true } */

:root {
  --bg: #141419;
  --sidebar: #121216;
  --card: #212127;
  --input: #2c2c33;
  --border: #3a3a42;
  --text: #eeeeef;
  --text-muted: #9898a2;
  --accent: #60cdff;
  --accent-text: #0e1218;
  --accent-hover: hsl(199 100% 74%);
  --focus-ring: #60cdff;
  --danger: #c83e3e;

  --radius: 7px;
  --plate-radius: 12px;
  --spacing: 16px;
  --title-font: 10px;
  --plate-height: 32px;
  --shadow: 1;

  /* Расширенный набор: подпись на акценте, контраст держим ≥ 4.5:1. */
  --tooltip-bg: #26262e;
  --tooltip-text: #eeeeef;
  --badge-bg: var(--accent);
  --badge-text: var(--accent-text);
  --divider: rgb(48 48 56);
  --link: color-mix(in srgb, var(--accent), white 20%);
}

/* Кнопка «Открыть» на плашке окна. */
.window-plate .open { background: var(--accent); color: var(--accent-text); }

/* Кнопка закрытия. */
.window-plate .close { background: var(--danger); color: #ffffff; }
""";
}
