using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace EndlessDesktop;

/// Режим рисования в стиле Paint: карандаш, кисть, маркер, ластик (стирает частями), линия, стрелка,
/// прямоугольник, скруглённый прямоугольник, эллипс, заливка, пипетка, палитра, толщина, отмена/возврат.
public partial class Form1
{
    private enum PaintTool { Pencil, Brush, Marker, Eraser, Line, Arrow, Rect, RoundRect, Ellipse, Fill, Dropper }

    private enum PaintItemKind { Tool, Swatch, Primary, Secondary, FillToggle, Slider, Undo, Redo, Clear, Exit }

    private readonly struct PaintItem
    {
        public PaintItem(Rectangle r, PaintItemKind kind, int index) { R = r; Kind = kind; Index = index; }
        public Rectangle R { get; }
        public PaintItemKind Kind { get; }
        public int Index { get; }
    }

    private static readonly UiIcon[] ToolIcons =
    {
        UiIcon.Pencil, UiIcon.Brush, UiIcon.Marker, UiIcon.Eraser, UiIcon.Line, UiIcon.Arrow,
        UiIcon.Rect, UiIcon.RoundRect, UiIcon.Ellipse, UiIcon.Fill, UiIcon.Dropper
    };

    private static readonly Color[] PaintPalette =
    {
        Color.FromArgb(0, 0, 0), Color.FromArgb(127, 127, 127), Color.FromArgb(136, 0, 21), Color.FromArgb(237, 28, 36),
        Color.FromArgb(255, 127, 39), Color.FromArgb(255, 242, 0), Color.FromArgb(34, 177, 76), Color.FromArgb(0, 162, 232),
        Color.FromArgb(255, 255, 255), Color.FromArgb(195, 195, 195), Color.FromArgb(185, 122, 87), Color.FromArgb(255, 174, 201),
        Color.FromArgb(255, 201, 14), Color.FromArgb(181, 230, 29), Color.FromArgb(63, 72, 204), Color.FromArgb(163, 73, 164)
    };

    private readonly List<List<StrokeData>> _undo = new(), _redo = new();
    private readonly List<PaintItem> _paintItems = new();
    private readonly object _paintKey = new();
    private bool _eraseChanged, _strokeSecondary;
    private int _paintHover = -1;

    private PaintTool CurrentTool => (PaintTool)Math.Clamp(_settings.DrawingTool, 0, ToolIcons.Length - 1);
    private Color PrimaryColor => Color.FromArgb(_settings.DrawingColorArgb);
    private Color SecondaryColor => Color.FromArgb(_settings.DrawingFillColorArgb);

    private static string ToolName(PaintTool t) => t switch
    {
        PaintTool.Pencil => Lang.Tr("Карандаш", "Pencil"),
        PaintTool.Brush => Lang.Tr("Кисть", "Brush"),
        PaintTool.Marker => Lang.Tr("Маркер", "Marker"),
        PaintTool.Eraser => Lang.Tr("Ластик", "Eraser"),
        PaintTool.Line => Lang.Tr("Линия", "Line"),
        PaintTool.Arrow => Lang.Tr("Стрелка", "Arrow"),
        PaintTool.Rect => Lang.Tr("Прямоугольник", "Rectangle"),
        PaintTool.RoundRect => Lang.Tr("Скруглённый", "Rounded"),
        PaintTool.Ellipse => Lang.Tr("Эллипс", "Ellipse"),
        PaintTool.Fill => Lang.Tr("Заливка", "Fill"),
        _ => Lang.Tr("Пипетка", "Eyedropper")
    };

    // ═══════════════════════════════════════════════════════════
    //  Включение режима
    // ═══════════════════════════════════════════════════════════

    private void SetDrawMode(bool on)
    {
        if (_drawMode == on) return;
        _drawMode = on;
        _stroke = null;
        _hover = null;
        Cursor = on ? Cursors.Cross : Cursors.Default;
        KickAnimation();
        Invalidate();
    }

    // ═══════════════════════════════════════════════════════════
    //  История (отмена / возврат). Штрихи после создания не изменяются, поэтому
    //  снимок — это просто копия списка ссылок: дёшево по памяти и времени.
    // ═══════════════════════════════════════════════════════════

    private void PushHistory()
    {
        _undo.Add(new List<StrokeData>(_settings.Strokes));
        if (_undo.Count > 100) _undo.RemoveAt(0);
        _redo.Clear();
    }

    private void PaintUndo()
    {
        if (_undo.Count == 0) return;
        _redo.Add(new List<StrokeData>(_settings.Strokes));
        _settings.Strokes = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        ScheduleSave();
        Invalidate();
    }

    private void PaintRedo()
    {
        if (_redo.Count == 0) return;
        _undo.Add(new List<StrokeData>(_settings.Strokes));
        _settings.Strokes = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        ScheduleSave();
        Invalidate();
    }

    private void PaintClear()
    {
        if (_settings.Strokes.Count == 0) return;
        PushHistory();
        _settings.Strokes = new List<StrokeData>();
        ScheduleSave();
        Invalidate();
    }

    // ═══════════════════════════════════════════════════════════
    //  Панель инструментов
    // ═══════════════════════════════════════════════════════════

    private const int PanelCols = 4;

    /// Палитра цветов рисования: тема может задать --paint-palette: #000, #fff, ...
    /// (значения — обычные CSS-цвета), иначе используется встроенная палитра.
    private static Color[] CurrentPalette()
    {
        string? raw = Css.CssSkin.TokenText("paint-palette");
        if (string.IsNullOrWhiteSpace(raw)) return PaintPalette;
        var list = new List<Color>();
        var resolver = new Css.CssValueResolver(CssTheme.Current.RawVariables, new List<Css.CssDiagnostic>(),
            new Css.CssPosition(CssTheme.Current.Source, 1, 1));
        foreach (var part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (resolver.TryColor(part, out var c)) list.Add(c);
        return list.Count > 0 ? list.ToArray() : PaintPalette;
    }

    /// Раскладка панели. t — прогресс выезда (0 — спрятана за левым краем, 1 — на месте).
    /// Размеры ячеек, отступы и высоты берутся из CSS-классов .paint-panel/.paint-tool/... (fallback — прежние числа).
    private Rectangle BuildPaintLayout(float t)
    {
        _paintItems.Clear();

        string panel = Css.CssDom.PaintPanel;
        string toolCls = Css.CssDom.PaintTool;
        string titleCls = "paint-title";
        string colorCls = "paint-color";
        string swatchCls = "paint-swatch";
        string sliderCls = "paint-slider";
        var palette = CurrentPalette();

        float baseHeight = (float)Css.CssSkin.Number(panel, "height", 468f);
        if (baseHeight < 100f) baseHeight = 468f;
        float sc = Math.Min(1f, (ClientSize.Height - 24f) / baseHeight);
        sc = Math.Max(0.62f, sc);
        int cell = Css.CssSkin.Int(toolCls, "width", (int)Math.Round(34 * sc));
        int gap = Css.CssSkin.Int(panel, "gap", Math.Max(3, (int)Math.Round(6 * sc)));
        int pad = Css.CssSkin.Int(panel, "padding", Math.Max(8, (int)Math.Round(12 * sc)));

        int width = pad * 2 + cell * PanelCols + gap * (PanelCols - 1);
        int header = Css.CssSkin.Int(titleCls, "height", (int)Math.Round(22 * sc));
        int toolRows = (ToolIcons.Length + PanelCols - 1) / PanelCols;
        int colorBox = Css.CssSkin.Int(colorCls, "width", (int)Math.Round(44 * sc));
        int swatch = Css.CssSkin.Int(swatchCls, "width", cell - 4);
        int swatchRows = (palette.Length + PanelCols - 1) / PanelCols;
        int sliderH = Css.CssSkin.Int(sliderCls, "height", (int)Math.Round(38 * sc));

        int height = pad + header + toolRows * (cell + gap) + colorBox + gap * 2 + swatchRows * (swatch + gap) + sliderH + gap + cell + pad;
        int x = 16 - (int)Math.Round((1f - Ease.OutCubic(t)) * (width + 40));
        int y = Math.Max(8, (ClientSize.Height - height) / 2);
        var panelRect = new Rectangle(x, y, width, height);

        int cy = y + pad + header;
        for (int i = 0; i < ToolIcons.Length; i++)
        {
            int col = i % PanelCols, row = i / PanelCols;
            _paintItems.Add(new PaintItem(new Rectangle(x + pad + col * (cell + gap), cy + row * (cell + gap), cell, cell), PaintItemKind.Tool, i));
        }
        cy += toolRows * (cell + gap) + gap / 2;

        // Основной / дополнительный цвет (как в Paint) и переключатель заливки.
        var secondary = new Rectangle(x + pad + colorBox / 3, cy + colorBox / 3, colorBox * 2 / 3 + 2, colorBox * 2 / 3 + 2);
        var primary = new Rectangle(x + pad, cy, colorBox * 2 / 3 + 2, colorBox * 2 / 3 + 2);
        _paintItems.Add(new PaintItem(secondary, PaintItemKind.Secondary, 0));
        _paintItems.Add(new PaintItem(primary, PaintItemKind.Primary, 0));
        int fillX = x + pad + colorBox + gap + 4;
        _paintItems.Add(new PaintItem(new Rectangle(fillX, cy + (colorBox - cell) / 2, x + width - pad - fillX, cell), PaintItemKind.FillToggle, 0));
        cy += colorBox + gap * 2;

        for (int i = 0; i < palette.Length; i++)
        {
            int col = i % PanelCols, row = i / PanelCols;
            _paintItems.Add(new PaintItem(new Rectangle(x + pad + col * (cell + gap) + 2, cy + row * (swatch + gap), swatch, swatch), PaintItemKind.Swatch, i));
        }
        cy += swatchRows * (swatch + gap);

        _paintItems.Add(new PaintItem(new Rectangle(x + pad, cy, width - pad * 2, sliderH), PaintItemKind.Slider, 0));
        cy += sliderH + gap;

        int actions = 4;
        int aw = (width - pad * 2 - gap * (actions - 1)) / actions;
        for (int i = 0; i < actions; i++)
            _paintItems.Add(new PaintItem(new Rectangle(x + pad + i * (aw + gap), cy, aw, cell),
                i switch { 0 => PaintItemKind.Undo, 1 => PaintItemKind.Redo, 2 => PaintItemKind.Clear, _ => PaintItemKind.Exit }, 0));

        return panelRect;
    }

    private const float MinBrush = 1f, MaxBrush = 48f;

    private void DrawPaintLayer(Graphics g)
    {
        string panel = Css.CssDom.PaintPanel;
        float speed = (float)Css.CssSkin.Number(panel, "animation-speed", 10.0);
        float t = _anim.Step(_paintKey, _drawMode, _frameDt, Math.Max(1f, speed));
        if (t <= 0.003f && !_drawMode) return;

        var panelRect = BuildPaintLayout(t);
        float s = Math.Max(0.62f, Math.Min(1f, (ClientSize.Height - 24f) / 468f));
        float opacity = Math.Clamp((float)Css.CssSkin.Number(panel, "opacity", 1.0), 0f, 1f);

        int radius = Css.CssSkin.Int(panel, "border-radius", 18);
        int spread = Css.CssSkin.Int(panel, "box-shadow-spread", 16);
        int shadowAlpha = Css.CssSkin.Int(panel, "box-shadow-alpha", 130);
        DrawShadow(g, panelRect, radius, spread, (int)(shadowAlpha * t));

        Color bg = Css.CssSkin.Color(panel, "background", Color.FromArgb(238, 24, 24, 30));
        Color border = Css.CssSkin.Color(panel, "border-color", Color.FromArgb(60, 255, 255, 255));
        bg = Color.FromArgb(Math.Clamp((int)(bg.A * t * opacity), 0, 255), bg);
        border = Color.FromArgb(Math.Clamp((int)(border.A * t * opacity), 0, 255), border);
        _shadows.DrawPanel(g, panelRect, radius, bg, border);

        // Заголовок: название текущего инструмента.
        const string titleCls = "paint-title";
        Color titleColor = Css.CssSkin.Color(titleCls, "color", Color.FromArgb(220, Sx.TextPrimary));
        titleColor = Color.FromArgb(Math.Clamp((int)(titleColor.A * t), 0, 255), titleColor);
        float titleSize = (float)Css.CssSkin.Number(titleCls, "font-size", Math.Max(9f, 12f * s));
        int titleWeight = Css.CssSkin.Int(titleCls, "font-weight", 700);
        using (var tb = new SolidBrush(titleColor))
            g.DrawString(ToolName(CurrentTool), UiFont(titleSize, titleWeight >= 600 ? FontStyle.Bold : FontStyle.Regular), tb,
                new RectangleF(panelRect.X + 14, panelRect.Y + 8 * s, panelRect.Width - 28, 22 * s), FmtLeft);

        for (int i = 0; i < _paintItems.Count; i++) DrawPaintItem(g, _paintItems[i], i, t, s);

        if (_drawMode && !panelRect.Contains(_cursorPos) && _drag != DragMode.Pan) DrawToolCursor(g);
    }

    private void DrawPaintItem(Graphics g, PaintItem it, int idx, float t, float s)
    {
        bool over = _paintHover == idx;
        string toolCls = Css.CssDom.PaintTool;
        float animSpeed = (float)Css.CssSkin.Number(toolCls, "animation-speed", 22.0);
        float h = _anim.Step((_paintKey, idx), over, _frameDt, Math.Max(1f, animSpeed));
        int a(int v) => Math.Clamp((int)(v * t), 0, 255);
        var progress = (over ? Css.CssState.Hover : Css.CssState.None);
        float opacity = Math.Clamp((float)Css.CssSkin.Number(toolCls, "opacity", 1.0), 0f, 1f);
        int A(Color c, int fallbackAlpha = 255)
        {
            int baseA = c.A == 255 && fallbackAlpha < 255 ? fallbackAlpha : c.A;
            return Math.Clamp((int)(baseA * t * opacity), 0, 255);
        }

        switch (it.Kind)
        {
            case PaintItemKind.Tool:
            {
                bool active = CurrentTool == (PaintTool)it.Index;
                var state = progress | (active ? Css.CssState.Checked : Css.CssState.None);
                float radius = (float)Css.CssSkin.Number(toolCls, "border-radius", it.R.Width * 0.28f, state);
                Color baseBg = active ? Sx.Accent : Color.FromArgb((int)(16 + 56 * h), 255, 255, 255);
                Color fill = Css.CssSkin.Color(toolCls, "background", baseBg, state);
                // Если тема не задала фон — сохраняем плавное проявление по h/t.
                bool themed = Css.CssSkin.Has(toolCls, "background", state);
                using (var br = new SolidBrush(themed ? Color.FromArgb(A(fill), fill) : Color.FromArgb(a(active ? 215 : (int)(16 + 56 * h)), fill)))
                    ModKit.FillRound(g, br, it.R, radius);
                Color iconColor = Css.CssSkin.Color(toolCls, "color", Color.FromArgb(240, 255, 255, 255), state);
                Color border = Css.CssSkin.Color(toolCls, "border-color", Color.Transparent, state);
                float bw = (float)Css.CssSkin.Number(toolCls, "border-width", 0.0, state);
                if (bw > 0 && border.A > 0)
                {
                    using var bp = new Pen(Color.FromArgb(A(border), border), bw);
                    ModKit.DrawRound(g, bp, it.R, radius);
                }
                UiIcons.Draw(g, ToolIcons[it.Index], it.R, Color.FromArgb(themed ? A(iconColor, 240) : a(240), iconColor));
                if (Css.CssSkin.Text(toolCls, "content", state) is { Length: > 0 } label)
                {
                    using var lb = new SolidBrush(Color.FromArgb(A(iconColor, 240), iconColor));
                    g.DrawString(label, UiFont(Math.Max(7f, it.R.Height * 0.35f)), lb, it.R, FmtCenter);
                }
                break;
            }

            case PaintItemKind.Swatch:
            {
                var palette = CurrentPalette();
                var c = palette[Math.Clamp(it.Index, 0, palette.Length - 1)];
                bool selected = c.ToArgb() == (PrimaryColor.ToArgb() | unchecked((int)0xFF000000));
                string swCls = "paint-swatch";
                var state = progress | (selected ? Css.CssState.Checked : Css.CssState.None);
                float grow = 1f + 0.12f * h;
                var rr = RectangleF.Inflate(it.R, it.R.Width * (grow - 1f) / 2f, it.R.Height * (grow - 1f) / 2f);
                float radius = (float)Css.CssSkin.Number(swCls, "border-radius", rr.Width * 0.28f, state);
                using (var br = new SolidBrush(Color.FromArgb(a(255), c))) ModKit.FillRound(g, br, rr, radius);
                Color borderColor = Css.CssSkin.Color(swCls, "border-color", Color.FromArgb(selected ? 255 : 70, 255, 255, 255), state);
                float borderW = (float)Css.CssSkin.Number(swCls, "border-width", selected ? 2.2f : 1f, state);
                using (var pen = new Pen(Color.FromArgb(a(selected ? 255 : 70), borderColor), borderW))
                    ModKit.DrawRound(g, pen, rr, radius);
                break;
            }

            case PaintItemKind.Secondary:
            case PaintItemKind.Primary:
            {
                string colCls = it.Kind == PaintItemKind.Primary ? "paint-color paint-color-primary" : "paint-color paint-color-secondary";
                var c = it.Kind == PaintItemKind.Primary ? PrimaryColor : SecondaryColor;
                float grow = 1f + 0.06f * h;
                var rr = RectangleF.Inflate(it.R, it.R.Width * (grow - 1f) / 2f, it.R.Height * (grow - 1f) / 2f);
                float radius = (float)Css.CssSkin.Number(colCls, "border-radius", rr.Width * 0.24f, progress);
                using (var br = new SolidBrush(Color.FromArgb(a(c.A), c.R, c.G, c.B))) ModKit.FillRound(g, br, rr, radius);
                Color borderColor = Css.CssSkin.Color(colCls, "border-color", Color.FromArgb(it.Kind == PaintItemKind.Primary ? 230 : 120, 255, 255, 255), progress);
                float borderW = (float)Css.CssSkin.Number(colCls, "border-width", 1.6f, progress);
                using (var pen = new Pen(Color.FromArgb(a(it.Kind == PaintItemKind.Primary ? 230 : 120), borderColor), borderW))
                    ModKit.DrawRound(g, pen, rr, radius);
                break;
            }

            case PaintItemKind.FillToggle:
            {
                const string toggleCls = "paint-toggle";
                bool on = _settings.DrawingFill;
                var state = progress | (on ? Css.CssState.Checked : Css.CssState.None);
                float radius = (float)Css.CssSkin.Number(toggleCls, "border-radius", it.R.Height * 0.3f, state);
                Color fill = Css.CssSkin.Color(toggleCls, "background", on ? Sx.Accent : Color.FromArgb((int)(16 + 56 * h), 255, 255, 255), state);
                bool themed = Css.CssSkin.Has(toggleCls, "background", state);
                using (var br = new SolidBrush(themed ? Color.FromArgb(A(fill), fill) : Color.FromArgb(a(on ? 215 : (int)(16 + 56 * h)), fill)))
                    ModKit.FillRound(g, br, it.R, radius);
                var iconRect = new RectangleF(it.R.X + 2, it.R.Y, it.R.Height, it.R.Height);
                Color toggleFg = Css.CssSkin.Color(toggleCls, "color", Color.FromArgb(240, 255, 255, 255), state);
                UiIcons.Draw(g, UiIcon.Fill, iconRect, Color.FromArgb(A(toggleFg, 240), toggleFg));
                using var tb = new SolidBrush(Color.FromArgb(A(toggleFg, 235), toggleFg));
                string defaultToggleText = on ? Lang.Tr("Заливка", "Filled") : Lang.Tr("Контур", "Outline");
                string toggleText = Css.CssSkin.Content(toggleCls, state) is { Length: > 0 } custom ? custom : defaultToggleText;
                g.DrawString(toggleText, UiFont((float)Css.CssSkin.Number(toggleCls, "font-size", Math.Max(8f, 11f * s))), tb,
                    new RectangleF(it.R.X + it.R.Height, it.R.Y, it.R.Width - it.R.Height - 2, it.R.Height), FmtLeft);
                break;
            }

            case PaintItemKind.Slider:
            {
                const string sliderCls = "paint-slider";
                float v = Math.Clamp((_settings.DrawingThickness - MinBrush) / (MaxBrush - MinBrush), 0f, 1f);
                float trackY = it.R.Y + it.R.Height * 0.68f;
                float x0 = it.R.X + 6, x1 = it.R.Right - 6;
                float trackW = (float)Css.CssSkin.Number(sliderCls, "border-width", 4.0);
                Color trackColor = Css.CssSkin.Color(sliderCls, "border-color", Color.FromArgb(70, 255, 255, 255), progress);
                using (var tr = new Pen(Color.FromArgb(a(70), trackColor), trackW) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(tr, x0, trackY, x1, trackY);
                float hx = x0 + (x1 - x0) * v;
                Color fillColor = Css.CssSkin.Color(sliderCls, "background", Color.FromArgb(230, Sx.Accent), progress);
                using (var fill = new Pen(Color.FromArgb(a(230), fillColor), trackW) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(fill, x0, trackY, hx, trackY);
                float hr = 8f + 2f * h;
                Color thumbColor = Css.CssSkin.Color("paint-slider paint-slider-thumb", "color", Color.FromArgb(255, 255, 255, 255), progress);
                using (var kb = new SolidBrush(Color.FromArgb(a(255), thumbColor))) g.FillEllipse(kb, hx - hr, trackY - hr, hr * 2, hr * 2);

                Color textColor = Css.CssSkin.Color(sliderCls, "color", Color.FromArgb(225, 255, 255, 255), progress);
                using var tb = new SolidBrush(Color.FromArgb(a(225), textColor));
                string caption = Css.CssSkin.Content(sliderCls, progress);
                if (caption.Length == 0) caption = Lang.Tr("Размер", "Size");
                if (caption.Contains("{value}", StringComparison.OrdinalIgnoreCase))
                    caption = caption.Replace("{value}", _settings.DrawingThickness.ToString("0", System.Globalization.CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);
                g.DrawString(caption + ": " + _settings.DrawingThickness.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " px",
                    UiFont((float)Css.CssSkin.Number(sliderCls, "font-size", Math.Max(8f, 11f * s))), tb,
                    new RectangleF(it.R.X, it.R.Y, it.R.Width, it.R.Height * 0.5f), FmtLeft);
                break;
            }

            default:
            {
                bool enabled = it.Kind switch { PaintItemKind.Undo => _undo.Count > 0, PaintItemKind.Redo => _redo.Count > 0, PaintItemKind.Clear => _settings.Strokes.Count > 0, _ => true };
                bool danger = it.Kind is PaintItemKind.Clear or PaintItemKind.Exit;
                string kindCls = it.Kind switch
                {
                    PaintItemKind.Undo => "paint-action paint-action-undo",
                    PaintItemKind.Redo => "paint-action paint-action-redo",
                    PaintItemKind.Clear => "paint-action paint-action-clear",
                    _ => "paint-action paint-action-exit"
                };
                var state = progress | (enabled ? Css.CssState.None : Css.CssState.Disabled);
                float alpha = enabled ? 1f : 0.35f;
                var baseC = danger ? Color.FromArgb(214, 70, 70) : Color.White;
                float radius = (float)Css.CssSkin.Number(kindCls, "border-radius", it.R.Height * 0.28f, state);
                Color fill = Css.CssSkin.Color(kindCls, "background", baseC, state);
                bool themed = Css.CssSkin.Has(kindCls, "background", state);
                int fallbackAlpha = (int)((16 + (danger ? 34 : 50) * h + (danger ? 20 : 0)) * alpha);
                using (var br = new SolidBrush(themed ? Color.FromArgb(A(fill), fill) : Color.FromArgb(a(fallbackAlpha), fill)))
                    ModKit.FillRound(g, br, it.R, radius);
                var icon = it.Kind switch { PaintItemKind.Undo => UiIcon.Undo, PaintItemKind.Redo => UiIcon.Redo, PaintItemKind.Clear => UiIcon.Trash, _ => UiIcon.Close };
                Color iconColor = Css.CssSkin.Color(kindCls, "color", Color.FromArgb(240, 255, 255, 255), state);
                UiIcons.Draw(g, icon, it.R, Color.FromArgb(themed ? A(iconColor, 240) : a((int)(240 * alpha)), iconColor));
                break;
            }
        }
    }

    /// Кольцо кисти/ластика под курсором — видно реальный размер инструмента с учётом зума.
    private void DrawToolCursor(Graphics g)
    {
        var tool = CurrentTool;
        float d;
        switch (tool)
        {
            case PaintTool.Pencil: d = Math.Max(2f, _settings.DrawingThickness * 0.6f) * _zoom; break;
            case PaintTool.Brush: d = Math.Max(2f, _settings.DrawingThickness) * _zoom; break;
            case PaintTool.Marker: d = Math.Max(2f, _settings.DrawingThickness * 3f) * _zoom; break;
            case PaintTool.Eraser: d = EraserRadiusWorld() * 2f * _zoom; break;
            default: return;
        }
        d = Math.Clamp(d, 4f, 400f);
        var r = new RectangleF(_cursorPos.X - d / 2f, _cursorPos.Y - d / 2f, d, d);
        using (var dark = new Pen(Color.FromArgb(150, 0, 0, 0), 3f)) g.DrawEllipse(dark, r);
        using (var light = new Pen(Color.FromArgb(230, 255, 255, 255), 1.4f)) g.DrawEllipse(light, r);
    }

    // ═══════════════════════════════════════════════════════════
    //  Мышь
    // ═══════════════════════════════════════════════════════════

    private PaintItem? PaintItemAt(Point p, out Rectangle panel)
    {
        panel = BuildPaintLayout(_anim.Peek(_paintKey));
        if (!panel.Contains(p)) return null;
        foreach (var it in _paintItems) if (it.R.Contains(p)) return it;
        return new PaintItem(Rectangle.Empty, PaintItemKind.Tool, -1);   // клик по фону панели: поглощаем
    }

    /// true — клик пришёлся на панель инструментов и обработан.
    private bool PaintPanelMouseDown(MouseEventArgs e)
    {
        if (!_drawMode) return false;
        var hit = PaintItemAt(e.Location, out _);
        if (hit == null) return false;

        var it = hit.Value;
        switch (it.Kind)
        {
            case PaintItemKind.Tool when it.Index >= 0:
                _settings.DrawingTool = it.Index;
                break;

            case PaintItemKind.Swatch:
            {
                var palette = CurrentPalette();
                var chosen = palette[Math.Clamp(it.Index, 0, palette.Length - 1)];
                if (e.Button == MouseButtons.Right) _settings.DrawingFillColorArgb = chosen.ToArgb();
                else _settings.DrawingColorArgb = chosen.ToArgb();
                break;
            }

            case PaintItemKind.Primary:
            case PaintItemKind.Secondary:
            {
                bool primary = it.Kind == PaintItemKind.Primary;
                using var d = new ModernColorDialog { Color = primary ? PrimaryColor : SecondaryColor };
                if (ShowModal(d) == DialogResult.OK)
                {
                    if (primary) _settings.DrawingColorArgb = d.Color.ToArgb();
                    else _settings.DrawingFillColorArgb = d.Color.ToArgb();
                }
                break;
            }

            case PaintItemKind.FillToggle: _settings.DrawingFill = !_settings.DrawingFill; break;
            case PaintItemKind.Slider:
                _drag = DragMode.PaintSlider;
                Capture = true;
                SetBrushFromSlider(it.R, e.X);
                break;
            case PaintItemKind.Undo: PaintUndo(); break;
            case PaintItemKind.Redo: PaintRedo(); break;
            case PaintItemKind.Clear: PaintClear(); break;
            case PaintItemKind.Exit: SetDrawMode(false); break;
        }

        ScheduleSave();
        KickAnimation();
        Invalidate();
        return true;
    }

    private void SetBrushFromSlider(Rectangle r, int mouseX)
    {
        float x0 = r.X + 6, x1 = r.Right - 6;
        float v = Math.Clamp((mouseX - x0) / Math.Max(1f, x1 - x0), 0f, 1f);
        _settings.DrawingThickness = MathF.Round(MinBrush + v * (MaxBrush - MinBrush));
        Invalidate();
    }

    private void UpdatePaintSlider(Point p)
    {
        foreach (var it in _paintItems)
            if (it.Kind == PaintItemKind.Slider) { SetBrushFromSlider(it.R, p.X); return; }
    }

    private void UpdatePaintHover(Point p)
    {
        int old = _paintHover;
        _paintHover = -1;
        if (_drawMode)
        {
            var panel = BuildPaintLayout(_anim.Peek(_paintKey));
            if (panel.Contains(p))
                for (int i = 0; i < _paintItems.Count; i++)
                    if (_paintItems[i].R.Contains(p)) { _paintHover = i; break; }
        }
        if (old != _paintHover) { KickAnimation(); Invalidate(); }
    }

    private bool OverPaintPanel(Point p) => _drawMode && BuildPaintLayout(_anim.Peek(_paintKey)).Contains(p);

    // ═══════════════════════════════════════════════════════════
    //  Рисование на холсте
    // ═══════════════════════════════════════════════════════════

    private StrokeData NewStroke(StrokeKind kind, PointF start, float thickness, Color color, bool secondary)
    {
        var fill = secondary ? PrimaryColor : SecondaryColor;
        return new StrokeData
        {
            Kind = kind,
            ColorArgb = color.ToArgb(),
            Thickness = thickness,
            Fill = _settings.DrawingFill && kind is StrokeKind.Rect or StrokeKind.RoundRect or StrokeKind.Ellipse,
            FillColorArgb = fill.ToArgb(),
            Points = new List<PointF> { start }
        };
    }

    private void PaintMouseDown(MouseEventArgs e)
    {
        var world = ToWorld(e.Location);
        _strokeSecondary = e.Button == MouseButtons.Right;
        var color = _strokeSecondary ? SecondaryColor : PrimaryColor;
        float size = Math.Max(1f, _settings.DrawingThickness);

        switch (CurrentTool)
        {
            case PaintTool.Pencil:
                _stroke = NewStroke(StrokeKind.Pen, world, Math.Max(1f, size * 0.6f), color, _strokeSecondary);
                _drag = DragMode.Draw;
                break;

            case PaintTool.Brush:
                _stroke = NewStroke(StrokeKind.Pen, world, size, color, _strokeSecondary);
                _drag = DragMode.Draw;
                break;

            case PaintTool.Marker:
            {
                // Маркер полупрозрачный: перекрытия внутри одного штриха не темнеют.
                var soft = Color.FromArgb(Math.Min((int)color.A, 105), color);
                _stroke = NewStroke(StrokeKind.Highlighter, world, size * 3f, soft, _strokeSecondary);
                _drag = DragMode.Draw;
                break;
            }

            case PaintTool.Line:
            case PaintTool.Arrow:
            case PaintTool.Rect:
            case PaintTool.RoundRect:
            case PaintTool.Ellipse:
            {
                var kind = CurrentTool switch
                {
                    PaintTool.Line => StrokeKind.Line,
                    PaintTool.Arrow => StrokeKind.Arrow,
                    PaintTool.Rect => StrokeKind.Rect,
                    PaintTool.RoundRect => StrokeKind.RoundRect,
                    _ => StrokeKind.Ellipse
                };
                _stroke = NewStroke(kind, world, size, color, _strokeSecondary);
                _stroke.Points.Add(world);
                _drag = DragMode.Draw;
                break;
            }

            case PaintTool.Eraser:
                PushHistory();
                _eraseChanged = false;
                _drag = DragMode.Erase;
                EraseAt(world);
                break;

            case PaintTool.Fill:
                FillAt(world, color);
                break;

            case PaintTool.Dropper:
                PickColorAt(world, _strokeSecondary);
                break;
        }

        if (_drag != DragMode.None) Capture = true;
        KickAnimation();
        Invalidate();
    }

    private void PaintMouseMove(Point p)
    {
        var world = ToWorld(p);
        if (_drag == DragMode.Erase) { EraseAt(world); return; }
        if (_drag != DragMode.Draw || _stroke == null) return;

        if (_stroke.Kind is StrokeKind.Pen or StrokeKind.Highlighter)
        {
            var last = _stroke.Points[^1];
            float dx = (world.X - last.X) * _zoom, dy = (world.Y - last.Y) * _zoom;
            if (dx * dx + dy * dy >= 2.25f) _stroke.Points.Add(world);   // не чаще, чем раз в ~1,5 пикселя экрана
        }
        else
        {
            _stroke.Points[1] = ConstrainShape(_stroke.Points[0], world);
        }
        Invalidate();
    }

    /// Shift: линия/стрелка — углы кратные 45°, фигуры — квадрат/круг.
    private PointF ConstrainShape(PointF start, PointF world)
    {
        if ((ModifierKeys & Keys.Shift) == 0) return world;
        float dx = world.X - start.X, dy = world.Y - start.Y;
        if (_stroke!.Kind is StrokeKind.Line or StrokeKind.Arrow)
        {
            float len = MathF.Sqrt(dx * dx + dy * dy);
            float ang = MathF.Round(MathF.Atan2(dy, dx) / (MathF.PI / 4f)) * (MathF.PI / 4f);
            return new PointF(start.X + MathF.Cos(ang) * len, start.Y + MathF.Sin(ang) * len);
        }
        float m = Math.Max(Math.Abs(dx), Math.Abs(dy));
        return new PointF(start.X + (dx < 0 ? -m : m), start.Y + (dy < 0 ? -m : m));
    }

    private void PaintMouseUp()
    {
        if (_drag == DragMode.Draw && _stroke != null)
        {
            bool keep = true;
            if (_stroke.Kind is not (StrokeKind.Pen or StrokeKind.Highlighter))
            {
                var a = Sp(_stroke.Points[0]); var b = Sp(_stroke.Points[1]);
                keep = Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) >= 3f;   // случайный клик не создаёт пустую фигуру
            }
            if (keep)
            {
                PushHistory();
                _settings.Strokes.Add(_stroke);
                ScheduleSave();
            }
            _stroke = null;
        }
        else if (_drag == DragMode.Erase)
        {
            if (_eraseChanged) ScheduleSave();
            else if (_undo.Count > 0) _undo.RemoveAt(_undo.Count - 1);   // ластик ничего не стёр — снимок не нужен
        }
    }

    // ═══════════════════════════════════════════════════════════
    //  Ластик (стирает частями), заливка, пипетка
    // ═══════════════════════════════════════════════════════════

    private float EraserRadiusWorld() => Math.Max(10f, _settings.DrawingThickness * 1.5f) / _zoom;

    private static float DistPointSegment(PointF p, PointF a, PointF b)
    {
        float vx = b.X - a.X, vy = b.Y - a.Y;
        float len2 = vx * vx + vy * vy;
        float t = len2 < 1e-6f ? 0f : Math.Clamp(((p.X - a.X) * vx + (p.Y - a.Y) * vy) / len2, 0f, 1f);
        float cx = a.X + t * vx - p.X, cy = a.Y + t * vy - p.Y;
        return MathF.Sqrt(cx * cx + cy * cy);
    }

    private static StrokeData CloneStroke(StrokeData s, List<PointF>? points = null) => new()
    {
        Kind = s.Kind,
        ColorArgb = s.ColorArgb,
        Thickness = s.Thickness,
        Fill = s.Fill,
        FillColorArgb = s.FillColorArgb,
        Points = points ?? new List<PointF>(s.Points)
    };

    /// Контур фигуры ломаной линией — для попадания ластиком/заливкой/пипеткой.
    private static List<PointF> Outline(StrokeData s)
    {
        var pts = s.Points;
        if (s.Kind is StrokeKind.Pen or StrokeKind.Highlighter) return pts;
        var a = pts[0]; var b = pts[^1];
        if (s.Kind is StrokeKind.Line or StrokeKind.Arrow) return new List<PointF> { a, b };

        float l = Math.Min(a.X, b.X), t = Math.Min(a.Y, b.Y), r = Math.Max(a.X, b.X), bt = Math.Max(a.Y, b.Y);
        if (s.Kind == StrokeKind.Ellipse)
        {
            var list = new List<PointF>(41);
            float cx = (l + r) / 2f, cy = (t + bt) / 2f, rx = (r - l) / 2f, ry = (bt - t) / 2f;
            for (int i = 0; i <= 40; i++)
            {
                float ang = i * (MathF.PI * 2f / 40f);
                list.Add(new PointF(cx + MathF.Cos(ang) * rx, cy + MathF.Sin(ang) * ry));
            }
            return list;
        }
        return new List<PointF> { new(l, t), new(r, t), new(r, bt), new(l, bt), new(l, t) };
    }

    private static bool PolygonContains(List<PointF> poly, PointF p)
    {
        bool inside = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            if (((poly[i].Y > p.Y) != (poly[j].Y > p.Y)) &&
                (p.X < (poly[j].X - poly[i].X) * (p.Y - poly[i].Y) / (poly[j].Y - poly[i].Y + 1e-9f) + poly[i].X))
                inside = !inside;
        }
        return inside;
    }

    private void EraseAt(PointF world)
    {
        float r = EraserRadiusWorld();
        var list = _settings.Strokes;
        bool changed = false;

        for (int i = list.Count - 1; i >= 0; i--)
        {
            var s = list[i];
            float reach = r + s.Thickness;
            if (!RectangleF.Inflate(s.GetBounds(), reach, reach).Contains(world)) continue;

            if (s.Kind is StrokeKind.Pen or StrokeKind.Highlighter)
            {
                var fragments = SplitStroke(s, world, r + s.Thickness * 0.5f);
                if (fragments == null) continue;
                list.RemoveAt(i);
                list.InsertRange(i, fragments);
                changed = true;
            }
            else if (ShapeHit(s, world, r))
            {
                list.RemoveAt(i);
                changed = true;
            }
        }

        if (changed) { _eraseChanged = true; Invalidate(); }
    }

    /// Режет штрих на куски там, где прошёл ластик. null — штрих не задет.
    private static List<StrokeData>? SplitStroke(StrokeData s, PointF c, float rad)
    {
        var pts = s.Points;
        int n = pts.Count;
        if (n == 1) return MathF.Sqrt((pts[0].X - c.X) * (pts[0].X - c.X) + (pts[0].Y - c.Y) * (pts[0].Y - c.Y)) <= rad ? new List<StrokeData>() : null;

        var erased = new bool[n - 1];
        bool any = false;
        for (int i = 0; i < n - 1; i++)
        {
            erased[i] = DistPointSegment(c, pts[i], pts[i + 1]) <= rad;
            any |= erased[i];
        }
        if (!any) return null;

        var result = new List<StrokeData>();
        List<PointF>? cur = null;
        for (int i = 0; i < n - 1; i++)
        {
            if (!erased[i])
            {
                if (cur == null) { cur = new List<PointF> { pts[i] }; }
                cur.Add(pts[i + 1]);
            }
            else if (cur != null) { Flush(cur); cur = null; }
        }
        if (cur != null) Flush(cur);
        return result;

        void Flush(List<PointF> piece)
        {
            if (piece.Count < 2) return;
            var frag = CloneStroke(s, piece);
            frag.Fill = false;
            result.Add(frag);
        }
    }

    private static bool ShapeHit(StrokeData s, PointF c, float r)
    {
        var o = Outline(s);
        float reach = r + s.Thickness * 0.5f;
        for (int i = 0; i < o.Count - 1; i++)
            if (DistPointSegment(c, o[i], o[i + 1]) <= reach) return true;
        return s.Fill && s.Kind is StrokeKind.Rect or StrokeKind.RoundRect or StrokeKind.Ellipse && PolygonContains(o, c);
    }

    private void FillAt(PointF world, Color color)
    {
        var list = _settings.Strokes;
        for (int i = list.Count - 1; i >= 0; i--)
        {
            var s = list[i];
            var o = Outline(s);
            bool closedShape = s.Kind is StrokeKind.Rect or StrokeKind.RoundRect or StrokeKind.Ellipse;
            bool closedFree = s.Kind == StrokeKind.Pen && s.Points.Count >= 8 && IsNearlyClosed(s);
            if (!closedShape && !closedFree) continue;
            if (!PolygonContains(o, world)) continue;

            PushHistory();
            var filled = CloneStroke(s);
            filled.Fill = true;
            filled.FillColorArgb = color.ToArgb();
            list[i] = filled;
            ScheduleSave();
            return;
        }
    }

    private bool IsNearlyClosed(StrokeData s)
    {
        var a = s.Points[0]; var b = s.Points[^1];
        float d = MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
        return d <= Math.Max(14f / _zoom, s.Thickness * 3f);
    }

    private void PickColorAt(PointF world, bool secondary)
    {
        float r = Math.Max(8f / _zoom, 3f);

        // Порядок — как у отрисовки, сверху вниз: плашки окон и интерфейс, окна, виджеты, файлы, зоны, штрихи.
        Color? picked = PickFromUi(world) ?? PickFromWindows(world) ?? PickFromWidgets(world)
                      ?? PickFromFiles(world) ?? PickFromZones(world) ?? PickFromStrokes(world, r);
        if (picked == null) return;

        // Прозрачность маркера не переносим — иначе новая линия получится почти невидимой.
        var c = Color.FromArgb(255, picked.Value);
        if (secondary) _settings.DrawingFillColorArgb = c.ToArgb(); else _settings.DrawingColorArgb = c.ToArgb();
        ScheduleSave();
        Invalidate();
    }

    // ── источники цвета для пипетки ──

    private Color? PickFromUi(PointF world)
    {
        // Панель рисования и её элементы рисуются ПОВЕРХ всего — их цвет тоже можно взять.
        var screen = new Point((int)MathF.Round(world.X * _zoom + _pan.X), (int)MathF.Round(world.Y * _zoom + _pan.Y));
        if (!_drawMode || !OverPaintPanel(screen)) return null;
        foreach (var it in _paintItems)
        {
            if (!it.R.Contains(screen)) continue;
            return it.Kind switch
            {
                PaintItemKind.Swatch => (Color?)CurrentPalette()[Math.Clamp(it.Index, 0, CurrentPalette().Length - 1)],
                PaintItemKind.Primary => PrimaryColor,
                PaintItemKind.Secondary => SecondaryColor,
                _ => Css.CssSkin.Color(Css.CssDom.PaintPanel, "background", Color.FromArgb(238, 24, 24, 30))
            };
        }
        return Css.CssSkin.Color(Css.CssDom.PaintPanel, "background", Color.FromArgb(238, 24, 24, 30));
    }

    private Color? PickFromWindows(PointF world)
    {
        if (_wm == null) return null;
        var screen = new Point((int)MathF.Round(world.X * _zoom + _pan.X), (int)MathF.Round(world.Y * _zoom + _pan.Y));
        var (entry, part) = HitWindow(screen);
        if (entry == null) return null;
        var c = ChromeOf(entry);

        // Цвет реальных кнопок/плашки, а не «усреднённый» — тот же, что видно на экране.
        return part switch
        {
            EntryPart.Close => Css.CssSkin.Color(Css.CssDom.WindowButton + " " + Css.CssDom.WindowButtonClose, "background", Color.FromArgb(214, 70, 70)),
            EntryPart.Pin => entry.IsPinned ? Css.CssSkin.Color(Css.CssDom.WindowButtonPin, "background", Sx.Accent) : Css.CssSkin.Color(Css.CssDom.WindowButtonPin, "background", Color.FromArgb(58, 58, 66)),
            EntryPart.Open => Css.CssSkin.Color(Css.CssDom.WindowButtonOpen, "background", Color.FromArgb(58, 58, 66)),
            EntryPart.Plate => Css.CssSkin.Color(Css.CssDom.Window + " " + Css.CssDom.WindowTitlebar, "background", Color.FromArgb(34, 34, 40)),
            _ => Css.CssSkin.Color(Css.CssDom.Window + " " + Css.CssDom.WindowFrame, "border-color", Color.FromArgb(50, 50, 58))
        };
    }

    private Color? PickFromWidgets(PointF world)
    {
        for (int i = _settings.Widgets.Count - 1; i >= 0; i--)
        {
            var w = _settings.Widgets[i];
            if (new RectangleF(w.X, w.Y, w.W, w.H).Contains(world)) return Color.FromArgb(w.BgColorArgb);
        }
        return null;
    }

    private Color? PickFromFiles(PointF world)
    {
        if (_settings.DroppedFiles.Any(f => new RectangleF(f.X, f.Y, 64, 64).Contains(world))) return Color.White;
        return null;
    }

    private Color? PickFromZones(PointF world)
    {
        for (int i = _settings.Zones.Count - 1; i >= 0; i--)
        {
            var z = _settings.Zones[i];
            if (new RectangleF(z.X, z.Y, z.W, z.H).Contains(world)) return Color.FromArgb(z.ColorArgb);
        }
        return null;
    }

    private Color? PickFromStrokes(PointF world, float r)
    {
        var list = _settings.Strokes;
        for (int i = list.Count - 1; i >= 0; i--)
        {
            var s = list[i];
            var o = Outline(s);
            for (int k = 0; k < o.Count - 1; k++)
                if (DistPointSegment(world, o[k], o[k + 1]) <= r + s.Thickness * 0.5f) return Color.FromArgb(s.ColorArgb);
            if (s.Fill && PolygonContains(o, world)) return Color.FromArgb(s.FillColorArgb);
            if (o.Count == 1 && DistPointSegment(world, o[0], o[0]) <= r + s.Thickness) return Color.FromArgb(s.ColorArgb);
        }
        return null;
    }

    // ═══════════════════════════════════════════════════════════
    //  Клавиатура
    // ═══════════════════════════════════════════════════════════

    /// true — клавиша обработана режимом рисования.
    private bool PaintKeyDown(KeyEventArgs e)
    {
        if (!_drawMode) return false;

        if (e.Control && e.KeyCode == Keys.Z && !e.Shift) { PaintUndo(); return true; }
        if (e.Control && (e.KeyCode == Keys.Y || (e.KeyCode == Keys.Z && e.Shift))) { PaintRedo(); return true; }
        if (e.Control || e.Alt) return false;

        PaintTool? tool = e.KeyCode switch
        {
            Keys.P => PaintTool.Pencil, Keys.B => PaintTool.Brush, Keys.M => PaintTool.Marker, Keys.E => PaintTool.Eraser,
            Keys.L => PaintTool.Line, Keys.A => PaintTool.Arrow, Keys.R => PaintTool.Rect, Keys.Q => PaintTool.RoundRect,
            Keys.O => PaintTool.Ellipse, Keys.F => PaintTool.Fill, Keys.I => PaintTool.Dropper, _ => null
        };
        if (tool != null) { _settings.DrawingTool = (int)tool.Value; ScheduleSave(); Invalidate(); return true; }

        if (e.KeyCode == Keys.OemCloseBrackets) { _settings.DrawingThickness = Math.Min(MaxBrush, _settings.DrawingThickness + 1); Invalidate(); return true; }
        if (e.KeyCode == Keys.OemOpenBrackets) { _settings.DrawingThickness = Math.Max(MinBrush, _settings.DrawingThickness - 1); Invalidate(); return true; }
        return false;
    }
}
