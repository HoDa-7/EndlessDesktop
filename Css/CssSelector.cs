using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace EndlessDesktop.Css;

/// <summary>
/// Разбор селекторов: .class, #id, [attr], [attr=value], :hover, :focus, :focus-visible,
/// :active, :disabled, :checked, :nth-child(...), ::before, ::after.
/// Потомки и комбинаторы также поддерживаются — сравнение идёт по последнему составному селектору,
/// а ограничения WinForms документированы в docs/theming.md.
/// </summary>
public static class CssSelectorParser
{
    public static List<CssCompoundSelector> ParseList(string text, CssPosition position, List<CssDiagnostic> diagnostics)
    {
        var result = new List<CssCompoundSelector>();
        if (string.IsNullOrWhiteSpace(text)) return result;

        foreach (var raw in SplitTopLevel(text, ','))
        {
            string part = raw.Trim();
            if (part.Length == 0) continue;

            // Берём самый правый составной селектор: .card .title → .title.
            // Комбинаторы потомка в WinForms не моделируются — линтер честно предупреждает.
            if (HasCombinator(part))
                diagnostics.Add(new CssDiagnostic(CssSeverity.Warning, position,
                    $"«{part.Trim()}»: комбинаторы не поддерживаются — применён самый правый селектор «{RightmostCompound(part)}»."));
            var sel = ParseCompound(RightmostCompound(part), position, diagnostics);
            if (!sel.IsEmpty) result.Add(sel);
        }
        return result;
    }

    private static bool HasCombinator(string selector)
    {
        int depth = 0;
        char quote = '\0';
        for (int i = 0; i < selector.Length; i++)
        {
            char c = selector[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
            if (c is '"' or '\'') { quote = c; continue; }
            if (c is '[' or '(') depth++;
            else if (c is ']' or ')') { if (depth > 0) depth--; }
            else if (depth == 0 && (c == ' ' || c == '>' || c == '+' || c == '~')) return true;
        }
        return false;
    }

    private static string RightmostCompound(string selector)
    {
        int depth = 0;
        char quote = '\0';
        int cut = -1;
        for (int i = 0; i < selector.Length; i++)
        {
            char c = selector[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
            if (c is '"' or '\'') { quote = c; continue; }
            if (c == '[' || c == '(') depth++;
            else if (c == ']' || c == ')') { if (depth > 0) depth--; }
            else if (depth == 0 && (c == ' ' || c == '>' || c == '+' || c == '~')) cut = i;
        }
        return cut >= 0 && cut + 1 < selector.Length ? selector[(cut + 1)..].Trim() : selector.Trim();
    }

    private static CssCompoundSelector ParseCompound(string text, CssPosition position, List<CssDiagnostic> diagnostics)
    {
        var sel = new CssCompoundSelector { Text = text };
        int i = 0;

        while (i < text.Length)
        {
            char c = text[i];

            if (char.IsLetter(c) || c == '_')
            {
                int start = i;
                while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] is '-' or '_')) i++;
                sel.Tags.Add(text[start..i].ToLowerInvariant());
                continue;
            }

            if (c == '*') { i++; continue; }

            if (c == '.')
            {
                i++;
                string name = ReadIdent(text, ref i);
                if (name.Length == 0)
                {
                    diagnostics.Add(new CssDiagnostic(CssSeverity.Error, position, "Пустое имя класса после '.'."));
                    continue;
                }
                sel.Classes.Add(name);
                continue;
            }

            if (c == '#')
            {
                i++;
                string name = ReadIdent(text, ref i);
                if (name.Length == 0)
                {
                    diagnostics.Add(new CssDiagnostic(CssSeverity.Error, position, "Пустое имя id после '#'."));
                    continue;
                }
                sel.Ids.Add(name);
                continue;
            }

            if (c == '[')
            {
                int end = text.IndexOf(']', i);
                if (end < 0)
                {
                    diagnostics.Add(new CssDiagnostic(CssSeverity.Error, position, "Незакрытый селектор атрибута '['."));
                    break;
                }
                string body = text.Substring(i + 1, end - i - 1).Trim();
                ParseAttribute(body, sel, position, diagnostics);
                i = end + 1;
                continue;
            }

            if (c == ':')
            {
                i++;
                bool element = i < text.Length && text[i] == ':';
                if (element) i++;
                string name = ReadIdent(text, ref i).ToLowerInvariant();
                string? arg = null;
                if (i < text.Length && text[i] == '(')
                {
                    int close = FindClosingParen(text, i);
                    arg = close > i ? text.Substring(i + 1, close - i - 1).Trim() : "";
                    i = close < 0 ? text.Length : close + 1;
                }

                if (name.Length == 0)
                {
                    diagnostics.Add(new CssDiagnostic(CssSeverity.Error, position, "Пустое имя псевдокласса после ':'."));
                    continue;
                }

                if (element) sel.PseudoElements.Add(name);
                else sel.PseudoClasses.Add((name, arg));
                continue;
            }

            // Неизвестный символ в составном селекторе.
            diagnostics.Add(new CssDiagnostic(CssSeverity.Warning, position,
                $"Неизвестный символ «{c}» в селекторе «{text}»."));
            i++;
        }

        return sel;
    }

    private static void ParseAttribute(string body, CssCompoundSelector sel, CssPosition position, List<CssDiagnostic> diagnostics)
    {
        if (body.Length == 0)
        {
            diagnostics.Add(new CssDiagnostic(CssSeverity.Error, position, "Пустой селектор атрибута []."));
            return;
        }

        int idx = 0;
        while (idx < body.Length && (char.IsLetterOrDigit(body[idx]) || body[idx] is '-' or '_' or ':')) idx++;
        string name = body[..idx].Trim();
        if (name.Length == 0)
        {
            diagnostics.Add(new CssDiagnostic(CssSeverity.Error, position, $"Некорректный атрибут «[{body}]»."));
            return;
        }

        string rest = body[idx..].Trim();
        if (rest.Length == 0)
        {
            sel.Attributes.Add((name.ToLowerInvariant(), null, null));
            return;
        }

        string op = rest[0] switch
        {
            '=' => "=",
            '~' => "~=",
            '|' => "|=",
            '^' => "^=",
            '$' => "$=",
            '*' => "*=",
            _ => ""
        };

        if (op.Length == 0)
        {
            diagnostics.Add(new CssDiagnostic(CssSeverity.Error, position, $"Некорректный оператор атрибута «[{body}]»."));
            return;
        }

        int valueStart = op.Length;
        if (op.Length > 1) { if (rest.Length < 2 || rest[1] != '=') { diagnostics.Add(new CssDiagnostic(CssSeverity.Error, position, $"Некорректный оператор «{op}».")); return; } }
        if (op == "=" && rest.Length > 0 && rest[0] == '=') valueStart = 1;
        else valueStart = op.Length;

        string value = rest[valueStart..].Trim();
        value = TrimQuotes(value);
        sel.Attributes.Add((name.ToLowerInvariant(), value, op));
    }

    private static string TrimQuotes(string s)
    {
        s = s.Trim();
        if (s.Length >= 2 && (s[0] == '"' || s[0] == '\'') && s[^1] == s[0]) return s[1..^1];
        return s;
    }

    private static int FindClosingParen(string text, int open)
    {
        int depth = 0;
        for (int i = open; i < text.Length; i++)
        {
            if (text[i] == '(') depth++;
            else if (text[i] == ')') { depth--; if (depth == 0) return i; }
        }
        return -1;
    }

    private static string ReadIdent(string text, ref int i)
    {
        int start = i;
        while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] is '-' or '_')) i++;
        return text[start..i];
    }

    private static List<string> SplitTopLevel(string text, char sep)
    {
        var list = new List<string>();
        int depth = 0;
        char quote = '\0';
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
            if (c is '"' or '\'') { quote = c; continue; }
            if (c is '[' or '(') depth++;
            else if (c is ']' or ')') { if (depth > 0) depth--; }
            else if (c == sep && depth == 0) { list.Add(text[start..i]); start = i + 1; }
        }
        list.Add(text[start..]);
        return list;
    }

    /// Специфичность селектора: id → (1,0,0), класс/атрибут/псевдокласс → (0,1,0), тег/псевдоэлемент → (0,0,1).
    public static CssSpecificity Specificity(CssCompoundSelector sel)
    {
        int ids = sel.Ids.Count;
        int classes = sel.Classes.Count + sel.Attributes.Count + sel.PseudoClasses.Count;
        int types = sel.Tags.Count + sel.PseudoElements.Count;
        return new CssSpecificity(ids, classes, types);
    }
}
