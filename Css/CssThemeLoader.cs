using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace EndlessDesktop.Css;

/// <summary>Метаданные темы (@theme ... или theme.json рядом с .css).</summary>
public sealed class CssThemeMetadata
{
    public string Name { get; set; } = "";
    public string Author { get; set; } = "";
    public string Version { get; set; } = "";
    public string Description { get; set; } = "";
    /// Тема-родитель: её переменные загружаются первыми (аналог «extends» в препроцессорах).
    public string? Extends { get; set; }
    public bool Dark { get; set; } = true;

    public static CssThemeMetadata Parse(string? json, List<CssDiagnostic> diagnostics, CssPosition position)
    {
        var meta = new CssThemeMetadata();
        if (string.IsNullOrWhiteSpace(json)) return meta;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                diagnostics.Add(new CssDiagnostic(CssSeverity.Warning, position, "Метаданные темы должны быть JSON-объектом."));
                return meta;
            }

            meta.Name = ReadString(root, "name");
            meta.Author = ReadString(root, "author");
            meta.Version = ReadString(root, "version");
            meta.Description = ReadString(root, "description");
            meta.Extends = ReadString(root, "extends") is { Length: > 0 } e ? e : null;
            if (root.TryGetProperty("dark", out var dark) && dark.ValueKind is JsonValueKind.True or JsonValueKind.False)
                meta.Dark = dark.GetBoolean();
        }
        catch (JsonException ex)
        {
            diagnostics.Add(new CssDiagnostic(CssSeverity.Error, position, "Некорректный JSON метаданных темы: " + ex.Message));
        }
        return meta;
    }

    private static string ReadString(JsonElement root, string name)
        => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
}

/// <summary>Полностью загруженная тема: правила, переменные, метаданные, диагностика.</summary>
public sealed class CssCompiledTheme
{
    public CssCompiledTheme() { }

    /// Копия темы, но со своим контекстом @media.
    /// Переменные внутри @media применяются к словарю, поэтому плоские токены (Sx) получают
    /// правильные значения, а условные правила убираются — второй раз фильтровать их уже нельзя.
    public CssCompiledTheme WithMedia(CssMediaContext context)
    {
        if (ConditionalVariables.Count == 0) return this;

        var copy = new CssCompiledTheme { Source = Source, Loaded = Loaded };
        foreach (var (name, value) in EffectiveVariables(context)) copy.Variables[name] = value;
        foreach (var rule in Rules) if (rule.Media is null) copy.Rules.Add(rule);
        copy.Keyframes.AddRange(Keyframes);
        copy.Diagnostics.AddRange(Diagnostics);
        copy.Images.Clear();
        foreach (var (key, value) in Images) copy.Images[key] = value;
        copy.Metadata.Name = Metadata.Name; copy.Metadata.Author = Metadata.Author;
        copy.Metadata.Version = Metadata.Version; copy.Metadata.Description = Metadata.Description;
        copy.Metadata.Extends = Metadata.Extends; copy.Metadata.Dark = Metadata.Dark;
        return copy;
    }

    public List<CssRule> Rules { get; } = new();
    public Dictionary<string, string> Variables { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// Переменные из правил внутри @media: применяются только при подходящем контексте.
    public List<(CssMediaQuery Query, string Name, string Value)> ConditionalVariables { get; } = new();
    public List<CssKeyframes> Keyframes { get; } = new();
    public List<CssDiagnostic> Diagnostics { get; } = new();
    public CssThemeMetadata Metadata { get; } = new();
    /// Картинки из data:-URI, разобранные один раз (ограничение размера — CssThemeLoader.MaxDataUriBytes).
    public Dictionary<string, byte[]> Images { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string Source { get; set; } = "";
    public bool Loaded { get; set; }

    public bool HasErrors => Diagnostics.Any(d => d.Severity == CssSeverity.Error);

    /// Итоговые переменные для контекста @media: обычные значения, поверх — подходящие условные.
    /// Раньше переменные из @media складывались в общий словарь безусловно, и тема с
    /// `@media (prefers-color-scheme: light)` всегда становилась светлой.
    public Dictionary<string, string> EffectiveVariables(CssMediaContext context)
    {
        if (ConditionalVariables.Count == 0) return Variables;

        var result = new Dictionary<string, string>(Variables, StringComparer.OrdinalIgnoreCase);
        foreach (var (query, name, value) in ConditionalVariables)
            if (CssMediaEvaluator.Matches(query, context)) result[name] = value;
        return result;
    }

    /// Все имена переменных, включая условные (для линтера).
    public IEnumerable<string> AllVariableNames
        => Variables.Keys.Concat(ConditionalVariables.Select(v => v.Name)).Distinct(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Загрузка тем из папки профиля: базовая (встроенная) + пользовательские,
/// @import с защитой от циклов, extends, data:-URI, theme.json.
/// </summary>
public sealed class CssThemeLoader
{
    /// Предел размера одной data:-URI картинки (2 МиБ): защита от «темы» на гигабайт.
    public const int MaxDataUriBytes = 2 * 1024 * 1024;
    /// Максимальная глубина @import/extends.
    public const int MaxDepth = 8;

    public static string ThemesFolder => Path.Combine(AppPaths.Root, "themes");

    public CssCompiledTheme Load(string? name)
    {
        var theme = new CssCompiledTheme();
        if (string.IsNullOrWhiteSpace(name)) return theme;

        string path = Path.Combine(ThemesFolder, name + ".css");
        theme.Source = path;
        if (!File.Exists(path))
        {
            theme.Diagnostics.Add(new CssDiagnostic(CssSeverity.Error, new CssPosition(path, 1, 1),
                "Файл темы не найден."));
            return theme;
        }

        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.GetFullPath(path) };
        LoadFile(path, theme, visited, 0, null);
        theme.Loaded = !theme.HasErrors;
        return theme;
    }

    private void LoadFile(string path, CssCompiledTheme theme, HashSet<string> visited, int depth, CssPosition? importedFrom)
        => LoadFileCore(path, theme, visited, depth, importedFrom);

    /// Тестовая точка входа: загружает файл в готовый набор с уже открытым набором посещённых путей.
    public void LoadFileForTest(string path, CssCompiledTheme theme, HashSet<string> visited, int depth)
        => LoadFileCore(path, theme, visited, depth, null);

    private void LoadFileCore(string path, CssCompiledTheme theme, HashSet<string> visited, int depth, CssPosition? importedFrom)
    {
        if (depth > MaxDepth)
        {
            theme.Diagnostics.Add(new CssDiagnostic(CssSeverity.Error, importedFrom ?? new CssPosition(path, 1, 1),
                $"Слишком глубокая вложенность @import/extends (>{MaxDepth})."));
            return;
        }

        string text;
        try { text = File.ReadAllText(path); }
        catch (Exception ex)
        {
            theme.Diagnostics.Add(new CssDiagnostic(CssSeverity.Error, new CssPosition(path, 1, 1),
                "Не удалось прочитать файл темы: " + ex.Message));
            return;
        }

        LoadText(text, path, theme, visited, depth, importedFrom);
    }

    /// Загружает CSS-текст (используется и для файлов, и для SelfTest без записи на диск).
    public void LoadText(string text, string file, CssCompiledTheme theme, HashSet<string>? visited = null,
                         int depth = 0, CssPosition? importedFrom = null)
    {
        visited ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase) { NormalizePath(file) };

        var sheet = CssParser.Parse(text, file);
        theme.Diagnostics.AddRange(sheet.Diagnostics);
        theme.Keyframes.AddRange(sheet.Keyframes);

        // Метаданные: сначала @theme в самом файле, затем theme.json рядом (он приоритетнее).
        var meta = CssThemeMetadata.Parse(sheet.ThemeMetadata, theme.Diagnostics, new CssPosition(file, 1, 1));
        var sidecar = SidecarMetadata(file, theme.Diagnostics);
        if (sidecar != null) meta = sidecar;
        if (depth == 0)
        {
            CopyMetadata(meta, theme.Metadata);
        }

        // extends: грузим родителя ПЕРВЫМ, чтобы его переменные были значениями по умолчанию.
        if (!string.IsNullOrWhiteSpace(meta.Extends))
        {
            string parentName = meta.Extends!.Trim();
            string parentPath = Path.Combine(Path.GetDirectoryName(file) ?? ThemesFolder, parentName);
            if (!parentPath.EndsWith(".css", StringComparison.OrdinalIgnoreCase)) parentPath += ".css";
            string normalized = NormalizePath(parentPath);
            if (visited.Add(normalized)) LoadFile(parentPath, theme, visited, depth + 1, importedFrom);
            else theme.Diagnostics.Add(new CssDiagnostic(CssSeverity.Error, new CssPosition(file, 1, 1),
                $"Циклический extends «{parentName}»."));
        }

        // @import: тоже раньше собственных правил (как в CSS).
        foreach (var import in sheet.Imports)
        {
            string resolved = ResolveImport(import.Target, file, theme.Diagnostics, import.Position);
            if (resolved.Length == 0) continue;
            string normalized = NormalizePath(resolved);
            if (!visited.Add(normalized))
            {
                theme.Diagnostics.Add(new CssDiagnostic(CssSeverity.Warning, import.Position,
                    $"Циклический @import «{import.Target}» — пропущен."));
                continue;
            }
            LoadFile(resolved, theme, visited, depth + 1, import.Position);
        }

        foreach (var rule in sheet.Rules) theme.Rules.Add(rule);

        // Переменные: собираем в порядке появления; поздние объявления выигрывают.
        // Значения внутри @media не применяются безусловно — они уходят в ConditionalVariables
        // и участвуют только при подходящем контексте (CssCompiledTheme.EffectiveVariables).
        foreach (var rule in sheet.Rules)
            foreach (var decl in rule.Declarations)
            {
                if (!decl.Property.StartsWith("--", StringComparison.Ordinal)) continue;
                string name = decl.Property[2..];
                if (rule.Media is { } query) theme.ConditionalVariables.Add((query, name, decl.Value));
                else theme.Variables[name] = decl.Value;
            }

        CollectImages(text, theme);
    }

    private static void CopyMetadata(CssThemeMetadata from, CssThemeMetadata to)
    {
        to.Name = from.Name; to.Author = from.Author; to.Version = from.Version;
        to.Description = from.Description; to.Extends = from.Extends; to.Dark = from.Dark;
    }

    private static CssThemeMetadata? SidecarMetadata(string cssFile, List<CssDiagnostic> diagnostics)
    {
        try
        {
            string dir = Path.GetDirectoryName(cssFile) ?? "";
            string json = Path.Combine(dir, "theme.json");
            if (!File.Exists(json)) return null;
            return CssThemeMetadata.Parse(File.ReadAllText(json), diagnostics, new CssPosition(json, 1, 1));
        }
        catch (Exception ex)
        {
            diagnostics.Add(new CssDiagnostic(CssSeverity.Warning, new CssPosition(cssFile, 1, 1),
                "theme.json не прочитан: " + ex.Message));
            return null;
        }
    }

    private static string ResolveImport(string target, string currentFile, List<CssDiagnostic> diagnostics, CssPosition position)
    {
        if (target.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            diagnostics.Add(new CssDiagnostic(CssSeverity.Error, position,
                "@import с data:-URI не поддерживается (импортируйте файл)."));
            return "";
        }
        if (target.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || target.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            diagnostics.Add(new CssDiagnostic(CssSeverity.Error, position,
                "@import по сети запрещён: тема должна быть локальной."));
            return "";
        }

        string dir = Path.GetDirectoryName(currentFile) ?? ThemesFolder;
        string path = Path.IsPathRooted(target) ? target : Path.Combine(dir, target);
        if (!path.EndsWith(".css", StringComparison.OrdinalIgnoreCase)) path += ".css";

        if (!File.Exists(path))
        {
            diagnostics.Add(new CssDiagnostic(CssSeverity.Error, position, $"@import: файл «{target}» не найден."));
            return "";
        }
        return path;
    }

    /// Разбирает data:-URI картинок из текста темы (фоны, иконки) с ограничением размера.
    private static void CollectImages(string text, CssCompiledTheme theme)
    {
        foreach (Match m in Regex.Matches(text, @"url\(\s*['""]?(?<uri>data:[^)'""\s]+)['""]?\s*\)", RegexOptions.IgnoreCase))
        {
            string uri = m.Groups["uri"].Value;
            if (theme.Images.ContainsKey(uri)) continue;

            int comma = uri.IndexOf(',');
            if (comma < 0) continue;
            string header = uri[..comma];
            string payload = WebUtility.UrlDecode(uri[(comma + 1)..]);

            byte[] bytes;
            try
            {
                bytes = header.Contains("base64", StringComparison.OrdinalIgnoreCase)
                    ? Convert.FromBase64String(payload)
                    : Encoding.UTF8.GetBytes(payload);
            }
            catch (FormatException)
            {
                theme.Diagnostics.Add(new CssDiagnostic(CssSeverity.Warning, new CssPosition(theme.Source, 1, 1),
                    "data:-URI содержит некорректный base64 — картинка пропущена."));
                continue;
            }

            if (bytes.Length > MaxDataUriBytes)
            {
                theme.Diagnostics.Add(new CssDiagnostic(CssSeverity.Warning, new CssPosition(theme.Source, 1, 1),
                    $"data:-URI больше {MaxDataUriBytes / (1024 * 1024)} МиБ — пропущен."));
                continue;
            }
            theme.Images[uri] = bytes;
        }
    }

    private static string NormalizePath(string path)
    {
        try { return Path.GetFullPath(path); } catch { return path; }
    }

    /// Все доступные темы: имя файла без расширения.
    public static List<string> Available()
    {
        var list = new List<string>();
        try
        {
            if (!Directory.Exists(ThemesFolder)) return list;
            list.AddRange(Directory.GetFiles(ThemesFolder, "*.css")
                .Select(Path.GetFileNameWithoutExtension)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)!);
        }
        catch (Exception ex) { Logger.Error("CssThemeLoader.Available", ex); }
        return list;
    }
}
