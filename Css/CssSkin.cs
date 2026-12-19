using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;

namespace EndlessDesktop.Css;

/// <summary>
/// Мост между CSS-темой и отрисовкой: каждый визуальный элемент интерфейса собирается как
/// <see cref="CssElement"/> (тег + классы из <see cref="CssDom"/> + состояние + data-*), стиль
/// считается движком <see cref="CssStyleEngine"/> и кэшируется по (тег, классы, состояние, data-*).
///
/// Глобальные data-атрибуты (<c>data-theme</c>, <c>data-reduced-motion</c>, <c>data-forced-colors</c>)
/// выставляются на каждый элемент, поэтому селекторы вида <c>.window-frame[data-theme="light"]</c>
/// работают без DOM-дерева. Контекст <c>@media</c> пересчитывается по размеру окна приложения
/// (<see cref="SetViewport"/>).
/// </summary>
public static class CssSkin
{
    private sealed class Entry
    {
        public CssComputedStyle Style = new();
        public Dictionary<string, Color> Colors = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, double> Numbers = new(StringComparer.OrdinalIgnoreCase);
    }

    private static readonly object Gate = new();
    private static readonly Dictionary<string, Entry> Cache = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, KeyframesInfo> KeyframeCache = new(StringComparer.OrdinalIgnoreCase);

    private static CssCompiledTheme? _theme;
    private static CssStyleEngine? _engine;
    private static CssMediaContext _media = new();
    private static CssValueResolver? _resolver;
    private static string _source = "";

    /// Движок каскада для текущей темы (null — темы нет, работают значения Sx).
    public static CssStyleEngine? Engine => _engine;

    /// Тема, из которой собран движок.
    public static CssCompiledTheme? Theme => _theme;

    /// Контекст @media, с которым отфильтрованы правила.
    public static CssMediaContext Media => _media;

    /// true, если тема загружена и в ней есть хоть одно правило (иначе не тратим время на каскад).
    public static bool Active => _engine is not null && _theme is { Rules.Count: > 0 };

    /// Плоский токен темы по имени (для мест, где классы не используются): цвет с fallback.
    public static Color TokenColor(string token, Color fallback)
    {
        lock (Gate)
        {
            if (_theme is null || _resolver is null) return fallback;
            var raw = _theme.EffectiveVariables(_media).TryGetValue(token, out var v) ? v : null;
            if (string.IsNullOrWhiteSpace(raw)) return fallback;
            return _resolver.TryColor(raw, out var c) ? c : fallback;
        }
    }

    /// Плоский числовой токен темы по имени.
    public static double TokenNumber(string token, double fallback)
    {
        lock (Gate)
        {
            if (_theme is null || _resolver is null) return fallback;
            var raw = _theme.EffectiveVariables(_media).TryGetValue(token, out var v) ? v : null;
            if (string.IsNullOrWhiteSpace(raw)) return fallback;
            return _resolver.TryNumber(raw, out var n) ? n : fallback;
        }
    }

    /// Плоский строковый токен темы по имени.
    public static string? TokenText(string token)
    {
        lock (Gate)
        {
            if (_theme is null || _resolver is null) return null;
            var raw = _theme.EffectiveVariables(_media).TryGetValue(token, out var v) ? v : null;
            if (string.IsNullOrWhiteSpace(raw)) return null;
            return _resolver.SubstituteVars(raw).Trim();
        }
    }

    /// Ставит тему для отрисовки. Вызывается из CssTheme при загрузке; сбрасывает кэш.
    /// Тема хранится целиком (включая правила и переменные внутри @media) — движок сам фильтрует
    /// правила по контексту, поэтому смена размера окна не требует перезагрузки файла.
    public static void SetTheme(CssCompiledTheme? theme, CssMediaContext? media = null)
    {
        lock (Gate)
        {
            _theme = theme;
            _media = media ?? BuildMediaContext();
            _source = theme?.Source ?? "";
            KeyframeCache.Clear();
            RebuildEngine();
        }
        CssStateBinder.ReapplyAll();
    }

    /// Текущий размер окна приложения (в пикселях) для @media (min-width/max-width/min-height/max-height).
    /// Пересчитывает контекст, движок и кэш, затем просит CssTheme пересобрать плоские токены Sx.
    public static void SetViewport(int width, int height)
    {
        if (width <= 0 || height <= 0) return;
        bool changed;
        lock (Gate)
        {
            if (_media.Width == width && _media.Height == height) return;
            _media.Width = width;
            _media.Height = height;
            changed = _theme is not null;
            if (changed) RebuildEngine();
        }
        if (!changed) return;
        try { CssTheme.RefreshMedia(); }
        catch (Exception ex) { Logger.Error("CssSkin.RefreshMedia", ex); }
        CssStateBinder.ReapplyAll();
    }

    private static void RebuildEngine()
    {
        Cache?.Clear();
        _engine = _theme is null ? null : new CssStyleEngine(_theme, _media);
        _resolver = _theme is null
            ? null
            : new CssValueResolver(_theme.EffectiveVariables(_media), new List<CssDiagnostic>(),
                new CssPosition(_theme.Source, 1, 1));
    }

    /// Контекст @media по системе: тема, «уменьшить движение», высокая контрастность и размер экрана.
    /// Размер затем уточняется по окну приложения через <see cref="SetViewport"/>.
    public static CssMediaContext BuildMediaContext()
    {
        var ctx = CssMediaContext.FromSystem();
        try
        {
            var screen = System.Windows.Forms.Screen.PrimaryScreen;
            if (screen is not null) ctx.WithSize(screen.WorkingArea.Width, screen.WorkingArea.Height);
        }
        catch { }
        return ctx;
    }

    /// Стиль элемента по строке классов (через пробел). Возвращает null, если темы нет.
    public static CssComputedStyle? Style(string classes, CssState state = CssState.None, string tag = "",
        string? dataState = null, IReadOnlyDictionary<string, string>? attrs = null, string? pseudo = null)
    {
        if (_engine is null) return null;
        string key = KeyOf(tag, classes, state, dataState, attrs, pseudo);
        lock (Gate)
        {
            if (Cache.TryGetValue(key, out var cached)) return cached.Style;
        }

        var element = BuildElement(classes, state, tag, dataState, attrs);
        CssComputedStyle style;
        try { style = _engine.Compute(element, pseudo); }
        catch { return null; }

        var entry = new Entry { Style = style };
        lock (Gate) Cache[key] = entry;
        return style;
    }

    /// Цвет свойства для элемента; fallback — значение по умолчанию из Sx.
    public static Color Color(string classes, string property, Color fallback, CssState state = CssState.None,
        string tag = "", string? dataState = null, IReadOnlyDictionary<string, string>? attrs = null, string? pseudo = null)
    {
        var entry = EntryOf(classes, state, tag, dataState, attrs, pseudo);
        if (entry is null || _resolver is null) return fallback;

        lock (Gate)
        {
            if (entry.Colors.TryGetValue(property, out var cached)) return cached;
        }

        string? raw = entry.Style[property];
        if (raw is null) return fallback;
        if (!_resolver.TryColor(raw, out var color)) return fallback;

        lock (Gate) entry.Colors[property] = color;
        return color;
    }

    /// Число свойства (px, ms, доли) для элемента.
    public static double Number(string classes, string property, double fallback, CssState state = CssState.None,
        string tag = "", string? dataState = null, IReadOnlyDictionary<string, string>? attrs = null, string? pseudo = null)
    {
        var entry = EntryOf(classes, state, tag, dataState, attrs, pseudo);
        if (entry is null || _resolver is null) return fallback;

        lock (Gate)
        {
            if (entry.Numbers.TryGetValue(property, out var cached)) return cached;
        }

        string? raw = entry.Style[property];
        if (raw is null) return fallback;
        if (!_resolver.TryNumber(raw, out var number)) return fallback;

        lock (Gate) entry.Numbers[property] = number;
        return number;
    }

    /// Целое число свойства (радиусы, толщины, размеры).
    public static int Int(string classes, string property, int fallback, CssState state = CssState.None,
        string tag = "", string? dataState = null, IReadOnlyDictionary<string, string>? attrs = null, string? pseudo = null)
        => (int)Math.Round(Number(classes, property, fallback, state, tag, dataState, attrs, pseudo));

    /// Сырое значение свойства — для строковых свойств (content, font-family, transition, cursor).
    public static string? Text(string classes, string property, CssState state = CssState.None,
        string tag = "", string? dataState = null, IReadOnlyDictionary<string, string>? attrs = null, string? pseudo = null)
        => Style(classes, state, tag, dataState, attrs, pseudo)?[property];

    /// true, если у элемента задано свойство (даже если значение не разобралось).
    public static bool Has(string classes, string property, CssState state = CssState.None, string tag = "",
        string? dataState = null, IReadOnlyDictionary<string, string>? attrs = null, string? pseudo = null)
        => Style(classes, state, tag, dataState, attrs, pseudo)?.Has(property) == true;

    /// Свойство как булево: true/false, 1/0, on/off, yes/no. null — не задано.
    public static bool? Flag(string classes, string property, CssState state = CssState.None, string tag = "",
        string? dataState = null, IReadOnlyDictionary<string, string>? attrs = null, string? pseudo = null)
    {
        string? raw = Text(classes, property, state, tag, dataState, attrs, pseudo)?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(raw)) return null;
        if (raw is "true" or "1" or "on" or "yes" or "visible" or "block") return true;
        if (raw is "false" or "0" or "off" or "no" or "hidden" or "none") return false;
        return null;
    }

    /// Значение content для элемента или псевдоэлемента (снимает кавычки, понимает attr(...)).
    /// Пустая строка — content не задан.
    public static string Content(string classes, CssState state = CssState.None, string tag = "",
        string? dataState = null, IReadOnlyDictionary<string, string>? attrs = null, string? pseudo = null)
    {
        string? raw = Text(classes, "content", state, tag, dataState, attrs, pseudo);
        return DecodeContent(raw, attrs);
    }

    /// Декодирует CSS-строку content: кавычки, escape-последовательности, attr(name).
    public static string DecodeContent(string? raw, IReadOnlyDictionary<string, string>? attrs = null)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        string v = raw.Trim();
        if (v.Equals("none", StringComparison.OrdinalIgnoreCase) || v.Equals("normal", StringComparison.OrdinalIgnoreCase)) return "";
        if (v.StartsWith("attr(", StringComparison.OrdinalIgnoreCase) && v.EndsWith(")"))
        {
            string name = v[5..^1].Trim();
            if (attrs is not null && attrs.TryGetValue(name, out var val)) return val ?? "";
            return "";
        }
        if (v.Length >= 2 && (v[0] == '"' || v[0] == '\'') && v[^1] == v[0]) v = v[1..^1];
        var sb = new StringBuilder(v.Length);
        for (int i = 0; i < v.Length; i++)
        {
            if (v[i] == '\\' && i + 1 < v.Length)
            {
                char n = v[++i];
                sb.Append(n switch { 'n' => '\n', 't' => '\t', 'r' => '\r', _ => n });
            }
            else sb.Append(v[i]);
        }
        return sb.ToString();
    }

    /// Сводка применённых свойств — для журнала и интеграционного теста.
    /// Пример: "window-frame[hover] border-color=#ff0000; border-width=4"
    public static string Describe(string classes, CssState state = CssState.None, string tag = "",
        string? dataState = null, IReadOnlyDictionary<string, string>? attrs = null, string? pseudo = null)
    {
        var style = Style(classes, state, tag, dataState, attrs, pseudo);
        if (style is null || style.Values.Count == 0) return "";
        var sb = new StringBuilder();
        sb.Append(classes);
        if (state != CssState.None) sb.Append('[').Append(state).Append(']');
        if (!string.IsNullOrEmpty(dataState)) sb.Append("[data-state=").Append(dataState).Append(']');
        if (pseudo is not null) sb.Append("::").Append(pseudo);
        sb.Append(' ');
        var first = true;
        foreach (var (property, value) in style.Values)
        {
            if (!first) sb.Append("; ");
            sb.Append(property).Append('=').Append(value);
            first = false;
        }
        return sb.ToString();
    }

    // ═══════════════════════════════════════════════════════════
    //  Тайминги, переходы, keyframes
    // ═══════════════════════════════════════════════════════════

    /// Тайминг перехода/анимации свойства: из `transition`/`transition-duration`/`animation-*`,
    /// а при отсутствии — из плоских токенов --transition-duration/--transition-easing.
    public static CssTiming Timing(string classes, string property, CssState state = CssState.None, string tag = "",
        string? dataState = null, IReadOnlyDictionary<string, string>? attrs = null)
    {
        int fallbackMs = Math.Max(0, Sx.TransitionDurationMs);
        var fallbackEase = CssEasing.Parse(Sx.TransitionEasing);
        var style = Style(classes, state, tag, dataState, attrs);
        if (style is null) return new CssTiming(fallbackMs, 0, fallbackEase, 1, false, false);
        var timing = TimingOf(style, property, fallbackMs, fallbackEase);
        bool specified = style.Has("transition") || style.Has("transition-duration") || style.Has("transition-delay")
                         || style.Has("transition-timing-function") || style.Has("animation") || style.Has("animation-name")
                         || style.Has("animation-duration") || style.Has("animation-delay") || style.Has("animation-timing-function")
                         || style.Has("animation-iteration-count");
        return new CssTiming(timing.DurationMs, timing.DelayMs, timing.Easing, timing.Iterations, timing.Loop, specified);
    }

    private static CssTiming TimingOf(CssComputedStyle style, string property, int fallbackMs, CssEasing fallbackEase)
    {
        // 1. transition: <prop> <dur> <ease> <delay>, ...
        string? transition = style["transition"];
        if (transition is not null)
        {
            if (transition.Trim().Equals("none", StringComparison.OrdinalIgnoreCase))
                return new CssTiming(0, 0, fallbackEase, 1, false);
            var list = CssAnimationParser.ParseTransition(transition);
            var match = list.FirstOrDefault(t => t.Property.Equals(property, StringComparison.OrdinalIgnoreCase)
                                                 || t.Property.Equals("all", StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrEmpty(match.Property) && match.DurationMs >= 0 && !(match.DurationMs == 0 && match.Property == "all"))
                return new CssTiming(match.DurationMs, match.DelayMs, match.Easing, 1, false);
            if (!string.IsNullOrEmpty(match.Property)) return new CssTiming(match.DurationMs, match.DelayMs, match.Easing, 1, false);
        }

        // 2. transition-duration / -delay / -timing-function
        int duration = fallbackMs, delay = 0;
        var easing = fallbackEase;
        if (style["transition-duration"] is { } td) duration = CssAnimationParser.ParseTime(td);
        if (style["transition-delay"] is { } tdel) delay = CssAnimationParser.ParseTime(tdel);
        if (style["transition-timing-function"] is { } ttf) easing = CssEasing.Parse(ttf);

        // 3. @keyframes-анимация: animation-duration / -delay / -timing-function / animation
        string? animation = style["animation"];
        if (animation is not null)
        {
            var parsed = ParseAnimationShorthand(animation);
            if (parsed.Name.Length > 0)
            {
                if (parsed.DurationMs >= 0) duration = parsed.DurationMs;
                if (parsed.DelayMs >= 0) delay = parsed.DelayMs;
                if (parsed.Easing is not null) easing = parsed.Easing;
                return new CssTiming(duration, delay, easing, parsed.Iterations, parsed.Loop);
            }
        }
        if (style.Has("animation-name") || style.Has("animation-duration"))
        {
            if (style["animation-duration"] is { } ad) duration = CssAnimationParser.ParseTime(ad);
            if (style["animation-delay"] is { } adl) delay = CssAnimationParser.ParseTime(adl);
            if (style["animation-timing-function"] is { } atf) easing = CssEasing.Parse(atf);
            int iterations = 1; bool loop = false;
            if (style["animation-iteration-count"] is { } aic)
            {
                if (aic.Trim().Equals("infinite", StringComparison.OrdinalIgnoreCase)) { loop = true; iterations = int.MaxValue; }
                else if (int.TryParse(aic.Trim(), out var n) && n > 0) iterations = n;
            }
            return new CssTiming(duration, delay, easing, iterations, loop);
        }

        return new CssTiming(duration, delay, easing, 1, false);
    }

    private struct AnimationShorthand
    {
        public string Name; public int DurationMs, DelayMs; public CssEasing? Easing; public int Iterations; public bool Loop;
    }

    private static AnimationShorthand ParseAnimationShorthand(string value)
    {
        var result = new AnimationShorthand { Name = "", DurationMs = -1, DelayMs = -1, Iterations = 1 };
        if (string.IsNullOrWhiteSpace(value)) return result;
        foreach (var raw in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // Берём первую анимацию списка.
            foreach (var token in raw.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string t = token.Trim();
                string lower = t.ToLowerInvariant();
                if (lower == "infinite") { result.Loop = true; result.Iterations = int.MaxValue; continue; }
                if (CssAnimationParser.IsTimeToken(t))
                {
                    int ms = CssAnimationParser.ParseTime(t);
                    if (result.DurationMs < 0) result.DurationMs = ms; else result.DelayMs = ms;
                    continue;
                }
                if (CssAnimationParser.IsEasingTokenPublic(t)) { result.Easing = CssEasing.Parse(t); continue; }
                if (int.TryParse(t, out var n) && n > 0) { result.Iterations = n; continue; }
                if (lower is "normal" or "reverse" or "alternate" or "alternate-reverse" or "forwards" or "backwards" or "both" or "running" or "paused" or "none") continue;
                if (result.Name.Length == 0) result.Name = t;
            }
            break;
        }
        return result;
    }

    /// Значение числового свойства, анимируемого через @keyframes, в момент elapsedMs от старта.
    /// Fallback — если анимация не задана у элемента. Поддерживает from/to/проценты и несколько кадров.
    public static double? KeyframeNumber(string classes, string property, double fallback, double elapsedMs,
        CssState state = CssState.None, string tag = "", string? dataState = null,
        IReadOnlyDictionary<string, string>? attrs = null)
    {
        var (frames, timing) = ResolveKeyframes(classes, state, tag, dataState, attrs);
        if (frames is null || frames.Count == 0) return null;
        double t = AnimationProgress(timing, elapsedMs);
        if (t < 0) return fallback;
        double eased = timing.Easing.Evaluate((float)t);
        // Перебираем кадры, где свойство задано; интерполируем между соседними.
        (double Offset, double Value)? prev = null;
        foreach (var fr in frames)
        {
            string? raw = fr.Declarations.FirstOrDefault(d => d.Property.Equals(property, StringComparison.OrdinalIgnoreCase))?.Value;
            if (raw is null) continue;
            if (!_resolver!.TryNumber(raw, out var val)) continue;
            if (prev is null) { if (eased <= fr.Offset) return val; prev = (fr.Offset, val); continue; }
            if (eased <= fr.Offset)
            {
                double span = fr.Offset - prev.Value.Offset;
                double k = span <= 0 ? 1 : (eased - prev.Value.Offset) / span;
                return prev.Value.Value + (val - prev.Value.Value) * k;
            }
            prev = (fr.Offset, val);
        }
        return prev?.Value ?? fallback;
    }

    /// Значение цвета, анимируемого через @keyframes. null — анимация не задана.
    public static Color? KeyframeColor(string classes, string property, Color fallback, double elapsedMs,
        CssState state = CssState.None, string tag = "", string? dataState = null,
        IReadOnlyDictionary<string, string>? attrs = null)
    {
        var (frames, timing) = ResolveKeyframes(classes, state, tag, dataState, attrs);
        if (frames is null || frames.Count == 0) return null;
        double t = AnimationProgress(timing, elapsedMs);
        if (t < 0) return fallback;
        double eased = timing.Easing.Evaluate((float)t);
        (double Offset, Color Value)? prev = null;
        foreach (var fr in frames)
        {
            string? raw = fr.Declarations.FirstOrDefault(d => d.Property.Equals(property, StringComparison.OrdinalIgnoreCase))?.Value;
            if (raw is null) continue;
            if (!_resolver!.TryColor(raw, out var val)) continue;
            if (prev is null) { if (eased <= fr.Offset) return val; prev = (fr.Offset, val); continue; }
            if (eased <= fr.Offset)
            {
                double span = fr.Offset - prev.Value.Offset;
                double k = span <= 0 ? 1 : (eased - prev.Value.Offset) / span;
                return LerpColor(prev.Value.Value, val, (float)k);
            }
            prev = (fr.Offset, val);
        }
        return prev?.Value ?? fallback;
    }

    /// Анимированный transform (из @keyframes property=transform). null — анимация не задана.
    public static (float TranslateX, float TranslateY, float Scale, float Rotate)? KeyframeTransform(string classes, double elapsedMs,
        CssState state = CssState.None, string tag = "", string? dataState = null,
        IReadOnlyDictionary<string, string>? attrs = null)
    {
        var (frames, timing) = ResolveKeyframes(classes, state, tag, dataState, attrs);
        if (frames is null || frames.Count == 0) return null;
        double t = AnimationProgress(timing, elapsedMs);
        if (t < 0) return null;
        double eased = timing.Easing.Evaluate((float)t);
        (double Offset, (float tx, float ty, float sc, float rot) Value)? prev = null;
        foreach (var fr in frames)
        {
            string? raw = fr.Declarations.FirstOrDefault(d => d.Property.Equals("transform", StringComparison.OrdinalIgnoreCase))?.Value;
            if (raw is null) continue;
            var value = CssAnimationParser.ParseTransform(raw);
            if (prev is null) { if (eased <= fr.Offset) return value; prev = (fr.Offset, value); continue; }
            if (eased <= fr.Offset)
            {
                double span = fr.Offset - prev.Value.Offset;
                float k = span <= 0 ? 1 : (float)((eased - prev.Value.Offset) / span);
                var a = prev.Value.Value;
                return (a.tx + (value.TranslateX - a.tx) * k,
                        a.ty + (value.TranslateY - a.ty) * k,
                        a.sc + (value.Scale - a.sc) * k,
                        a.rot + (value.RotateDeg - a.rot) * k);
            }
            prev = (fr.Offset, value);
        }
        return prev?.Value;
    }

    /// Есть ли у элемента @keyframes-анимация (animation-name указывает на существующие кадры).
    public static bool HasAnimation(string classes, CssState state = CssState.None, string tag = "",
        string? dataState = null, IReadOnlyDictionary<string, string>? attrs = null)
        => ResolveKeyframes(classes, state, tag, dataState, attrs).Frames is { Count: > 0 };

    private static double AnimationProgress(CssTiming timing, double elapsedMs)
    {
        double elapsed = elapsedMs - timing.DelayMs;
        if (elapsed < 0) return 0;
        if (timing.DurationMs <= 0) return 1;
        double t = elapsed / timing.DurationMs;
        if (timing.Loop) return t - Math.Floor(t);
        if (t > 1) t = 1;
        return t;
    }

    private sealed class KeyframesInfo
    {
        public List<(double Offset, List<CssDeclaration> Declarations)> Frames = new();
    }

    private static (List<(double Offset, List<CssDeclaration> Declarations)>? Frames, CssTiming Timing) ResolveKeyframes(
        string classes, CssState state, string tag, string? dataState, IReadOnlyDictionary<string, string>? attrs)
    {
        var style = Style(classes, state, tag, dataState, attrs);
        if (style is null || _theme is null) return (null, default);
        string? name = null;
        if (style["animation-name"] is { } an) name = an.Trim().Trim('"', '\'');
        else if (style["animation"] is { } a) name = ParseAnimationShorthand(a).Name;
        if (string.IsNullOrEmpty(name) || name.Equals("none", StringComparison.OrdinalIgnoreCase)) return (null, default);
        var kf = _theme.Keyframes.FirstOrDefault(k => k.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (kf is null) return (null, default);
        var info = KeyframesOf(kf);
        if (info.Frames.Count == 0) return (null, default);
        var timing = TimingOf(style, "animation", Math.Max(1, (int)(Sx.TransitionDurationMs > 0 ? Sx.TransitionDurationMs : 200)),
            CssEasing.Parse(Sx.TransitionEasing));
        // animation-* свойства важнее перехода: пересобираем напрямую.
        int duration = timing.DurationMs, delay = timing.DelayMs;
        if (style["animation-duration"] is { } ad) duration = CssAnimationParser.ParseTime(ad);
        if (style["animation-delay"] is { } adl) delay = CssAnimationParser.ParseTime(adl);
        var easing = style["animation-timing-function"] is { } atf ? CssEasing.Parse(atf) : timing.Easing;
        int iterations = 1; bool loop = false;
        if (style["animation-iteration-count"] is { } aic)
        {
            if (aic.Trim().Equals("infinite", StringComparison.OrdinalIgnoreCase)) { loop = true; iterations = int.MaxValue; }
            else if (int.TryParse(aic.Trim(), out var n) && n > 0) iterations = n;
        }
        return (info.Frames, new CssTiming(duration, delay, easing, iterations, loop));
    }

    private static KeyframesInfo KeyframesOf(CssKeyframes kf)
    {
        lock (Gate)
        {
            if (KeyframeCache.TryGetValue(kf.Name, out var info)) return info;
            var list = new List<(double Offset, List<CssDeclaration> Declarations)>();
            foreach (var (offsets, decls) in kf.Frames)
            {
                foreach (var raw in offsets.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    double offset = ParseKeyframeOffset(raw);
                    if (offset < 0) continue;
                    list.Add((offset, decls));
                }
            }
            list.Sort((a, b) => a.Offset.CompareTo(b.Offset));
            info = new KeyframesInfo { Frames = list };
            KeyframeCache[kf.Name] = info;
            return info;
        }
    }

    private static double ParseKeyframeOffset(string raw)
    {
        string t = raw.Trim().ToLowerInvariant();
        if (t is "from" or "0%" or "0") return 0;
        if (t is "to" or "100%") return 1;
        if (t.EndsWith('%') && double.TryParse(t[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var p)) return Math.Clamp(p / 100.0, 0, 1);
        if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var f)) return Math.Clamp(f, 0, 1);
        return -1;
    }

    /// Интерполяция двух цветов (ARGB) с коэффициентом 0..1.
    public static Color LerpColor(Color from, Color to, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return System.Drawing.Color.FromArgb(
            (int)Math.Round(from.A + (to.A - from.A) * t),
            (int)Math.Round(from.R + (to.R - from.R) * t),
            (int)Math.Round(from.G + (to.G - from.G) * t),
            (int)Math.Round(from.B + (to.B - from.B) * t));
    }

    /// Цвет свойства, плавно переходящий между двумя состояниями (для :hover и т.п).
    public static Color TransitionColor(string classes, string property, Color fromFallback, Color toFallback,
        CssState fromState, CssState toState, float t, string tag = "", string? dataState = null,
        IReadOnlyDictionary<string, string>? attrs = null)
    {
        var from = CssSkin.Color(classes, property, fromFallback, fromState, tag, dataState, attrs);
        var to = CssSkin.Color(classes, property, toFallback, toState, tag, dataState, attrs);
        return LerpColor(from, to, t);
    }

    private static CssElement BuildElement(string classes, CssState state, string tag, string? dataState,
        IReadOnlyDictionary<string, string>? attrs)
    {
        var element = new CssElement(string.IsNullOrEmpty(tag) ? "div" : tag);
        foreach (var cls in classes.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            element.Classes.Add(cls);
        if (!string.IsNullOrEmpty(dataState)) element.Attr("data-state", dataState);
        // Глобальные data-* на каждом элементе: [data-theme="light"] работает без DOM-дерева.
        element.Attr("data-theme", _media.PrefersDark ? "dark" : "light");
        element.Attr("data-reduced-motion", _media.PrefersReducedMotion ? "true" : "false");
        element.Attr("data-forced-colors", _media.ForcedColors ? "true" : "false");
        if (attrs is not null)
            foreach (var (k, v) in attrs)
                if (!string.IsNullOrEmpty(k)) element.Attr(k, v ?? "");
        element.State = state;
        return element;
    }

    /// Единый ключ кэша: тег|классы|состояние|data-state|attrs|pseudo.
    private static string KeyOf(string tag, string classes, CssState state, string? dataState,
        IReadOnlyDictionary<string, string>? attrs, string? pseudo)
    {
        var key = string.Concat(tag, "|", classes, "|", ((int)state).ToString(), "|", dataState ?? "", "|", pseudo ?? "");
        if (attrs is null || attrs.Count == 0) return key;
        var sb = new StringBuilder(key);
        foreach (var kv in attrs.OrderBy(a => a.Key, StringComparer.OrdinalIgnoreCase))
            sb.Append('|').Append(kv.Key).Append('=').Append(kv.Value);
        return sb.ToString();
    }

    private static Entry? EntryOf(string classes, CssState state, string tag, string? dataState,
        IReadOnlyDictionary<string, string>? attrs, string? pseudo)
    {
        string key = KeyOf(tag, classes, state, dataState, attrs, pseudo);
        lock (Gate)
        {
            if (Cache.TryGetValue(key, out var cached)) return cached;
        }

        var style = Style(classes, state, tag, dataState, attrs, pseudo);
        if (style is null) return null;
        lock (Gate)
        {
            return Cache.TryGetValue(key, out var entry) ? entry : null;
        }
    }
}

/// <summary>Тайминг перехода/анимации: длительность, задержка, кривая, число повторов.</summary>
public readonly struct CssTiming
{
    public CssTiming(int durationMs, int delayMs, CssEasing easing, int iterations = 1, bool loop = false, bool specified = true)
    {
        DurationMs = Math.Max(0, durationMs);
        DelayMs = delayMs;
        Easing = easing ?? CssEasing.Ease;
        Iterations = iterations;
        Loop = loop;
        Specified = specified;
    }

    public int DurationMs { get; }
    public int DelayMs { get; }
    public CssEasing Easing { get; }
    public int Iterations { get; }
    public bool Loop { get; }
    /// true — тайминг задан в CSS (transition/animation), false — взят из плоских токенов по умолчанию.
    public bool Specified { get; }
}
