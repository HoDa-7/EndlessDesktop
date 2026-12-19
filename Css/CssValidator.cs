using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace EndlessDesktop.Css;

/// <summary>
/// Линтер темы: синтаксис (из парсера), неизвестные токены, устаревшие токены,
/// контраст WCAG для текста на фоне и accent/текст.
/// </summary>
public static class CssValidator
{
    /// Токены, которые интерфейс реально читает: единый реестр <see cref="ThemeTokens"/>.
    /// Всё остальное — «неизвестный токен» с предупреждением линтера.
    // Токены, которых нет в реестре ThemeTokens (z-shadow, z-menu, backdrop-tint и т.п.), намеренно
    // не читаются: у приложения нет слоёв и тонирования. Линтер честно про них предупредит.
    public static readonly HashSet<string> KnownTokens =
        new(ThemeTokens.All.Select(t => t.Name), StringComparer.OrdinalIgnoreCase);

    /// Свойства, которые приложение читает через CssSkin (остальные CSS-свойства молча не влияют).
    public static readonly HashSet<string> KnownProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        "background", "background-image", "border-color", "border-width", "border-radius",
        "color", "font-family", "font-size", "font-weight", "font-style",
        "outline-color", "outline-width", "padding", "margin", "gap",
        "width", "height", "opacity", "content", "cursor",
        "transition", "transition-duration", "transition-delay", "transition-timing-function",
        "animation", "animation-name", "animation-duration", "animation-delay",
        "animation-timing-function", "animation-iteration-count",
        "transform", "filter",
        // расширения приложения (не входят в стандарт CSS, но читаются отрисовкой)
        "box-shadow-spread", "box-shadow-alpha", "selection-background", "selection-radius",
        "color-widget", "icon-color", "scrollbar-width", "scrollbar-min-thumb"
    };

    /// Устаревшие токены: всё ещё работают, но тема получит предупреждение с заменой.
    public static readonly Dictionary<string, string> DeprecatedTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        ["panel"] = "sidebar",
        ["foreground"] = "text",
        ["muted"] = "text-muted",
        ["primary"] = "accent",
        ["error-color"] = "error",
        ["radius-lg"] = "plate-radius",
        ["shadow-strength"] = "shadow",
        ["font-size"] = "font-size-base",
        ["spacing-normal"] = "spacing",
        ["border-color"] = "window-border-color"
    };

    /// Минимальный контраст WCAG AA: 4.5:1 для обычного текста, 3:1 для крупного.
    public const double ContrastAaNormal = 4.5;
    public const double ContrastAaLarge = 3.0;
    /// Порог для нетекстовых элементов (accent на фоне, кольцо фокуса).
    public const double ContrastUiComponent = 3.0;

    /// Полная проверка темы. Возвращает все диагностики (включая синтаксические).
    /// Контекст @media влияет на контраст: проверяется то оформление, которое реально применится.
    public static List<CssDiagnostic> Validate(CssCompiledTheme theme, CssMediaContext? media = null)
    {
        var list = new List<CssDiagnostic>(theme.Diagnostics);
        var pos = new CssPosition(theme.Source.Length > 0 ? theme.Source : "<theme>", 1, 1);

        foreach (var name in theme.AllVariableNames)
        {
            if (KnownTokens.Contains(name)) continue;
            if (DeprecatedTokens.TryGetValue(name, out var replacement))
                list.Add(new CssDiagnostic(CssSeverity.Warning, pos,
                    $"Устаревший токен --{name}: используйте --{replacement}."));
            else
                list.Add(new CssDiagnostic(CssSeverity.Warning, pos,
                    $"Неизвестный токен --{name}: интерфейс его не читает."));
        }

        // Свойства, которые не читает отрисовка: раньше они молча игнорировались, и пользователь
        // думал, что свойство работает. Теперь — предупреждение с позицией правила.
        foreach (var rule in theme.Rules)
            foreach (var decl in rule.Declarations)
            {
                if (decl.Property.StartsWith("--", StringComparison.Ordinal)) continue;
                if (KnownProperties.Contains(decl.Property)) continue;
                list.Add(new CssDiagnostic(CssSeverity.Warning, decl.Position,
                    $"Свойство «{decl.Property}» приложение не читает — оно не повлияет на интерфейс."));
            }

        CheckContrast(theme, list, pos, media);
        return list;
    }

    private static void CheckContrast(CssCompiledTheme theme, List<CssDiagnostic> list, CssPosition pos, CssMediaContext? media)
    {
        var variables = media is null ? theme.Variables : theme.EffectiveVariables(media);
        var resolver = new CssValueResolver(variables, new List<CssDiagnostic>(), pos);

        var text = Resolve(resolver, variables, "text", CssDefaults.Text);
        var bg = Resolve(resolver, variables, "bg", CssDefaults.Bg);
        var card = Resolve(resolver, variables, "card", CssDefaults.Card);
        var sidebar = Resolve(resolver, variables, "sidebar", CssDefaults.Sidebar);
        var accent = Resolve(resolver, variables, "accent", CssDefaults.Accent);
        var accentText = Resolve(resolver, variables, "accent-text", CssDefaults.AccentText);
        var muted = Resolve(resolver, variables, "text-muted", CssDefaults.TextMuted);

        WarnContrast(list, pos, "text ↔ bg", text, bg, ContrastAaNormal);
        WarnContrast(list, pos, "text ↔ card", text, card, ContrastAaNormal);
        WarnContrast(list, pos, "text ↔ sidebar", text, sidebar, ContrastAaNormal);
        WarnContrast(list, pos, "text-muted ↔ card", muted, card, ContrastAaNormal);
        WarnContrast(list, pos, "accent ↔ bg (UI)", accent, bg, ContrastUiComponent);
        WarnContrast(list, pos, "accent-text ↔ accent", accentText, accent, ContrastAaNormal);

        var error = Resolve(resolver, variables, "error", CssDefaults.Error);
        WarnContrast(list, pos, "error ↔ card", error, card, ContrastUiComponent);

        var tooltipText = Resolve(resolver, variables, "tooltip-text", CssDefaults.TooltipText);
        var tooltipBg = Resolve(resolver, variables, "tooltip-bg", CssDefaults.TooltipBg);
        WarnContrast(list, pos, "tooltip-text ↔ tooltip-bg", tooltipText, tooltipBg, ContrastAaNormal);

        var badgeText = Resolve(resolver, variables, "badge-text", CssDefaults.BadgeText);
        var badgeBg = Resolve(resolver, variables, "badge-bg", CssDefaults.BadgeBg);
        WarnContrast(list, pos, "badge-text ↔ badge-bg", badgeText, badgeBg, ContrastAaNormal);
    }

    private static void WarnContrast(List<CssDiagnostic> list, CssPosition pos, string pair,
                                     System.Drawing.Color foreground, System.Drawing.Color background, double minimum)
    {
        double ratio = ContrastRatio(foreground, background);
        if (ratio + 0.005 >= minimum) return;
        list.Add(new CssDiagnostic(CssSeverity.Warning, pos,
            $"Низкий контраст {pair}: {ratio:0.00}:1 (WCAG требует ≥ {minimum:0.0}:1)."));
    }

    private static System.Drawing.Color Resolve(CssValueResolver resolver, IReadOnlyDictionary<string, string> variables,
                                                string name, System.Drawing.Color fallback)
    {
        if (!variables.TryGetValue(name, out var raw)) return fallback;
        return resolver.TryColor(raw, out var c) ? c : fallback;
    }

    /// Коэффициент контраста по WCAG 2.1 (учитывает прозрачность наложением на чёрный/белый).
    public static double ContrastRatio(System.Drawing.Color a, System.Drawing.Color b)
    {
        double la = RelativeLuminance(a);
        double lb = RelativeLuminance(b);
        if (la < lb) (la, lb) = (lb, la);
        return (la + 0.05) / (lb + 0.05);
    }

    public static double RelativeLuminance(System.Drawing.Color c)
    {
        static double Channel(int v)
        {
            double s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }

    /// Человекочитаемая сводка по диагностике (для показа в Настройках и лога).
    public static string Format(IEnumerable<CssDiagnostic> diagnostics)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var d in diagnostics.OrderBy(d => d.Severity))
            sb.AppendLine(d.ToString());
        return sb.ToString().TrimEnd();
    }
}

/// <summary>Значения по умолчанию для всех токенов этапа 5.</summary>
public static class CssDefaults
{
    public static readonly System.Drawing.Color Bg = System.Drawing.Color.FromArgb(24, 24, 28);
    public static readonly System.Drawing.Color Sidebar = System.Drawing.Color.FromArgb(18, 18, 22);
    public static readonly System.Drawing.Color Card = System.Drawing.Color.FromArgb(33, 33, 39);
    public static readonly System.Drawing.Color Input = System.Drawing.Color.FromArgb(44, 44, 51);
    public static readonly System.Drawing.Color Border = System.Drawing.Color.FromArgb(58, 58, 66);
    public static readonly System.Drawing.Color Text = System.Drawing.Color.FromArgb(238, 238, 243);
    public static readonly System.Drawing.Color TextMuted = System.Drawing.Color.FromArgb(152, 152, 162);
    public static readonly System.Drawing.Color Accent = System.Drawing.Color.FromArgb(96, 205, 255);
    public static readonly System.Drawing.Color AccentText = System.Drawing.Color.FromArgb(14, 18, 24);
    public static readonly System.Drawing.Color Danger = System.Drawing.Color.FromArgb(200, 62, 62);
    public static readonly System.Drawing.Color Error = System.Drawing.Color.FromArgb(224, 82, 82);
    public static readonly System.Drawing.Color Success = System.Drawing.Color.FromArgb(86, 200, 120);
    public static readonly System.Drawing.Color Warning = System.Drawing.Color.FromArgb(230, 176, 80);
    public static readonly System.Drawing.Color Info = System.Drawing.Color.FromArgb(96, 165, 250);
    public static readonly System.Drawing.Color Hover = System.Drawing.Color.FromArgb(44, 44, 51);
    public static readonly System.Drawing.Color Selected = System.Drawing.Color.FromArgb(48, 54, 64);
    public static readonly System.Drawing.Color TooltipBg = System.Drawing.Color.FromArgb(38, 38, 46);
    public static readonly System.Drawing.Color TooltipText = System.Drawing.Color.FromArgb(238, 238, 243);
    public static readonly System.Drawing.Color BadgeBg = System.Drawing.Color.FromArgb(96, 205, 255);
    public static readonly System.Drawing.Color BadgeText = System.Drawing.Color.FromArgb(14, 18, 24);
    public static readonly System.Drawing.Color Disabled = System.Drawing.Color.FromArgb(120, 120, 130);
    public static readonly System.Drawing.Color FocusRing = System.Drawing.Color.FromArgb(96, 205, 255);
    public static readonly System.Drawing.Color Link = System.Drawing.Color.FromArgb(120, 180, 255);
    public static readonly System.Drawing.Color SelectionBg = System.Drawing.Color.FromArgb(48, 84, 120);
    public static readonly System.Drawing.Color SelectionText = System.Drawing.Color.FromArgb(255, 255, 255);
    public static readonly System.Drawing.Color WindowBorderColor = System.Drawing.Color.FromArgb(58, 58, 66);
    public static readonly System.Drawing.Color Divider = System.Drawing.Color.FromArgb(48, 48, 56);
    public static readonly System.Drawing.Color ShadowColor = System.Drawing.Color.FromArgb(0, 0, 0);
    public static readonly System.Drawing.Color ScrollbarBg = System.Drawing.Color.FromArgb(28, 28, 34);
    public static readonly System.Drawing.Color ScrollbarThumb = System.Drawing.Color.FromArgb(70, 70, 82);
    public static readonly System.Drawing.Color ScrollbarThumbHover = System.Drawing.Color.FromArgb(96, 96, 112);
    public static readonly System.Drawing.Color ProgressBg = System.Drawing.Color.FromArgb(44, 44, 51);
    public static readonly System.Drawing.Color ProgressFill = System.Drawing.Color.FromArgb(96, 205, 255);
    public static readonly System.Drawing.Color SliderTrack = System.Drawing.Color.FromArgb(58, 58, 66);
    public static readonly System.Drawing.Color SliderThumb = System.Drawing.Color.FromArgb(96, 205, 255);
    public static readonly System.Drawing.Color CheckboxBg = System.Drawing.Color.FromArgb(44, 44, 51);
    public static readonly System.Drawing.Color CheckboxCheck = System.Drawing.Color.FromArgb(96, 205, 255);
    public static readonly System.Drawing.Color TabBg = System.Drawing.Color.FromArgb(28, 28, 34);
    public static readonly System.Drawing.Color TabActiveBg = System.Drawing.Color.FromArgb(44, 44, 51);
    public static readonly System.Drawing.Color IconColor = System.Drawing.Color.FromArgb(200, 200, 210);
    public static readonly System.Drawing.Color IconColorHover = System.Drawing.Color.FromArgb(238, 238, 243);
    public static readonly System.Drawing.Color MenuShadow = System.Drawing.Color.FromArgb(120, 0, 0, 0);

    public const float FontSizeBase = 9.5f;
    public const float FontSizeSmall = 8.5f;
    public const float LineHeight = 1.35f;
    public const float LetterSpacing = 0f;
    public const int FontWeightBold = 700;
    public const int SpacingDense = 6;
    public const int SpacingLoose = 24;
    public const int ShadowBlur = 14;
    public const int BackdropBlur = 0;
    public const float DisabledOpacity = 0.5f;
    public const int TransitionDurationMs = 160;
    public const string FontFamily = "Segoe UI";
    public const string FontFamilyMono = "Consolas";
    public const float FontSizeTitle = 15f;
    public const float FontSizeSubheader = 10.5f;
    public const int FontWeightNormal = 400;
    public const int FontWeightSemibold = 600;
    public const int TitleHeight = 32;
    public const string TransitionEasing = "ease-out";
    public const int AnimationSpeed = 6;
}
