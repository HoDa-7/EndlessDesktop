using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace EndlessDesktop.Css;

/// <summary>Уровень диагностики CSS.</summary>
public enum CssSeverity { Error, Warning, Info }

/// <summary>Позиция в исходнике: файл, строка (с 1), колонка (с 1).</summary>
public readonly struct CssPosition
{
    public CssPosition(string file, int line, int column) { File = file; Line = line; Column = column; }
    public string File { get; }
    public int Line { get; }
    public int Column { get; }
    public override string ToString() => $"{File}:{Line}:{Column}";
}

/// <summary>Одна запись диагностики (ошибка, предупреждение или подсказка).</summary>
public sealed class CssDiagnostic
{
    public CssDiagnostic(CssSeverity severity, CssPosition position, string message)
    { Severity = severity; Position = position; Message = message; }

    public CssSeverity Severity { get; }
    public CssPosition Position { get; }
    public string Message { get; }

    public override string ToString()
        => $"{Position}: {(Severity == CssSeverity.Error ? "error" : Severity == CssSeverity.Warning ? "warning" : "info")}: {Message}";
}

/// <summary>Исходник CSS с быстрым переводом смещения в строку/колонку.</summary>
public sealed class CssSource
{
    private readonly int[] _lineStarts;

    public CssSource(string text, string file)
    {
        Text = text ?? "";
        File = string.IsNullOrEmpty(file) ? "<css>" : file;

        var starts = new List<int> { 0 };
        for (int i = 0; i < Text.Length; i++)
            if (Text[i] == '\n') starts.Add(i + 1);
        _lineStarts = starts.ToArray();
    }

    public string Text { get; }
    public string File { get; }

    public CssPosition Position(int offset)
    {
        if (offset < 0) offset = 0;
        if (offset > Text.Length) offset = Text.Length;
        int lo = 0, hi = _lineStarts.Length - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (_lineStarts[mid] <= offset) lo = mid; else hi = mid - 1;
        }
        return new CssPosition(File, lo + 1, offset - _lineStarts[lo] + 1);
    }
}

/// <summary>Разобранное объявление: свойство, сырое значение и позиция.</summary>
public sealed class CssDeclaration
{
    public CssDeclaration(string property, string value, bool important, CssPosition position)
    {
        Property = property; Value = value; Important = important; Position = position;
    }

    public string Property { get; }
    public string Value { get; }
    public bool Important { get; }
    public CssPosition Position { get; }
}

/// <summary>Простой селектор: тип, id, класс, атрибуты, псевдокласс, псевдоэлемент.</summary>
public sealed class CssCompoundSelector
{
    public List<string> Tags { get; } = new();
    public List<string> Ids { get; } = new();
    public List<string> Classes { get; } = new();
    public List<(string Name, string? Value, string? Op)> Attributes { get; } = new();
    public List<(string Name, string? Arg)> PseudoClasses { get; } = new();
    public List<string> PseudoElements { get; } = new();
    public string Text { get; set; } = "";

    public bool IsEmpty => Tags.Count == 0 && Ids.Count == 0 && Classes.Count == 0
                           && Attributes.Count == 0 && PseudoClasses.Count == 0 && PseudoElements.Count == 0;
}

/// <summary>Группа селекторов через запятую. Пустой список — правило для :root (наследуется всеми).</summary>
public sealed class CssSelectorList
{
    public List<CssCompoundSelector> Selectors { get; } = new();
    public string Text { get; set; } = "";
}

/// <summary>Обычное правило: селекторы + объявления.</summary>
public sealed class CssRule
{
    public CssSelectorList Selectors { get; } = new();
    public List<CssDeclaration> Declarations { get; } = new();
    public CssPosition Position { get; set; }
    /// Условие @media, внутри которого находится правило (null — без условия).
    public CssMediaQuery? Media { get; set; }
}

/// <summary>Специфичность (a,b,c) — как в CSS, для каскада.</summary>
public readonly struct CssSpecificity : IComparable<CssSpecificity>
{
    public CssSpecificity(int ids, int classes, int types) { Ids = ids; Classes = classes; Types = types; }
    public int Ids { get; }
    public int Classes { get; }
    public int Types { get; }

    public int CompareTo(CssSpecificity other)
    {
        int c = Ids.CompareTo(other.Ids);
        if (c != 0) return c;
        c = Classes.CompareTo(other.Classes);
        return c != 0 ? c : Types.CompareTo(other.Types);
    }

    public override string ToString() => $"({Ids},{Classes},{Types})";
}

/// <summary>Условие @media. Поддерживаются prefers-color-scheme, prefers-reduced-motion, forced-colors, min-width.</summary>
public sealed class CssMediaQuery
{
    public List<CssMediaFeature> Features { get; } = new();
    /// true — перечисление через запятую (любое из условий), false — через and (все условия).
    public bool AnyOf { get; set; }
    public string Text { get; set; } = "";
}

public sealed class CssMediaFeature
{
    public CssMediaFeature(string name, string? value) { Name = name; Value = value; }
    public string Name { get; }
    public string? Value { get; }
}

/// <summary>@import: путь и необязательное условие media.</summary>
public sealed class CssImportRule
{
    public CssImportRule(string target, string? media, CssPosition position)
    { Target = target; Media = media; Position = position; }
    public string Target { get; }
    public string? Media { get; }
    public CssPosition Position { get; }
}

/// <summary>@keyframes: имя и кадры.</summary>
public sealed class CssKeyframes
{
    public string Name { get; set; } = "";
    public List<(string Offset, List<CssDeclaration> Declarations)> Frames { get; } = new();
    public CssPosition Position { get; set; }
}

/// <summary>Итоговый разбор одного файла (после @import — со вложенными стилями).</summary>
public sealed class CssStylesheet
{
    public List<CssRule> Rules { get; } = new();
    public List<CssImportRule> Imports { get; } = new();
    public List<CssKeyframes> Keyframes { get; } = new();
    public List<CssDiagnostic> Diagnostics { get; } = new();
    /// Метаданные @theme (JSON в комментарии или отдельным правилом).
    public string? ThemeMetadata { get; set; }
    public string File { get; set; } = "";
}

/// <summary>
/// Разбор CSS: комментарии, правила, селекторы, объявления, at-rules, custom properties.
/// Ошибки не бросаются — собираются в Diagnostics с позицией файл:строка:колонка.
/// </summary>
public sealed class CssParser
{
    private readonly CssSource _src;
    private readonly string _text;
    private readonly CssStylesheet _sheet = new();
    private int _pos;

    private CssParser(string text, string file)
    {
        _src = new CssSource(text, file);
        _text = _src.Text;
        _sheet.File = _src.File;
    }

    public static CssStylesheet Parse(string text, string file = "<css>") => new CssParser(text, file).ParseSheet();

    private CssPosition Pos(int offset) => _src.Position(offset);
    private CssPosition Current => Pos(_pos);
    private bool Eof => _pos >= _text.Length;

    private CssStylesheet ParseSheet()
    {
        while (!Eof)
        {
            SkipTrivia();
            if (Eof) break;

            int start = _pos;
            if (_text[_pos] == '@')
            {
                ParseAtRule();
                continue;
            }
            if (_text[_pos] == '}')
            {
                _sheet.Diagnostics.Add(new CssDiagnostic(CssSeverity.Error, Current, "Лишняя закрывающая скобка '}'."));
                _pos++;
                continue;
            }
            ParseRule(null);
            if (_pos == start) { _pos++; }   // защита от зацикливания на неожиданном символе
        }
        return _sheet;
    }

    /// <summary>Пропускает пробелы и комментарии; комментарий с @theme сохраняет как метаданные.</summary>
    private void SkipTrivia()
    {
        while (!Eof)
        {
            char c = _text[_pos];
            if (char.IsWhiteSpace(c)) { _pos++; continue; }
            if (c == '/' && _pos + 1 < _text.Length && _text[_pos + 1] == '*')
            {
                int start = _pos;
                int end = _text.IndexOf("*/", _pos + 2, StringComparison.Ordinal);
                if (end < 0)
                {
                    _sheet.Diagnostics.Add(new CssDiagnostic(CssSeverity.Error, Pos(start), "Незакрытый комментарий /* ... */."));
                    _pos = _text.Length;
                    return;
                }
                string body = _text.Substring(start + 2, end - start - 2);
                CaptureThemeComment(body);
                _pos = end + 2;
                continue;
            }
            break;
        }
    }

    private void CaptureThemeComment(string body)
    {
        string trimmed = body.Trim();
        if (!trimmed.StartsWith("@theme", StringComparison.OrdinalIgnoreCase)) return;
        int brace = trimmed.IndexOf('{');
        if (brace < 0) return;
        string json = trimmed.Substring(brace).Trim();
        if (json.EndsWith("*/", StringComparison.Ordinal)) json = json[..^2];
        _sheet.ThemeMetadata = json;
    }

    private void ParseAtRule()
    {
        int start = _pos;
        _pos++; // '@'
        string name = ReadIdent();
        string prelude = ReadUntilBlockOrSemicolon(out bool hasBlock);

        switch (name.ToLowerInvariant())
        {
            case "import":
            {
                string target = Unquote(prelude.Trim());
                if (target.Length == 0)
                    _sheet.Diagnostics.Add(new CssDiagnostic(CssSeverity.Error, Pos(start), "@import без пути."));
                else
                    _sheet.Imports.Add(new CssImportRule(target, null, Pos(start)));
                break;
            }

            case "media":
            {
                if (!hasBlock)
                {
                    _sheet.Diagnostics.Add(new CssDiagnostic(CssSeverity.Error, Pos(start), "@media без блока { ... }."));
                    break;
                }
                var query = CssMediaQueryParser.Parse(prelude);
                int open = _pos;
                _pos++; // '{'
                ParseMediaBody(query, start);
                if (_pos <= open) _pos = open + 1;
                return;
            }

            case "theme":
            {
                string meta = prelude.Trim();
                if (hasBlock)
                {
                    int save = _pos;
                    _pos++; // '{'
                    int close = _text.IndexOf('}', _pos);
                    if (close < 0) { _pos = _text.Length; }
                    else { meta = _text.Substring(_pos, close - _pos).Trim(); _pos = close + 1; }
                    if (meta.Length == 0) _pos = save;
                }
                if (meta.Length > 0) _sheet.ThemeMetadata = meta;
                break;
            }

            case "keyframes":
            case "-webkit-keyframes":
            {
                if (!hasBlock)
                {
                    _sheet.Diagnostics.Add(new CssDiagnostic(CssSeverity.Error, Pos(start), "@keyframes без блока."));
                    break;
                }
                _pos++; // '{'
                ParseKeyframes(prelude.Trim(), start);
                return;
            }

            default:
                _sheet.Diagnostics.Add(new CssDiagnostic(CssSeverity.Warning, Pos(start),
                    $"Неизвестное at-правило @{name} — пропущено."));
                if (hasBlock) SkipBlock();
                break;
        }
    }

    private void ParseMediaBody(CssMediaQuery query, int atStart)
    {
        while (!Eof)
        {
            SkipTrivia();
            if (Eof) break;
            if (_text[_pos] == '}')
            {
                _pos++;
                return;
            }
            int before = _pos;
            if (_text[_pos] == '@')
            {
                ParseAtRule();
            }
            else
            {
                ParseRule(query);
            }
            if (_pos == before) _pos++;
        }
        _sheet.Diagnostics.Add(new CssDiagnostic(CssSeverity.Error, Pos(atStart), "Незакрытый блок @media."));
    }

    private void ParseKeyframes(string name, int start)
    {
        var kf = new CssKeyframes { Name = name, Position = Pos(start) };
        while (!Eof)
        {
            SkipTrivia();
            if (Eof) break;
            if (_text[_pos] == '}') { _pos++; _sheet.Keyframes.Add(kf); return; }

            int offsetStart = _pos;
            int brace = _text.IndexOf('{', _pos);
            if (brace < 0) break;
            string offsets = _text.Substring(offsetStart, brace - offsetStart).Trim();
            _pos = brace + 1;
            var decls = ParseDeclarations();
            kf.Frames.Add((offsets, decls));
        }
        _sheet.Diagnostics.Add(new CssDiagnostic(CssSeverity.Error, Pos(start), $"Незакрытый @keyframes {name}."));
        _sheet.Keyframes.Add(kf);
    }

    private void SkipBlock()
    {
        if (Eof) return;
        _pos++; // '{'
        int depth = 1;
        while (!Eof && depth > 0)
        {
            char c = _text[_pos];
            if (c == '{') depth++;
            else if (c == '}') depth--;
            _pos++;
        }
    }

    private void ParseRule(CssMediaQuery? media)
    {
        int start = _pos;
        int brace = FindTopLevel(_pos, '{');
        if (brace < 0)
        {
            string rest = _text.Substring(_pos).Trim();
            if (rest.Length > 0)
                _sheet.Diagnostics.Add(new CssDiagnostic(CssSeverity.Error, Pos(start),
                    $"Правило без блока {{ }}: «{Short(rest)}»."));
            _pos = _text.Length;
            return;
        }

        string selectorText = _text.Substring(start, brace - start).Trim();
        _pos = brace + 1;

        var rule = new CssRule { Position = Pos(start), Media = media };
        rule.Selectors.Text = selectorText;
        foreach (var sel in CssSelectorParser.ParseList(selectorText, Pos(start), _sheet.Diagnostics))
            rule.Selectors.Selectors.Add(sel);

        rule.Declarations.AddRange(ParseDeclarations());
        if (rule.Selectors.Selectors.Count == 0 && selectorText.Length > 0) return;
        _sheet.Rules.Add(rule);
    }

    private List<CssDeclaration> ParseDeclarations()
    {
        var list = new List<CssDeclaration>();
        while (!Eof)
        {
            SkipTrivia();
            if (Eof) break;
            if (_text[_pos] == '}') { _pos++; return list; }

            int start = _pos;
            int colon = FindTopLevel(_pos, ':');
            if (colon < 0)
            {
                int stop = _text.IndexOf('}', _pos);
                if (stop < 0) stop = _text.Length;
                string junk = _text.Substring(_pos, stop - _pos).Trim().TrimEnd(';').Trim();
                if (junk.Length > 0 && junk != "}")
                    _sheet.Diagnostics.Add(new CssDiagnostic(CssSeverity.Error, Pos(start),
                        $"Объявление без ':' — «{Short(junk)}»."));
                _pos = stop;
                continue;
            }

            string property = _text.Substring(start, colon - start).Trim();
            int valueStart = colon + 1;
            int semicolon = FindTopLevel(valueStart, ';');
            int close = _text.IndexOf('}', valueStart);
            if (close < 0) close = _text.Length;

            int valueEnd = semicolon >= 0 && semicolon < close ? semicolon : close;
            string value = _text.Substring(valueStart, valueEnd - valueStart).Trim();
            _pos = semicolon >= 0 && semicolon < close ? semicolon + 1 : valueEnd;

            if (property.Length == 0)
            {
                if (value.Length > 0)
                    _sheet.Diagnostics.Add(new CssDiagnostic(CssSeverity.Error, Pos(start), "Пустое имя свойства."));
                continue;
            }

            if (!IsValidPropertyName(property))
            {
                _sheet.Diagnostics.Add(new CssDiagnostic(CssSeverity.Error, Pos(start),
                    $"Недопустимое имя свойства «{Short(property)}»."));
                continue;
            }

            bool important = false;
            const string importantSuffix = "!important";
            if (value.EndsWith(importantSuffix, StringComparison.OrdinalIgnoreCase))
            {
                important = true;
                value = value[..^importantSuffix.Length].TrimEnd();
            }

            if (value.Length == 0 && !property.StartsWith("--", StringComparison.Ordinal))
                _sheet.Diagnostics.Add(new CssDiagnostic(CssSeverity.Warning, Pos(start),
                    $"Свойство «{property}» без значения — пропущено."));
            else
                list.Add(new CssDeclaration(property, value, important, Pos(start)));
        }
        return list;
    }

    private static bool IsValidPropertyName(string name)
    {
        if (name.StartsWith("--", StringComparison.Ordinal)) return name.Length > 2;
        foreach (char c in name)
            if (!char.IsLetterOrDigit(c) && c != '-' && c != '_') return false;
        return name.Length > 0 && (char.IsLetter(name[0]) || name[0] == '-');
    }

    /// Ищет символ на верхнем уровне (вне строк и скобок).
    private int FindTopLevel(int from, char target)
    {
        int depth = 0;
        char quote = '\0';
        for (int i = from; i < _text.Length; i++)
        {
            char c = _text[i];
            if (quote != '\0')
            {
                if (c == '\\') { i++; continue; }
                if (c == quote) quote = '\0';
                continue;
            }
            if (c is '"' or '\'') { quote = c; continue; }
            if (c == '(') { depth++; continue; }
            if (c == ')') { if (depth > 0) depth--; continue; }
            if (depth != 0) continue;
            if (c == target) return i;
            if (c == '}' && target != '}') return -1;
        }
        return -1;
    }

    private string ReadUntilBlockOrSemicolon(out bool hasBlock)
    {
        int start = _pos;
        int depth = 0;
        char quote = '\0';
        while (!Eof)
        {
            char c = _text[_pos];
            if (quote != '\0')
            {
                if (c == '\\') { _pos++; if (!Eof) _pos++; continue; }
                if (c == quote) quote = '\0';
                _pos++;
                continue;
            }
            if (c is '"' or '\'') { quote = c; _pos++; continue; }
            if (c == '(') { depth++; _pos++; continue; }
            if (c == ')') { if (depth > 0) depth--; _pos++; continue; }
            if (depth == 0 && c == '{') { hasBlock = true; return _text.Substring(start, _pos - start).Trim(); }
            if (depth == 0 && c == ';') { hasBlock = false; _pos++; return _text.Substring(start, _pos - start - 1).Trim(); }
            _pos++;
        }
        hasBlock = false;
        return _text.Substring(start).Trim();
    }

    private string ReadIdent()
    {
        int start = _pos;
        while (!Eof && (char.IsLetterOrDigit(_text[_pos]) || _text[_pos] is '-' or '_')) _pos++;
        return _text.Substring(start, _pos - start);
    }

    private static string Unquote(string s)
    {
        s = s.Trim();
        if (s.Length == 0) return s;
        // url("...") / url(...)
        if (s.StartsWith("url(", StringComparison.OrdinalIgnoreCase) && s.EndsWith(')'))
            s = s[4..^1].Trim();
        if (s.Length >= 2 && (s[0] == '"' || s[0] == '\'') && s[^1] == s[0]) s = s[1..^1];
        return s;
    }

    private static string Short(string s, int max = 40)
        => s.Length <= max ? s : s[..max] + "…";
}

/// <summary>Разбор условий @media в структуру.</summary>
public static class CssMediaQueryParser
{
    public static CssMediaQuery Parse(string text)
    {
        var q = new CssMediaQuery { Text = text.Trim() };
        var parts = SplitTop(text, ',');
        q.AnyOf = parts.Count > 1;
        foreach (var part in parts)
            foreach (var feature in SplitTop(part, '&'))
                ParseOne(feature, q);
        return q;
    }

    private static void ParseOne(string text, CssMediaQuery q)
    {
        // "screen and (min-width: 900px)" → берём только функции в скобках и известные ключевые слова.
        int i = 0;
        while (i < text.Length)
        {
            int open = text.IndexOf('(', i);
            if (open < 0) break;
            int close = text.IndexOf(')', open);
            if (close < 0) break;
            string body = text.Substring(open + 1, close - open - 1).Trim();
            int colon = body.IndexOf(':');
            if (colon < 0) q.Features.Add(new CssMediaFeature(body.ToLowerInvariant(), null));
            else q.Features.Add(new CssMediaFeature(body[..colon].Trim().ToLowerInvariant(), body[(colon + 1)..].Trim()));
            i = close + 1;
        }
    }

    private static List<string> SplitTop(string text, char sep)
    {
        var list = new List<string>();
        int depth = 0;
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '(') depth++;
            else if (c == ')') { if (depth > 0) depth--; }
            else if (c == sep && depth == 0) { list.Add(text.Substring(start, i - start)); start = i + 1; }
        }
        list.Add(text[start..]);
        return list;
    }
}
