using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace EndlessDesktop;

/// Набор готовых инструментов для модов: кэш шрифтов, скруглённые панели, круговые индикаторы.
/// Всё рисуется на UI-потоке, поэтому внутренние кэши не требуют блокировок.
public static class ModKit
{
    private static readonly Dictionary<(string, int, FontStyle), Font> Fonts = new();
    private static List<Font> _retired = new();

    public static readonly StringFormat Center = new()
    {
        Alignment = StringAlignment.Center,
        LineAlignment = StringAlignment.Center,
        FormatFlags = StringFormatFlags.NoWrap,
        Trimming = StringTrimming.EllipsisCharacter
    };

    public static readonly StringFormat Near = new()
    {
        Alignment = StringAlignment.Near,
        LineAlignment = StringAlignment.Center,
        FormatFlags = StringFormatFlags.NoWrap,
        Trimming = StringTrimming.EllipsisCharacter
    };

    /// Короткий перевод для текстов мода: русский/украинский → ru, остальное → en.
    public static string T(string ru, string en) => Lang.Tr(ru, en);

    // ───────────────────────── шрифты ─────────────────────────

    /// Шрифт из кэша. Возвращённый шрифт нельзя освобождать (Dispose) — им владеет кэш.
    public static Font Font(string? name, float px, FontStyle style = FontStyle.Regular)
    {
        int size = Math.Max(1, (int)Math.Round(px));
        var key = (name ?? "Segoe UI", size, style);
        if (Fonts.TryGetValue(key, out var cached)) return cached;

        Font f;
        try { f = new Font(key.Item1, size, style, GraphicsUnit.Pixel); }
        catch { f = new Font("Segoe UI", size, style, GraphicsUnit.Pixel); }

        if (Fonts.Count > 160)
        {
            // Освобождаем только прошлую «партию»: шрифт, полученный в этом кадре, остаётся живым.
            foreach (var old in _retired) old.Dispose();
            _retired = new List<Font>(Fonts.Values);
            Fonts.Clear();
        }
        Fonts[key] = f;
        return f;
    }

    // ───────────────────────── формы ─────────────────────────

    /// Скруглённый прямоугольник. Путь нужно освободить (Dispose).
    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
        if (d < 1f) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void FillRound(Graphics g, Brush brush, RectangleF r, float radius)
    {
        using var p = Round(r, radius);
        g.FillPath(brush, p);
    }

    public static void DrawRound(Graphics g, Pen pen, RectangleF r, float radius)
    {
        using var p = Round(r, radius);
        g.DrawPath(pen, p);
    }

    // ───────────────────────── виджеты ─────────────────────────

    /// Радиус скругления виджетов: токен темы .widget / --widget-radius важнее настройки JSON.
    public static float Radius(float zoom)
    {
        string cls = Css.CssDom.Widget;
        double themed = Css.CssSkin.Number(cls, "border-radius", double.NaN);
        if (!double.IsNaN(themed)) return (float)Math.Max(0, themed);
        return Math.Max(2f, CanvasSettings.Current.WidgetCornerRadius * zoom);
    }

    /// Цвет с учётом общей прозрачности виджетов из настроек.
    public static Color Faded(Color c)
    {
        int a = c.A * Math.Clamp(CanvasSettings.Current.WidgetOpacity, 0, 255) / 255;
        return Color.FromArgb(Math.Clamp(a, 0, 255), c);
    }

    /// Стандартная подложка виджета: скруглённая заливка и тонкая рамка.
    public static void DrawPanel(Graphics g, Rectangle r, WidgetData w, float zoom)
    {
        if (w.BgColor.A == 0 || r.Width < 2 || r.Height < 2) return;
        var smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        string cls = Css.CssDom.Widget + " " + Css.CssDom.WidgetBody;
        using var path = Round(r, Radius(zoom));
        Color fill = Css.CssSkin.Color(cls, "background", w.BgColor);
        using var brush = new SolidBrush(Faded(fill));
        g.FillPath(brush, path);

        bool dark = CanvasSettings.Current.Theme != AppTheme.Light;
        Color defaultBorder = Color.FromArgb(50, dark ? 255 : 0, dark ? 255 : 0, dark ? 255 : 0);
        Color borderColor = Css.CssSkin.Color(cls, "border-color", defaultBorder);
        if (borderColor.A > 0)
        {
            using var border = new Pen(borderColor, 1f);
            g.DrawPath(border, path);
        }
        g.SmoothingMode = smoothing;
    }

    /// Круговой индикатор 0..100 с подписью в центре.
    public static void Gauge(Graphics g, Rectangle area, float value, string text, Font font, Brush textBrush, Color accent)
    {
        if (area.Width <= 4 || area.Height <= 4) return;
        value = Math.Clamp(value, 0f, 100f);
        int size = Math.Min(area.Width, area.Height);
        var rect = new Rectangle(area.X + (area.Width - size) / 2, area.Y + (area.Height - size) / 2, size, size);
        string cls = "gauge";
        float thickness = Math.Max(2f, (float)Css.CssSkin.Number(cls, "border-width", size * 0.1));
        var inner = new RectangleF(rect.X + thickness / 2, rect.Y + thickness / 2, rect.Width - thickness, rect.Height - thickness);
        if (inner.Width <= 1) return;

        Color track = Css.CssSkin.Color(cls, "background", Color.FromArgb(40, 255, 255, 255));
        using (var bg = new Pen(track, thickness)) g.DrawEllipse(bg, inner);
        float sweep = Math.Min(value * 3.6f, 359.9f);
        if (sweep > 0.5f)
        {
            Color fill = Css.CssSkin.Color(cls, "color", accent);
            using var fg = new Pen(fill, thickness) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(fg, inner, -90, sweep);
        }
        g.DrawString(text, font, textBrush, rect, Center);
    }

    /// Открывает стандартное окно настроек виджета (цвета, шрифт, формат) и переносит результат в виджет.
    public static void EditWithForm(WidgetData data, IWin32Window owner)
    {
        using var form = new WidgetEditForm(data);
        if (form.ShowDialog(owner) != DialogResult.OK) return;

        var r = form.ResultWidget;
        data.BgColorArgb = r.BgColorArgb;
        data.TextColorArgb = r.TextColorArgb;
        data.AccentColorArgb = r.AccentColorArgb;
        data.FontName = r.FontName;
        data.FontSize = r.FontSize;
        data.FontBold = r.FontBold;
        data.ShowCpu = r.ShowCpu;
        data.ShowRam = r.ShowRam;
        data.ShowShadow = r.ShowShadow;
        data.ShowTime = r.ShowTime;
        data.ShowDate = r.ShowDate;
        data.ShowDayOfWeek = r.ShowDayOfWeek;
        data.TimeFormat = r.TimeFormat;
        data.DateFormat = r.DateFormat;
    }
}
