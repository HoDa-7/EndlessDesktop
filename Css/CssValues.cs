using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace EndlessDesktop.Css;

/// <summary>Результат вычисления значения: цвет, число или сырая строка.</summary>
public readonly struct CssValue
{
    private CssValue(bool ok, bool isColor, bool isNumber, System.Drawing.Color color, double number, string raw)
    { Ok = ok; IsColor = isColor; IsNumber = isNumber; Color = color; Number = number; Raw = raw; }

    public bool Ok { get; }
    public bool IsColor { get; }
    public bool IsNumber { get; }
    public System.Drawing.Color Color { get; }
    public double Number { get; }
    public string Raw { get; }

    public static CssValue Fail(string raw) => new(false, false, false, System.Drawing.Color.Empty, 0, raw);
    public static CssValue FromColor(System.Drawing.Color c, string raw) => new(true, true, false, c, 0, raw);
    public static CssValue FromNumber(double n, string raw) => new(true, false, true, System.Drawing.Color.Empty, n, raw);
}

/// <summary>
/// Вычисление значений CSS: var() с fallback и защитой от циклов, calc(), color-mix(),
/// hsl()/hsla(), lighten()/darken() как функции совместимости.
/// Неподдерживаемые конструкции дают явное предупреждение, а не молчаливый игнор.
/// </summary>
public sealed class CssValueResolver
{
    private const int MaxVarDepth = 32;

    private readonly IReadOnlyDictionary<string, string> _customProperties;
    private readonly List<CssDiagnostic> _diagnostics;
    private readonly CssPosition _position;
    private readonly HashSet<string> _resolving = new(StringComparer.OrdinalIgnoreCase);

    public CssValueResolver(IReadOnlyDictionary<string, string> customProperties,
                            List<CssDiagnostic> diagnostics, CssPosition position)
    {
        _customProperties = customProperties;
        _diagnostics = diagnostics;
        _position = position;
    }

    /// Подставляет var(--x, fallback) и возвращает итоговую строку.
    public string SubstituteVars(string raw)
    {
        if (string.IsNullOrEmpty(raw) || !raw.Contains("var(", StringComparison.OrdinalIgnoreCase)) return raw;
        string result = raw;
        for (int guard = 0; guard < MaxVarDepth && result.Contains("var(", StringComparison.OrdinalIgnoreCase); guard++)
        {
            int start = result.IndexOf("var(", StringComparison.OrdinalIgnoreCase);
            if (start < 0) break;
            int close = FindClosingParen(result, start + 3);
            if (close < 0)
            {
                Warn("Незакрытый var( — значение проигнорировано.", result);
                return raw;
            }

            string inner = result.Substring(start + 4, close - start - 4);
            var (name, fallback) = SplitFirstComma(inner);
            name = name.Trim();

            string replacement;
            if (name.StartsWith("--", StringComparison.Ordinal))
            {
                string key = name[2..];
                if (_resolving.Contains(key))
                {
                    Warn($"Циклическая ссылка var(--{key}) — подставлено значение по умолчанию.", name);
                    replacement = fallback?.Trim() ?? "";
                }
                else if (_customProperties.TryGetValue(key, out var value))
                {
                    _resolving.Add(key);
                    replacement = SubstituteVars(value);
                    _resolving.Remove(key);
                }
                else replacement = fallback?.Trim() ?? "";
            }
            else
            {
                Warn($"var() ожидает имя вида --x, получено «{name}».", name);
                replacement = fallback?.Trim() ?? "";
            }

            if (replacement.Length == 0 && result.Length == close + 1 - start)
            {
                Warn($"Переменная {name} не определена и нет fallback.", name);
                return "";
            }

            result = result[..start] + replacement + result[(close + 1)..];
        }

        if (result.Contains("var(", StringComparison.OrdinalIgnoreCase))
        {
            Warn("Слишком глубокая вложенность var() — значение проигнорировано.", raw);
            return raw;
        }
        return result.Trim();
    }

    /// Разбирает значение как цвет: #hex, rgb/rgba, hsl/hsla, именованные, lighten()/darken(), color-mix().
    public bool TryColor(string raw, out System.Drawing.Color color)
    {
        color = System.Drawing.Color.Empty;
        string value = SubstituteVars(raw).Trim();
        if (value.Length == 0) return false;

        if (TryHex(value, out color)) return true;
        if (TryRgb(value, out color)) return true;
        if (TryHsl(value, out color)) return true;
        if (TryShade(value, out color)) return true;
        if (TryColorMix(value, out color)) return true;
        if (value.Contains("calc(", StringComparison.OrdinalIgnoreCase))
        {
            if (TryCalculate(value, out var computed))
            {
                string asText = ((int)Math.Round(computed)).ToString(CultureInfo.InvariantCulture);
                if (TryRgb("rgb(" + asText + ")", out color)) return true;
            }
            Warn("calc() в цвете не вычислен — значение проигнорировано.", value);
            return false;
        }

        try
        {
            var named = System.Drawing.Color.FromName(value);
            // FromName на неизвестном имени возвращает пустой цвет с IsNamedColor=true — проверяем альфу.
            if ((named.IsKnownColor || named.IsNamedColor) && named.A > 0) { color = named; return true; }
        }
        catch { }

        Warn($"Не удалось разобрать цвет «{Shorten(value)}».", value);
        return false;
    }

    /// Разбирает значение как число: calc() и simple-единицы (px, %, …) отбрасываются.
    public bool TryNumber(string raw, out double number)
    {
        number = 0;
        string value = SubstituteVars(raw).Trim();
        if (value.Length == 0) return false;

        if (value.StartsWith("calc(", StringComparison.OrdinalIgnoreCase))
        {
            if (TryCalculate(value, out number)) return true;
            Warn("calc() не вычислен — значение проигнорировано.", value);
            return false;
        }

        // Время: --transition-duration: 300ms / 0.3s. Без этого токен «доезжал» как 300 (ok), а «0.3s» — нет.
        if (value.EndsWith("ms", StringComparison.OrdinalIgnoreCase)
            && double.TryParse(value[..^2], NumberStyles.Float, CultureInfo.InvariantCulture, out double ms))
        {
            number = ms;
            return true;
        }
        if (value.EndsWith('s') && !value.EndsWith("ms", StringComparison.OrdinalIgnoreCase)
            && double.TryParse(value[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds))
        {
            number = seconds * 1000.0;
            return true;
        }

        string stripped = value.TrimEnd('%').TrimEnd('p', 'x', 'e', 'm', 'r', 'v', 'h', 'w', 'd', 'P', 'X');
        return double.TryParse(stripped, NumberStyles.Float, CultureInfo.InvariantCulture, out number);
    }

    // ── функции ────────────────────────────────────────────────

    private bool TryCalculate(string raw, out double result)
    {
        result = 0;
        int open = raw.IndexOf('(');
        if (open < 0) return false;
        int close = FindClosingParen(raw, open);
        if (close < 0) return false;
        string expr = raw.Substring(open + 1, close - open - 1);
        try { return CssCalc.TryEvaluate(expr, out result); }
        catch (Exception ex)
        {
            Warn("Ошибка calc(): " + ex.Message, raw);
            return false;
        }
    }

    private bool TryShade(string value, out System.Drawing.Color color)
    {
        color = System.Drawing.Color.Empty;
        var m = Regex.Match(value, @"^(?<fn>lighten|darken|saturate|desaturate)\s*\((?<body>.*)\)$",
                            RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (!m.Success) return false;

        string fn = m.Groups["fn"].Value.ToLowerInvariant();
        var parts = SplitArgs(m.Groups["body"].Value);
        if (parts.Count < 2)
        {
            Warn($"{fn}() ожидает два аргумента: цвет и процент.", value);
            return false;
        }
        if (!TryColor(parts[0], out var baseColor))
        {
            Warn($"{fn}(): не удалось разобрать базовый цвет «{parts[0]}».", value);
            return false;
        }
        if (!TryNumber(parts[1], out double amount))
        {
            Warn($"{fn}(): не удалось разобрать процент «{parts[1]}».", value);
            return false;
        }

        color = fn switch
        {
            "lighten" => Shade(baseColor, amount),
            "darken" => Shade(baseColor, -amount),
            "saturate" => Saturation(baseColor, amount),
            "desaturate" => Saturation(baseColor, -amount),
            _ => baseColor
        };
        return true;
    }

    private bool TryColorMix(string value, out System.Drawing.Color color)
    {
        color = System.Drawing.Color.Empty;
        var m = Regex.Match(value, @"^color-mix\s*\((?<body>.*)\)$",
                            RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (!m.Success) return false;

        var parts = SplitArgs(m.Groups["body"].Value);
        if (parts.Count < 2)
        {
            Warn("color-mix() ожидает два цвета и необязательный процент.", value);
            return false;
        }

        // color-mix(in srgb, A, B) — первый аргумент это цветовое пространство.
        if (parts[0].StartsWith("in ", StringComparison.OrdinalIgnoreCase))
        {
            parts.RemoveAt(0);
            if (parts.Count < 2)
            {
                Warn("color-mix() ожидает два цвета после цветового пространства.", value);
                return false;
            }
        }

        double weight = 0.5;
        string first = parts[0].Trim(), second = parts[1].Trim();

        var w1 = Regex.Match(first, @"^(?<c>.*?)\s+(?<p>[\d.]+)%$");
        if (w1.Success) { first = w1.Groups["c"].Value.Trim(); weight = 1.0 - ParsePercent(w1.Groups["p"].Value) / 100.0; }
        var w2 = Regex.Match(second, @"^(?<c>.*?)\s+(?<p>[\d.]+)%$");
        if (w2.Success) { second = w2.Groups["c"].Value.Trim(); weight = ParsePercent(w2.Groups["p"].Value) / 100.0; }

        if (!TryColor(first, out var c1))
        {
            Warn($"color-mix(): не удалось разобрать «{first}».", value);
            return false;
        }
        if (!TryColor(second, out var c2))
        {
            Warn($"color-mix(): не удалось разобрать «{second}».", value);
            return false;
        }

        weight = Math.Clamp(weight, 0, 1);
        color = System.Drawing.Color.FromArgb(
            Mix(c1.A, c2.A, weight), Mix(c1.R, c2.R, weight),
            Mix(c1.G, c2.G, weight), Mix(c1.B, c2.B, weight));
        return true;

        static int Mix(int a, int b, double t) => (int)Math.Clamp(Math.Round(a * (1 - t) + b * t), 0, 255);
    }

    private bool TryHex(string value, out System.Drawing.Color color)
    {
        color = System.Drawing.Color.Empty;
        if (!value.StartsWith('#')) return false;
        string hex = value[1..];
        try
        {
            switch (hex.Length)
            {
                case 3:
                    color = System.Drawing.Color.FromArgb(255,
                        Convert.ToInt32(new string(hex[0], 2), 16),
                        Convert.ToInt32(new string(hex[1], 2), 16),
                        Convert.ToInt32(new string(hex[2], 2), 16));
                    return true;
                case 4:
                    color = System.Drawing.Color.FromArgb(
                        Convert.ToInt32(new string(hex[3], 2), 16),
                        Convert.ToInt32(new string(hex[0], 2), 16),
                        Convert.ToInt32(new string(hex[1], 2), 16),
                        Convert.ToInt32(new string(hex[2], 2), 16));
                    return true;
                case 6:
                    color = System.Drawing.Color.FromArgb(255,
                        Convert.ToInt32(hex[..2], 16), Convert.ToInt32(hex.Substring(2, 2), 16),
                        Convert.ToInt32(hex.Substring(4, 2), 16));
                    return true;
                case 8:
                    color = System.Drawing.Color.FromArgb(
                        Convert.ToInt32(hex[..2], 16), Convert.ToInt32(hex.Substring(2, 2), 16),
                        Convert.ToInt32(hex.Substring(4, 2), 16), Convert.ToInt32(hex.Substring(6, 2), 16));
                    return true;
                default:
                    Warn($"Неверная длина HEX-цвета «{value}».", value);
                    return false;
            }
        }
        catch (Exception ex)
        {
            Warn($"Ошибка разбора HEX «{value}»: {ex.Message}", value);
            return false;
        }
    }

    private bool TryRgb(string value, out System.Drawing.Color color)
    {
        color = System.Drawing.Color.Empty;
        var m = Regex.Match(value, @"^rgba?\s*\((?<body>[^)]*)\)$", RegexOptions.IgnoreCase);
        if (!m.Success) return false;
        return TryRgbBody(m.Groups["body"].Value, value, out color);
    }

    private bool TryRgbBody(string body, string source, out System.Drawing.Color color)
    {
        color = System.Drawing.Color.Empty;
        var parts = SplitArgs(body);
        if (parts.Count < 3)
        {
            Warn($"rgb() ожидает три компонента, получено {parts.Count}.", source);
            return false;
        }
        int r = ToChannel(parts[0]), g = ToChannel(parts[1]), b = ToChannel(parts[2]);
        int a = parts.Count >= 4 ? ToAlpha(parts[3]) : 255;
        color = System.Drawing.Color.FromArgb(a, r, g, b);
        return true;
    }

    private bool TryHsl(string value, out System.Drawing.Color color)
    {
        color = System.Drawing.Color.Empty;
        var m = Regex.Match(value, @"^hsla?\s*\((?<body>[^)]*)\)$", RegexOptions.IgnoreCase);
        if (!m.Success) return false;

        var parts = SplitArgs(m.Groups["body"].Value);
        if (parts.Count < 3)
        {
            Warn("hsl() ожидает три компонента.", value);
            return false;
        }

        double h = ParseAngle(parts[0]);
        double s = ParsePercent(parts[1]) / 100.0;
        double l = ParsePercent(parts[2]) / 100.0;
        int a = parts.Count >= 4 ? ToAlpha(parts[3]) : 255;

        s = Math.Clamp(s, 0, 1);
        l = Math.Clamp(l, 0, 1);

        double c = (1 - Math.Abs(2 * l - 1)) * s;
        double hp = (h % 360 + 360) % 360 / 60.0;
        double x = c * (1 - Math.Abs(hp % 2 - 1));
        (double r, double g, double b) = hp switch
        {
            < 1 => (c, x, 0.0),
            < 2 => (x, c, 0.0),
            < 3 => (0.0, c, x),
            < 4 => (0.0, x, c),
            < 5 => (x, 0.0, c),
            _ => (c, 0.0, x)
        };
        double m2 = l - c / 2;
        color = System.Drawing.Color.FromArgb(a,
            (int)Math.Clamp(Math.Round((r + m2) * 255), 0, 255),
            (int)Math.Clamp(Math.Round((g + m2) * 255), 0, 255),
            (int)Math.Clamp(Math.Round((b + m2) * 255), 0, 255));
        return true;
    }

    // ── вспомогательное ────────────────────────────────────────

    private static System.Drawing.Color Shade(System.Drawing.Color c, double percent)
    {
        double t = Math.Clamp(percent / 100.0, -1, 1);
        int R = t >= 0 ? (int)Math.Round(c.R + (255 - c.R) * t) : (int)Math.Round(c.R * (1 + t));
        int G = t >= 0 ? (int)Math.Round(c.G + (255 - c.G) * t) : (int)Math.Round(c.G * (1 + t));
        int B = t >= 0 ? (int)Math.Round(c.B + (255 - c.B) * t) : (int)Math.Round(c.B * (1 + t));
        return System.Drawing.Color.FromArgb(c.A, Math.Clamp(R, 0, 255), Math.Clamp(G, 0, 255), Math.Clamp(B, 0, 255));
    }

    private static System.Drawing.Color Saturation(System.Drawing.Color c, double percent)
    {
        double t = Math.Clamp(percent / 100.0, -1, 1);
        double gray = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
        int R = (int)Math.Clamp(Math.Round(gray + (c.R - gray) * (1 + t)), 0, 255);
        int G = (int)Math.Clamp(Math.Round(gray + (c.G - gray) * (1 + t)), 0, 255);
        int B = (int)Math.Clamp(Math.Round(gray + (c.B - gray) * (1 + t)), 0, 255);
        return System.Drawing.Color.FromArgb(c.A, R, G, B);
    }

    private static int ToChannel(string s)
    {
        s = s.Trim();
        if (s.Length == 0) return 0;
        if (s.EndsWith('%'))
        {
            double p = double.TryParse(s.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
            return (int)Math.Clamp(Math.Round(p * 2.55), 0, 255);
        }
        return (int)Math.Clamp(Math.Round(double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : 0), 0, 255);
    }

    private static int ToAlpha(string s)
    {
        s = s.Trim();
        if (s.EndsWith('%')) return (int)Math.Clamp(Math.Round(ParsePercent(s) * 2.55), 0, 255);
        double v = double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : 1;
        return (int)Math.Clamp(Math.Round(v * 255), 0, 255);
    }

    private static double ParsePercent(string s)
    {
        s = s.Trim().TrimEnd('%').Trim();
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
    }

    private static double ParseAngle(string s)
    {
        s = s.Trim().ToLowerInvariant();
        if (s.EndsWith("deg")) return ParsePercent(s[..^3]);
        if (s.EndsWith("rad")) return ParsePercent(s[..^3]) * 180 / Math.PI;
        if (s.EndsWith("turn")) return ParsePercent(s[..^4]) * 360;
        return ParsePercent(s);
    }

    /// Делит аргументы функции. Поддерживает и запятые (rgb(1, 2, 3)), и пробельный синтаксис
    /// (hsl(199 100% 69%) / rgb(1 2 3 / 50%)), который сейчас принят в CSS.
    private static List<string> SplitArgs(string body)
    {
        var list = new List<string>();
        int depth = 0;
        int start = 0;
        bool sawComma = body.Contains(',');
        for (int i = 0; i < body.Length; i++)
        {
            char c = body[i];
            if (c == '(') depth++;
            else if (c == ')') { if (depth > 0) depth--; }
            else if (depth != 0) continue;
            else if (c == ',' || c == '/')
            { list.Add(body[start..i].Trim()); start = i + 1; }
            else if (!sawComma && char.IsWhiteSpace(c))
            {
                // Пробельный синтаксис: пробел разделяет компоненты.
                string piece = body[start..i].Trim();
                if (piece.Length > 0) list.Add(piece);
                start = i + 1;
            }
        }
        string tail = body[start..].Trim();
        if (tail.Length > 0) list.Add(tail);
        return list;
    }

    private static (string Name, string? Fallback) SplitFirstComma(string inner)
    {
        int depth = 0;
        for (int i = 0; i < inner.Length; i++)
        {
            char c = inner[i];
            if (c == '(') depth++;
            else if (c == ')') { if (depth > 0) depth--; }
            else if (c == ',' && depth == 0) return (inner[..i], inner[(i + 1)..]);
        }
        return (inner, null);
    }

    private static int FindClosingParen(string text, int open)
    {
        int depth = 0;
        char quote = '\0';
        for (int i = open; i < text.Length; i++)
        {
            char c = text[i];
            if (quote != '\0') { if (c == '\\') { i++; continue; } if (c == quote) quote = '\0'; continue; }
            if (c is '"' or '\'') { quote = c; continue; }
            if (c == '(') depth++;
            else if (c == ')') { depth--; if (depth == 0) return i; }
        }
        return -1;
    }

    private void Warn(string message, string raw)
        => _diagnostics.Add(new CssDiagnostic(CssSeverity.Warning, _position, message));

    private static string Shorten(string s, int max = 48) => s.Length <= max ? s : s[..max] + "…";
}

/// <summary>Минимальный вычислитель calc(): + - * / и вложенные скобки, единицы отбрасываются.</summary>
public static class CssCalc
{
    public static bool TryEvaluate(string expression, out double result)
    {
        result = 0;
        var parser = new Parser(expression);
        try
        {
            result = parser.ParseExpression();
            parser.SkipSpace();
            if (!parser.Eof) throw new FormatException($"неожиданный символ «{parser.Current}»");
            return true;
        }
        catch (FormatException) { return false; }
        catch (DivideByZeroException) { return false; }
    }

    private sealed class Parser
    {
        private readonly string _s;
        private int _i;

        public Parser(string s) { _s = s ?? ""; }
        public bool Eof => _i >= _s.Length;
        public char Current => _s[_i];

        public void SkipSpace() { while (!Eof && char.IsWhiteSpace(Current)) _i++; }

        public double ParseExpression()
        {
            double value = ParseTerm();
            while (true)
            {
                SkipSpace();
                if (Eof) return value;
                char c = Current;
                if (c == '+') { _i++; value += ParseTerm(); }
                else if (c == '-') { _i++; value -= ParseTerm(); }
                else return value;
            }
        }

        private double ParseTerm()
        {
            double value = ParseFactor();
            while (true)
            {
                SkipSpace();
                if (Eof) return value;
                char c = Current;
                if (c == '*') { _i++; value *= ParseFactor(); }
                else if (c == '/')
                {
                    _i++;
                    double divisor = ParseFactor();
                    if (divisor == 0) throw new DivideByZeroException();
                    value /= divisor;
                }
                else return value;
            }
        }

        private double ParseFactor()
        {
            SkipSpace();
            if (Eof) throw new FormatException("неожиданный конец выражения");

            if (Current == '(')
            {
                _i++;
                double v = ParseExpression();
                SkipSpace();
                if (Eof || Current != ')') throw new FormatException("незакрытая скобка");
                _i++;
                return v;
            }

            if (Current == '-') { _i++; return -ParseFactor(); }
            if (Current == '+') { _i++; return ParseFactor(); }

            int start = _i;
            while (!Eof && (char.IsDigit(Current) || Current == '.')) _i++;
            // единицы измерения отбрасываем: 12px → 12, 50% → 50
            while (!Eof && (char.IsLetter(Current) || Current == '%')) _i++;

            string token = _s[start.._i];
            string number = new string(Array.FindAll(token.ToCharArray(), c => char.IsDigit(c) || c == '.' || c == '-'));
            if (!double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out double result))
                throw new FormatException($"не число: «{token}»");
            return result;
        }
    }
}
