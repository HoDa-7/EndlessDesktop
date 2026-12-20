using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace EndlessDesktop.Css;

/// <summary>Псевдоклассы состояния, которые понимает движок.</summary>
[Flags]
public enum CssState
{
    None = 0,
    Hover = 1 << 0,
    Focus = 1 << 1,
    /// focus-visible: только клавиатурный фокус (мышь его не даёт).
    FocusVisible = 1 << 2,
    Active = 1 << 3,
    Disabled = 1 << 4,
    Checked = 1 << 5,
    Selected = 1 << 6,
    Open = 1 << 7,
}

/// <summary>Элемент карты классов: имя тега, id, классы, data-атрибуты, состояние, позиция среди соседей.</summary>
public sealed class CssElement
{
    public CssElement(string tag, string? id = null)
    {
        Tag = tag;
        Id = id;
    }

    public string Tag { get; }
    public string? Id { get; }
    public HashSet<string> Classes { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Attributes { get; } = new(StringComparer.OrdinalIgnoreCase);
    public CssState State { get; set; }
    /// Индекс среди однотипных соседей (для :nth-child), с 1.
    /// 0 = неизвестно (соседи не смоделированы) — тогда :first-child/:nth-child не срабатывают честно.
    public int SiblingIndex { get; set; }
    /// Всего однотипных соседей (для :last-child). 0 = неизвестно — :last-child не срабатывает.
    public int SiblingCount { get; set; }
    public CssElement? Parent { get; set; }

    public CssElement With(params string[] classes)
    {
        foreach (var c in classes) if (!string.IsNullOrWhiteSpace(c)) Classes.Add(c);
        return this;
    }

    public CssElement Attr(string name, string value)
    {
        Attributes[name] = value;
        return this;
    }

    public CssElement WithState(CssState state)
    {
        State |= state;
        return this;
    }

    public CssElement WithoutState(CssState state)
    {
        State &= ~state;
        return this;
    }
}

/// <summary>Результат каскада: итоговые значения свойств для элемента.</summary>
public sealed class CssComputedStyle
{
    public Dictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string? this[string property]
        => Values.TryGetValue(property, out var v) ? v : null;

    public bool Has(string property) => Values.ContainsKey(property);

    public string? Get(string property, string? fallback = null)
        => Values.TryGetValue(property, out var v) ? v : fallback;
}

/// <summary>
/// Движок каскада: сопоставляет элемент правилам темы (класс, id, атрибут, псевдокласс состояния,
/// nth-child, псевдоэлементы), выбирает победителя по специфичности и !important,
/// подставляет var() и вычисляет значения.
///
/// Ограничения WinForms: состояния применяются перерисовкой кастомно-рисуемых элементов;
/// для стандартных контролов доступно только то, что реально меняется свойствами
/// (BackColor/ForeColor/Font) — см. docs/theming.md.
/// </summary>
public sealed class CssStyleEngine
{
    private readonly CssCompiledTheme _theme;
    private readonly CssMediaContext _media;
    private readonly List<CssRule> _rules;

    public CssStyleEngine(CssCompiledTheme theme, CssMediaContext? media = null)
    {
        _theme = theme;
        _media = media ?? CssMediaContext.FromSystem();
        // @media, не подходящие под текущий контекст, отбрасываем сразу.
        _rules = theme.Rules.Where(r => r.Media is null || CssMediaEvaluator.Matches(r.Media, _media)).ToList();
    }

    public CssCompiledTheme Theme => _theme;
    public CssMediaContext Media => _media;

    /// Считает итоговый стиль элемента.
    public CssComputedStyle Compute(CssElement element, string? pseudoElement = null)
    {
        var winners = new Dictionary<string, (CssDeclaration Decl, CssSpecificity Specificity, int Order)>(StringComparer.OrdinalIgnoreCase);
        int order = 0;

        foreach (var rule in _rules)
        {
            foreach (var selector in rule.Selectors.Selectors)
            {
                if (pseudoElement is null)
                {
                    if (selector.PseudoElements.Count > 0) continue;
                }
                else
                {
                    // Псевдоэлемент наследует объявления своего элемента (color, font и т.п.),
                    // поэтому участвуют и правила БЕЗ псевдоэлемента, и правила с ЭТИМ псевдоэлементом.
                    if (selector.PseudoElements.Count > 0
                        && !selector.PseudoElements.Contains(pseudoElement, StringComparer.OrdinalIgnoreCase)) continue;
                }

                if (!Matches(element, selector)) continue;

                var specificity = CssSelectorParser.Specificity(selector);
                foreach (var decl in rule.Declarations)
                {
                    order++;
                    if (winners.TryGetValue(decl.Property, out var current))
                    {
                        bool better = decl.Important != current.Decl.Important
                            ? decl.Important
                            : compare(specificity, current.Specificity, order, current.Order) >= 0;
                        if (!better) continue;
                    }
                    winners[decl.Property] = (decl, specificity, order);
                }
            }
        }

        var style = new CssComputedStyle();
        var resolver = new CssValueResolver(_theme.Variables, new List<CssDiagnostic>(), new CssPosition(_theme.Source, 1, 1));
        foreach (var (property, entry) in winners)
            style.Values[property] = resolver.SubstituteVars(entry.Decl.Value);
        return style;

        static int compare(CssSpecificity a, CssSpecificity b, int orderA, int orderB)
        {
            int c = a.CompareTo(b);
            return c != 0 ? c : orderA.CompareTo(orderB);
        }
    }

    /// Подходит ли составной селектор элементу (с учётом состояния и nth-child).
    public static bool Matches(CssElement element, CssCompoundSelector selector)
    {
        foreach (var tag in selector.Tags)
            if (!string.Equals(tag, element.Tag, StringComparison.OrdinalIgnoreCase)) return false;

        foreach (var id in selector.Ids)
            if (!string.Equals(id, element.Id, StringComparison.OrdinalIgnoreCase)) return false;

        foreach (var cls in selector.Classes)
            if (!element.Classes.Contains(cls)) return false;

        foreach (var (name, value, op) in selector.Attributes)
        {
            if (!element.Attributes.TryGetValue(name, out var actual)) return false;
            if (value is null || op is null) continue;
            bool ok = op switch
            {
                "=" => string.Equals(actual, value, StringComparison.OrdinalIgnoreCase),
                "~=" => actual.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                              .Any(p => string.Equals(p, value, StringComparison.OrdinalIgnoreCase)),
                "|=" => string.Equals(actual, value, StringComparison.OrdinalIgnoreCase)
                        || actual.StartsWith(value + "-", StringComparison.OrdinalIgnoreCase),
                "^=" => actual.StartsWith(value, StringComparison.OrdinalIgnoreCase),
                "$=" => actual.EndsWith(value, StringComparison.OrdinalIgnoreCase),
                "*=" => actual.Contains(value, StringComparison.OrdinalIgnoreCase),
                _ => false
            };
            if (!ok) return false;
        }

        foreach (var (name, arg) in selector.PseudoClasses)
        {
            bool matched = name switch
            {
                "hover" => element.State.HasFlag(CssState.Hover),
                "focus" => element.State.HasFlag(CssState.Focus),
                "focus-visible" => element.State.HasFlag(CssState.FocusVisible),
                "focus-within" => element.State.HasFlag(CssState.Focus) || element.State.HasFlag(CssState.FocusVisible),
                "active" => element.State.HasFlag(CssState.Active),
                "disabled" => element.State.HasFlag(CssState.Disabled),
                "enabled" => !element.State.HasFlag(CssState.Disabled),
                "checked" => element.State.HasFlag(CssState.Checked),
                "selected" => element.State.HasFlag(CssState.Selected),
                "open" => element.State.HasFlag(CssState.Open),
                "root" => element.Parent is null,
                "first-child" => element.SiblingIndex == 1,
                "last-child" => element.SiblingCount > 0 && element.SiblingIndex >= element.SiblingCount,
                "nth-child" => MatchesNth(element.SiblingIndex, arg),
                _ => false
            };
            if (!matched) return false;
        }

        return true;
    }

    /// :nth-child(...) — an+b, odd, even.
    public static bool MatchesNth(int index, string? arg)
    {
        if (index <= 0) return false;
        if (string.IsNullOrWhiteSpace(arg)) return false;
        string a = arg.Trim().ToLowerInvariant().Replace(" ", "");

        if (a == "odd") return index % 2 == 1;
        if (a == "even") return index % 2 == 0;
        if (int.TryParse(a, NumberStyles.Integer, CultureInfo.InvariantCulture, out int exact)) return index == exact;

        int nPos = a.IndexOf('n');
        if (nPos < 0) return false;

        string coefficient = a[..nPos];
        string offsetText = a[(nPos + 1)..];

        int coefficientValue = coefficient switch
        {
            "" or "+" => 1,
            "-" => -1,
            _ => int.TryParse(coefficient, NumberStyles.Integer, CultureInfo.InvariantCulture, out int cv) ? cv : 1
        };

        int offset = 0;
        if (offsetText.Length > 0)
            int.TryParse(offsetText, NumberStyles.Integer, CultureInfo.InvariantCulture, out offset);

        if (coefficientValue == 0) return index == offset;
        int diff = index - offset;
        return diff % coefficientValue == 0 && diff / coefficientValue >= 0;
    }

    /// Читает цвет из вычисленного стиля (с fallback).
    public bool TryColor(CssComputedStyle style, string property, out System.Drawing.Color color, System.Drawing.Color fallback)
    {
        color = fallback;
        string? raw = style[property];
        if (raw is null) return false;
        var resolver = new CssValueResolver(_theme.Variables, new List<CssDiagnostic>(), new CssPosition(_theme.Source, 1, 1));
        return resolver.TryColor(raw, out color);
    }

    /// Читает число из вычисленного стиля (с fallback).
    public bool TryNumber(CssComputedStyle style, string property, out double number, double fallback)
    {
        number = fallback;
        string? raw = style[property];
        if (raw is null) return false;
        var resolver = new CssValueResolver(_theme.Variables, new List<CssDiagnostic>(), new CssPosition(_theme.Source, 1, 1));
        return resolver.TryNumber(raw, out number);
    }
}
