using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;

namespace EndlessDesktop.Css;

/// <summary>Одна анимируемая величина: старт, конец, длительность, кривая.</summary>
public sealed class CssTransition
{
    public CssTransition(string name, float from, float to, int durationMs, CssEasing easing)
    {
        Name = name; From = from; To = to; DurationMs = Math.Max(0, durationMs); Easing = easing;
    }

    public string Name { get; }
    public float From { get; }
    public float To { get; }
    public int DurationMs { get; }
    public CssEasing Easing { get; }

    /// Значение в момент t (0..1).
    public float At(float t)
    {
        if (DurationMs <= 0) return To;
        float k = Easing.Evaluate(Math.Clamp(t, 0, 1));
        return From + (To - From) * k;
    }
}

/// <summary>Кривая ускорения. ease/ease-in/ease-out/ease-in-out/linear и cubic-bezier(a,b,c,d).</summary>
public sealed class CssEasing
{
    private readonly float _x1, _y1, _x2, _y2;

    private CssEasing(float x1, float y1, float x2, float y2)
    {
        _x1 = x1; _y1 = y1; _x2 = x2; _y2 = y2;
    }

    public static readonly CssEasing Linear = new(0, 0, 1, 1);
    public static readonly CssEasing Ease = new(0.25f, 0.1f, 0.25f, 1f);
    public static readonly CssEasing EaseIn = new(0.42f, 0, 1f, 1f);
    public static readonly CssEasing EaseOut = new(0, 0, 0.58f, 1f);
    public static readonly CssEasing EaseInOut = new(0.42f, 0, 0.58f, 1f);

    public static CssEasing Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return Ease;
        string v = value.Trim().ToLowerInvariant();
        return v switch
        {
            "linear" => Linear,
            "ease" => Ease,
            "ease-in" => EaseIn,
            "ease-out" => EaseOut,
            "ease-in-out" => EaseInOut,
            _ => TryBezier(v) ?? Ease
        };
    }

    private static CssEasing? TryBezier(string value)
    {
        if (!value.StartsWith("cubic-bezier(", StringComparison.OrdinalIgnoreCase)) return null;
        int close = value.IndexOf(')');
        if (close < 0) return null;
        var parts = value["cubic-bezier(".Length..close]
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length != 4) return null;
        if (!parts.All(p => float.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out _))) return null;
        var numbers = parts.Select(p => float.Parse(p, NumberStyles.Float, CultureInfo.InvariantCulture)).ToArray();
        return new CssEasing(numbers[0], numbers[1], numbers[2], numbers[3]);
    }

    /// Приближённо решает cubic-bezier по x (метод Ньютона + бисекция как запасной вариант).
    public float Evaluate(float t)
    {
        if (_x1 == _y1 && _x2 == _y2) return t;   // linear

        float x = Math.Clamp(t, 0, 1);
        float lo = 0, hi = 1;
        for (int i = 0; i < 24; i++)
        {
            float mid = (lo + hi) / 2;
            float estimate = Bezier(mid, _x1, _x2);
            if (Math.Abs(estimate - x) < 0.0005f) return Bezier(mid, _y1, _y2);
            if (estimate < x) lo = mid;
            else hi = mid;
        }
        return Bezier((lo + hi) / 2, _y1, _y2);
    }

    private static float Bezier(float t, float p1, float p2)
    {
        float u = 1 - t;
        return 3 * u * u * t * p1 + 3 * u * t * t * p2 + t * t * t;
    }
}

/// <summary>Активная CSS-анимация элемента (transition или @keyframes).</summary>
public sealed class CssAnimation
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly float _durationMs;

    public CssAnimation(string name, float durationMs, CssEasing easing, bool loop = false)
    {
        Name = name;
        _durationMs = Math.Max(1, durationMs);
        Easing = easing;
        Loop = loop;
    }

    public string Name { get; }
    public CssEasing Easing { get; }
    public bool Loop { get; }
    /// Сдвиг начала (animation-delay).
    public float DelayMs { get; set; }

    public float Progress
    {
        get
        {
            float elapsed = (float)_clock.Elapsed.TotalMilliseconds - DelayMs;
            if (elapsed <= 0) return 0;
            float t = elapsed / _durationMs;
            if (Loop) return t - (float)Math.Floor(t);
            return Math.Clamp(t, 0, 1);
        }
    }

    public bool Finished => !Loop && Progress >= 1f;

    public float Eased => Easing.Evaluate(Progress);

    public void Restart() => _clock.Restart();
}

/// <summary>
/// Разбор и применение transition/transform/filter.
/// Реализовано там, где есть кастомная отрисовка (холст, плашки, виджеты);
/// для стандартных контролов WinForms анимация не имитируется — см. docs/theming.md.
/// </summary>
public static class CssAnimationParser
{
    /// Разбирает «transition: background 160ms ease, radius 90ms linear».
    public static List<(string Property, int DurationMs, CssEasing Easing, int DelayMs)> ParseTransition(string? value)
    {
        var list = new List<(string, int, CssEasing, int)>();
        if (string.IsNullOrWhiteSpace(value)) return list;
        if (value.Trim().Equals("none", StringComparison.OrdinalIgnoreCase)) return list;

        foreach (var part in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var tokens = part.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string property = tokens.Length > 0 && !IsTime(tokens[0]) && !IsEasingToken(tokens[0]) ? tokens[0] : "all";
            int duration = 0, delay = 0;
            var easing = CssEasing.Ease;
            bool sawDuration = false;

            foreach (var token in tokens)
            {
                if (IsTime(token))
                {
                    int ms = ParseTime(token);
                    if (!sawDuration) { duration = ms; sawDuration = true; }
                    else delay = ms;
                }
                else if (IsEasingToken(token)) easing = CssEasing.Parse(token);
            }
            list.Add((property, duration, easing, delay));
        }
        return list;
    }

    /// Разбирает время: «160ms», «0.2s».
    public static int ParseTime(string value)
    {
        string v = value.Trim().ToLowerInvariant();
        if (v.EndsWith("ms") && double.TryParse(v[..^2], NumberStyles.Float, CultureInfo.InvariantCulture, out var ms)) return (int)Math.Round(ms);
        if (v.EndsWith("s") && double.TryParse(v[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var s)) return (int)Math.Round(s * 1000);
        return double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? (int)Math.Round(n) : 0;
    }

    private static bool IsTime(string token) => IsTimeToken(token);

    /// Внешняя проверка: является ли токен временем (ms/s).
    public static bool IsTimeToken(string token)
    {
        string t = token.ToLowerInvariant();
        return t.EndsWith("ms") || (t.EndsWith('s') && t.Length > 1 && (char.IsDigit(t[^2]) || t[^2] == '.'));
    }

    private static bool IsEasingToken(string token) => IsEasingTokenPublic(token);

    /// Внешняя проверка: является ли токен функцией плавности.
    public static bool IsEasingTokenPublic(string token)
    {
        string t = token.ToLowerInvariant();
        return t is "linear" or "ease" or "ease-in" or "ease-out" or "ease-in-out"
               || t.StartsWith("cubic-bezier(", StringComparison.Ordinal);
    }

    /// Разбирает «transform: translate(4px, 2px) scale(1.05) rotate(2deg)».
    public static (float TranslateX, float TranslateY, float Scale, float RotateDeg) ParseTransform(string? value)
    {
        float tx = 0, ty = 0, scale = 1, rotate = 0;
        if (string.IsNullOrWhiteSpace(value)) return (tx, ty, scale, rotate);

        foreach (var (name, args) in ParseFunctions(value))
        {
            var nums = ParseNumbers(args);
            switch (name)
            {
                case "translate":
                    tx += nums.Count > 0 ? nums[0] : 0;
                    ty += nums.Count > 1 ? nums[1] : 0;
                    break;
                case "translatex":
                    tx += nums.Count > 0 ? nums[0] : 0;
                    break;
                case "translatey":
                    ty += nums.Count > 0 ? nums[0] : 0;
                    break;
                case "scale":
                    scale *= nums.Count > 0 ? nums[0] : 1;
                    break;
                case "rotate":
                    rotate += nums.Count > 0 ? nums[0] : 0;
                    break;
            }
        }
        return (tx, ty, scale, rotate);
    }

    /// Разбирает «filter: blur(4px) brightness(1.1)». Неподдерживаемое возвращается в List для предупреждения.
    public static Dictionary<string, float> ParseFilter(string? value, out List<string> unsupported)
    {
        var map = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        unsupported = new List<string>();
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Equals("none", StringComparison.OrdinalIgnoreCase)) return map;

        foreach (var (name, args) in ParseFunctions(value))
        {
            var nums = ParseNumbers(args);
            switch (name)
            {
                case "blur":
                case "brightness":
                case "contrast":
                case "saturate":
                case "grayscale":
                case "sepia":
                case "hue-rotate":
                case "opacity":
                    map[name] = nums.Count > 0 ? nums[0] : 1;
                    break;
                case "drop-shadow":
                case "backdrop-filter":
                    unsupported.Add(name);
                    break;
                default:
                    unsupported.Add(name);
                    break;
            }
        }
        return map;
    }

    private static IEnumerable<(string Name, string Args)> ParseFunctions(string value)
    {
        int i = 0;
        while (i < value.Length)
        {
            while (i < value.Length && (char.IsWhiteSpace(value[i]) || value[i] == ',')) i++;
            int start = i;
            while (i < value.Length && (char.IsLetter(value[i]) || value[i] == '-')) i++;
            if (i == start) break;
            string name = value[start..i].ToLowerInvariant();
            while (i < value.Length && char.IsWhiteSpace(value[i])) i++;
            if (i >= value.Length || value[i] != '(') continue;
            int close = value.IndexOf(')', i);
            if (close < 0) break;
            string args = value[(i + 1)..close];
            i = close + 1;
            yield return (name, args);
        }
    }

    private static List<float> ParseNumbers(string args)
    {
        var list = new List<float>();
        foreach (var token in args.Split(new[] { ' ', ',', '/' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string cleaned = token.TrimEnd('%', 'p', 'x', 'd', 'e', 'g', 'r', 'a', 'd');
            if (float.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out float v)) list.Add(v);
        }
        return list;
    }
}
