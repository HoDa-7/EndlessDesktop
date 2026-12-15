using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace EndlessDesktop;

/// Темы сообщества: обычный CSS-файл с переменными. Менять код не нужно —
/// пользователь кладёт .css в %AppData%\EndlessDesktop\themes и выбирает его в Настройках.
///
/// Поддерживается подмножество CSS, достаточное для оформления:
///   :root { --accent: #60cdff; --bg: rgba(20, 20, 25, 0.92); --radius: 12px; }
///   .window-plate { background: var(--bg); color: #fff; }
/// Комментарии /* ... */ и // ... допустимы. Неизвестные свойства игнорируются.
public static class CssTheme
{
    /// Итоговые значения, которые читает интерфейс.
    public sealed class Values
    {
        public Color Bg = Color.FromArgb(24, 24, 28);
        public Color Sidebar = Color.FromArgb(18, 18, 22);
        public Color Card = Color.FromArgb(33, 33, 39);
        public Color Input = Color.FromArgb(44, 44, 51);
        public Color Border = Color.FromArgb(58, 58, 66);
        public Color Text = Color.FromArgb(238, 238, 243);
        public Color TextMuted = Color.FromArgb(152, 152, 162);
        public Color Accent = Color.FromArgb(96, 205, 255);
        public Color Danger = Color.FromArgb(200, 62, 62);
        public Color Hover = Color.FromArgb(44, 44, 51);
        public Color Selected = Color.FromArgb(48, 54, 64);

        public int Radius = 7;
        public int PlateRadius = 12;
        public int Spacing = 16;
        public float TitleFont = 10f;
        public int PlateHeight = 32;
        public int WindowBorder = 1;
        public float ShadowStrength = 1f;
        public int Opacity = 255;

        public bool Loaded;
        public string Source = "";
    }

    public static Values Current { get; private set; } = new();

    public static string ThemesFolder => Path.Combine(AppPaths.Root, "themes");

    // ── разбор CSS ──────────────────────────────────────────────

    /// Переменные вида --name: value; (из любого блока, приоритет — у последнего объявления).
    private static Dictionary<string, string> ParseVariables(string css)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(Strip(css), @"--([a-zA-Z0-9\-]+)\s*:\s*([^;{}]+)\s*;"))
            map[m.Groups[1].Value.Trim()] = m.Groups[2].Value.Trim();
        return map;
    }

    /// Правила «селектор { свойство: значение; }» — используются как второй (более приоритетный) слой.
    private static Dictionary<string, Dictionary<string, string>> ParseRules(string css)
    {
        var rules = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (Match block in Regex.Matches(Strip(css), @"([^{}]+)\{([^{}]*)\}"))
        {
            string selector = block.Groups[1].Value.Trim();
            if (selector.StartsWith('@') || selector.Length == 0) continue;

            var props = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match prop in Regex.Matches(block.Groups[2].Value, @"([-a-zA-Z0-9]+)\s*:\s*([^;]+)\s*;"))
                props[prop.Groups[1].Value.Trim()] = prop.Groups[2].Value.Trim();

            foreach (var name in selector.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                rules[name] = props;
        }
        return rules;
    }

    /// Ищет цвет: сперва в правилах (cards/plate/root), затем в переменных.
    private static void ApplyColor(Dictionary<string, string> vars, Dictionary<string, Dictionary<string, string>> rules,
                                   string key, Action<Color> set)
    {
        foreach (var sel in new[] { ".window-plate", ".dialog", ":root", "*" })
        {
            if (!rules.TryGetValue(sel, out var props)) continue;
            if (!props.TryGetValue(key, out var raw)) continue;
            if (TryColor(vars, raw, out var c)) { set(c); return; }
        }
        if (vars.TryGetValue(key, out var value) && TryColor(vars, value, out var color)) set(color);
    }

    private static float Number(Dictionary<string, string> vars, Dictionary<string, Dictionary<string, string>> rules,
                                string key, float fallback)
    {
        foreach (var sel in new[] { ".window-plate", ".dialog", ":root", "*" })
        {
            if (!rules.TryGetValue(sel, out var props) || !props.TryGetValue(key, out var raw)) continue;
            if (TryNumber(vars, raw, out float n)) return n;
        }
        if (vars.TryGetValue(key, out var value) && TryNumber(vars, value, out float v)) return v;
        return fallback;
    }

    private static bool TryNumber(Dictionary<string, string> vars, string raw, out float value)
    {
        value = 0;
        raw = Resolve(vars, raw).Trim();
        var m = Regex.Match(raw, @"-?\d+(\.\d+)?");
        return m.Success && float.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    private static bool TryColor(Dictionary<string, string> vars, string raw, out Color color)
    {
        color = Color.Empty;
        raw = Resolve(vars, raw).Trim();
        if (raw.Length == 0) return false;

        // var(--x)
        if (raw.StartsWith("var(", StringComparison.OrdinalIgnoreCase)) return false;

        // #rgb / #rrggbb / #aarrggbb
        if (raw.StartsWith('#'))
        {
            string hex = raw[1..];
            try
            {
                if (hex.Length == 3)
                    color = Color.FromArgb(255,
                        Convert.ToInt32(new string(hex[0], 2), 16),
                        Convert.ToInt32(new string(hex[1], 2), 16),
                        Convert.ToInt32(new string(hex[2], 2), 16));
                else if (hex.Length == 6)
                    color = Color.FromArgb(255,
                        Convert.ToInt32(hex[..2], 16), Convert.ToInt32(hex.Substring(2, 2), 16), Convert.ToInt32(hex.Substring(4, 2), 16));
                else if (hex.Length == 8)
                    color = Color.FromArgb(
                        Convert.ToInt32(hex[..2], 16), Convert.ToInt32(hex.Substring(2, 2), 16),
                        Convert.ToInt32(hex.Substring(4, 2), 16), Convert.ToInt32(hex.Substring(6, 2), 16));
                else return false;
                return true;
            }
            catch { return false; }
        }

        // rgb(r g b) / rgb(r, g, b) / rgba(r, g, b, a)
        var fn = Regex.Match(raw, @"^rgba?\s*\(([^)]+)\)$", RegexOptions.IgnoreCase);
        if (fn.Success)
        {
            var parts = fn.Groups[1].Value.Split(new[] { ',', ' ', '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3) return false;
            int R = ToByte(parts[0]), G = ToByte(parts[1]), B = ToByte(parts[2]);
            int A = parts.Length >= 4 ? (int)Math.Clamp(MathF.Round(ToFloat(parts[3]) * 255f), 0f, 255f) : 255;
            color = Color.FromArgb(A, R, G, B);
            return true;
        }

        // Именованные цвета System.Drawing (White, Black, Red…) — удобно для быстрых правок.
        try
        {
            var known = Color.FromName(raw);
            if (known.IsKnownColor || known.A > 0) { color = known; return true; }
        }
        catch { }
        return false;

        static int ToByte(string s)
        {
            s = s.Trim();
            float v = s.EndsWith('%') ? ToFloat(s.TrimEnd('%')) * 2.55f : ToFloat(s);
            return (int)Math.Clamp(MathF.Round(v), 0f, 255f);
        }
        static float ToFloat(string s)
            => float.TryParse(s.Trim().TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0f;
    }

    /// var(--name, fallback) → значение переменной.
    private static string Resolve(Dictionary<string, string> vars, string raw)
    {
        var m = Regex.Match(raw, @"^var\(\s*--([a-zA-Z0-9\-]+)\s*(?:,\s*([^)]*))?\)$", RegexOptions.IgnoreCase);
        if (!m.Success) return raw;
        if (vars.TryGetValue(m.Groups[1].Value, out var v)) return v;
        return m.Groups[2].Success ? m.Groups[2].Value : raw;
    }

    /// Убирает комментарии и лишние пробелы.
    private static string Strip(string css)
    {
        css = Regex.Replace(css, @"/\*.*?\*/", "", RegexOptions.Singleline);
        css = Regex.Replace(css, @"(^|\s)//[^\n]*", "$1", RegexOptions.Multiline);
        return css;
    }

    /// Все .css-файлы, доступные пользователю (имя файла без расширения — то, что видно в списке).
    public static List<string> Available()
    {
        var list = new List<string>();
        try
        {
            if (!Directory.Exists(ThemesFolder)) return list;

            // Встроенная тема — это settings.json; файлы .css дополняют или заменяют её.
            list.AddRange(Directory.GetFiles(ThemesFolder, "*.css")
                                   .Select(Path.GetFileNameWithoutExtension)
                                   .Where(n => !string.IsNullOrWhiteSpace(n))
                                   .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)!);
        }
        catch (Exception ex) { Logger.Error("CssTheme.Available", ex); }
        return list;
    }

    /// Загружает тему по имени файла (без .css). Пустая строка или отсутствие файла — значения по умолчанию.
    public static Values Load(string? name)
    {
        var v = new Values();
        if (string.IsNullOrWhiteSpace(name)) { Current = v; return v; }

        try
        {
            string path = Path.Combine(ThemesFolder, name + ".css");
            if (!File.Exists(path)) { Logger.Log("CSS-тема не найдена: " + path); Current = v; return v; }
            v = Parse(File.ReadAllText(path));
            v.Source = path;
        }
        catch (Exception ex)
        {
            Logger.Error("CssTheme.Load " + name, ex);
        }

        Current = v;
        return v;
    }

    /// Разбор CSS из строки. Используется и загрузкой файла, и самотестом (без записи на диск).
    public static Values Parse(string css)
    {
        var v = new Values();
        var vars = ParseVariables(css);
        var rules = ParseRules(css);

        ApplyColor(vars, rules, "bg", c => v.Bg = c);
            ApplyColor(vars, rules, "sidebar", c => v.Sidebar = c);
            ApplyColor(vars, rules, "card", c => v.Card = c);
            ApplyColor(vars, rules, "input", c => v.Input = c);
            ApplyColor(vars, rules, "border", c => v.Border = c);
            ApplyColor(vars, rules, "text", c => v.Text = c);
            ApplyColor(vars, rules, "text-muted", c => v.TextMuted = c);
            ApplyColor(vars, rules, "accent", c => v.Accent = c);
            ApplyColor(vars, rules, "danger", c => v.Danger = c);
            ApplyColor(vars, rules, "hover", c => v.Hover = c);
            ApplyColor(vars, rules, "selected", c => v.Selected = c);

        v.Radius = (int)Number(vars, rules, "radius", v.Radius);
        v.PlateRadius = (int)Number(vars, rules, "plate-radius", v.PlateRadius);
        v.Spacing = (int)Number(vars, rules, "spacing", v.Spacing);
        v.TitleFont = Number(vars, rules, "title-font", v.TitleFont);
        v.PlateHeight = (int)Number(vars, rules, "plate-height", v.PlateHeight);
        v.WindowBorder = Math.Max(0, (int)Number(vars, rules, "window-border", v.WindowBorder));
        v.ShadowStrength = Number(vars, rules, "shadow", v.ShadowStrength);
        v.Opacity = Math.Clamp((int)Number(vars, rules, "opacity", v.Opacity), 40, 255);
        v.Loaded = vars.Count > 0 || rules.Count > 0;
        return v;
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
/* EndlessDesktop — тема сообщества.
   Скопируйте файл, переименуйте и выберите тему в Настройках → Оформление.
   Переменные можно задавать в :root, а конкретные элементы переопределять правилами. */

:root {
  --bg: #141419;              /* фон холста за обоями */
  --sidebar: #121216;         /* панель навигации в диалогах */
  --card: #212127;            /* карточки */
  --input: #2c2c33;           /* поля ввода */
  --border: #3a3a42;
  --text: #eeeeef;
  --text-muted: #9898a2;
  --accent: #60cdff;          /* акцент: выделение, кнопки, кольца */
  --danger: #c83e3e;
  --hover: #2c2c33;
  --selected: #303640;

  --radius: 7px;              /* скругление кнопок и полей */
  --plate-radius: 12px;       /* скругление плашек и меню */
  --spacing: 16px;
  --title-font: 10px;
  --plate-height: 32px;
  --window-border: 1;
  --shadow: 1;                /* сила теней, 0 — без теней */
  --opacity: 255;             /* прозрачность интерфейса 40..255 */
}

/* Кнопка «Открыть» на плашке окна. */
.window-plate .open { background: var(--accent); color: #0e1218; }

/* Кнопка закрытия. */
.window-plate .close { background: var(--danger); color: #ffffff; }
""";
}
