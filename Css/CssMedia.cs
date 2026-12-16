using System;
using System.Globalization;
using System.Linq;

namespace EndlessDesktop.Css;

/// <summary>
/// Контекст для @media: системная тема, «уменьшить движение», режим высокой контрастности,
/// текущий размер окна (для min-width/max-width).
/// </summary>
public sealed class CssMediaContext
{
    /// Система в тёмной теме (по умолчанию приложение тёмное).
    public bool PrefersDark { get; set; } = true;
    /// Пользователь просил уменьшить анимацию.
    public bool PrefersReducedMotion { get; set; }
    /// Включён режим высокой контрастности Windows (forced-colors).
    public bool ForcedColors { get; set; }
    /// Ширина клиентской области окна — для (min-width: …).
    public int Width { get; set; } = 1920;
    public int Height { get; set; } = 1080;

    /// Считывает системные настройки. Ошибки не ломают интерфейс.
    public static CssMediaContext FromSystem()
    {
        var ctx = new CssMediaContext();
        try
        {
            ctx.PrefersDark = !IsLightAppsTheme();
            ctx.PrefersReducedMotion = DialogHelpers.ReduceMotion;
            ctx.ForcedColors = System.Windows.Forms.SystemInformation.HighContrast;
        }
        catch { }
        return ctx;
    }

    /// Тёмная ли тема приложений (параметр AppsUseLightTheme в реестре, значение 0 — тёмная).
    private static bool IsLightAppsTheme()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int value) return value != 0;
        }
        catch { }
        return false;
    }

    public CssMediaContext WithSize(int width, int height)
    {
        Width = width;
        Height = height;
        return this;
    }
}

/// <summary>Вычисление @media: prefers-color-scheme, prefers-reduced-motion, forced-colors, min/max-width.</summary>
public static class CssMediaEvaluator
{
    public static bool Matches(CssMediaQuery query, CssMediaContext context)
    {
        if (query.Features.Count == 0) return true;
        return query.AnyOf
            ? query.Features.Any(f => MatchesFeature(f, context))
            : query.Features.All(f => MatchesFeature(f, context));
    }

    private static bool MatchesFeature(CssMediaFeature feature, CssMediaContext context)
    {
        return feature.Name switch
        {
            "prefers-color-scheme" => feature.Value switch
            {
                null => true,
                "dark" => context.PrefersDark,
                "light" => !context.PrefersDark,
                _ => true
            },
            "prefers-reduced-motion" => feature.Value switch
            {
                null or "reduce" => context.PrefersReducedMotion,
                "no-preference" => !context.PrefersReducedMotion,
                _ => false
            },
            "forced-colors" => feature.Value switch
            {
                null or "active" => context.ForcedColors,
                "none" => !context.ForcedColors,
                _ => false
            },
            "min-width" => Compare(context.Width, feature.Value) >= 0,
            "max-width" => Compare(context.Width, feature.Value) <= 0,
            "min-height" => Compare(context.Height, feature.Value) >= 0,
            "max-height" => Compare(context.Height, feature.Value) <= 0,
            "width" => Compare(context.Width, feature.Value) == 0,
            "height" => Compare(context.Height, feature.Value) == 0,
            // Неизвестная функция не отменяет правило: лучше показать оформление, чем ничего.
            _ => true
        };
    }

    private static int Compare(int actual, string? value)
    {
        if (value is null) return 0;
        double threshold = ParseLength(value);
        return ((double)actual).CompareTo(threshold);
    }

    /// Разбирает CSS-длину: px, em (16px), rem (16px), % от 1 (для media бессмысленно, но не падаем).
    public static double ParseLength(string value)
    {
        string v = value.Trim().ToLowerInvariant();
        if (v.Length == 0) return 0;
        if (v.EndsWith("px")) v = v[..^2];
        else if (v.EndsWith("rem")) { v = v[..^3]; if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var r)) return r * 16; return 0; }
        else if (v.EndsWith("em")) { v = v[..^2]; if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var e)) return e * 16; return 0; }
        else if (v.EndsWith('%')) v = v[..^1];
        return double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : 0;
    }
}
