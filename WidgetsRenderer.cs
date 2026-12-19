using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace EndlessDesktop;

/// Встроенные виджеты: Clock / Weather / System. Полностью автономен.
public static class WidgetsRenderer
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };
    private static readonly GraphicsPath Path = new();
    private static readonly SolidBrush BgBrush = new(Color.Black);
    private static readonly SolidBrush TextBrush = new(Color.White);
    private static readonly Pen BorderPen = new(Color.Black, 1f);

    private static readonly StringFormat Center = new()
    { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };

    private static string _temp = "…", _desc = "";
    private static DateTime _lastUpdate = DateTime.MinValue;
    private static int _busy;

    public static double Latitude = 55.7558, Longitude = 37.6173;
    public static bool Fahrenheit;
    public static int CornerRadius = 12;

    // ── локальный кэш шрифтов ─────────────────────────────────
    private static readonly Dictionary<(string, int, FontStyle), Font> Fonts = new();
    private static List<Font> _retiredFonts = new();
    private static Font Font(string name, float px, FontStyle style)
    {
        int size = Math.Max(1, (int)Math.Round(px));
        var key = (name ?? "Segoe UI", size, style);
        if (Fonts.TryGetValue(key, out var f)) return f;
        try { f = new Font(key.Item1, size, style, GraphicsUnit.Pixel); }
        catch { f = new Font("Segoe UI", size, style, GraphicsUnit.Pixel); }
        if (Fonts.Count > 160)
        {
            // БАГ: раньше все шрифты уничтожались сразу, хотя вызывающий код мог держать только что полученный
            // шрифт (DrawWeather берёт big, затем small). При зуме размеры меняются каждый кадр, кэш быстро
            // переполнялся — DrawString получал освобождённый шрифт, бросал исключение в OnPaint, и холст
            // превращался в красный крест. Теперь удаляем шрифты предыдущей партии, а текущую откладываем.
            foreach (var old in _retiredFonts) old.Dispose();
            _retiredFonts = new List<Font>(Fonts.Values);
            Fonts.Clear();
        }
        Fonts[key] = f;
        return f;
    }

    public static void Configure(double lat, double lon, bool fahrenheit, int radius)
    {
        bool changed = Math.Abs(Latitude - lat) > 0.0001 || Math.Abs(Longitude - lon) > 0.0001 || Fahrenheit != fahrenheit;
        Latitude = Math.Clamp(lat, -90, 90);
        Longitude = Math.Clamp(lon, -180, 180);
        Fahrenheit = fahrenheit;
        CornerRadius = Math.Clamp(radius, 0, 40);
        if (changed) { _lastUpdate = DateTime.MinValue; _ = UpdateWeatherAsync(); }
    }

    public static async Task UpdateWeatherAsync()
    {
        if ((DateTime.Now - _lastUpdate).TotalMinutes < 15) return;
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        _lastUpdate = DateTime.Now;
        try
        {
            string url = string.Create(CultureInfo.InvariantCulture,
                $"https://api.open-meteo.com/v1/forecast?latitude={Latitude:F4}&longitude={Longitude:F4}&current_weather=true&temperature_unit={(Fahrenheit ? "fahrenheit" : "celsius")}");
            string json = await Http.GetStringAsync(url);
            using var doc = JsonDocument.Parse(json);
            var cur = doc.RootElement.GetProperty("current_weather");
            _temp = cur.GetProperty("temperature").GetDouble().ToString("F0", CultureInfo.InvariantCulture) + (Fahrenheit ? "°F" : "°C");
            _desc = Describe(cur.GetProperty("weathercode").GetInt32());
        }
        catch
        {
            _desc = Lang.Get("WeatherNoNetwork");
            _lastUpdate = DateTime.Now.AddMinutes(-10);
        }
        finally { Interlocked.Exchange(ref _busy, 0); }
    }

    private static string Describe(int code) => code switch
    {
        0 => Lang.Get("WeatherClear"),
        1 or 2 => Lang.Get("WeatherCloudy"),
        3 => Lang.Get("WeatherOvercast"),
        45 or 48 => Lang.Get("WeatherFog"),
        >= 51 and <= 67 => Lang.Get("WeatherRain"),
        >= 71 and <= 77 => Lang.Get("WeatherSnow"),
        80 or 81 or 82 => Lang.Get("WeatherRain"),
        85 or 86 => Lang.Get("WeatherSnow"),
        >= 95 => Lang.Get("WeatherThunder"),
        _ => Lang.Get("WeatherOvercast")
    };

    public static void DrawWidget(Graphics g, WidgetData w, float zoom, PointF pan, int opacity, bool dark)
    {
        var r = new Rectangle((int)(w.X * zoom + pan.X), (int)(w.Y * zoom + pan.Y),
                              Math.Max(1, (int)(w.W * zoom)), Math.Max(1, (int)(w.H * zoom)));
        if (r.Width < 8 || r.Height < 8) return;

        float mul = Math.Clamp(opacity / 255f, 0f, 1f);
        // Классы виджета: тема может задать радиус, фон и рамку независимо от JSON-настроек.
        string cls = Css.CssDom.Widget + " " + Css.CssDom.WidgetBody;
        int radius = Css.CssSkin.Int(cls, "border-radius", Math.Max(1, (int)(CornerRadius * zoom)));

        RoundInto(Path, r, radius);
        if (w.BgColor.A > 0)
        {
            Color bg = Css.CssSkin.Color(cls, "background", w.BgColor);
            BgBrush.Color = Color.FromArgb((int)(bg.A * mul), bg);
            g.FillPath(BgBrush, Path);
            var border = dark ? Color.FromArgb(50, 255, 255, 255) : Color.FromArgb(50, 0, 0, 0);
            border = Css.CssSkin.Color(cls, "border-color", border);
            BorderPen.Color = Color.FromArgb((int)(border.A * mul), border);
            g.DrawPath(BorderPen, Path);
        }
        TextBrush.Color = Color.FromArgb((int)(w.TextColor.A * mul), w.TextColor);

        switch (w.Type)
        {
            case "Clock": DrawClock(g, w, r, zoom); break;
            case "Weather": DrawWeather(g, w, r, zoom); break;
            case "System": DrawSystem(g, w, r, zoom); break;
        }
    }

    private static void RoundInto(GraphicsPath p, Rectangle r, int radius)
    {
        p.Reset();
        int d = Math.Max(0, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
        if (d <= 0) { p.AddRectangle(r); return; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
    }

    private static void DrawClock(Graphics g, WidgetData w, Rectangle r, float zoom)
    {
        var style = w.FontBold ? FontStyle.Bold : FontStyle.Regular;
        if (w.ShowTime)
        {
            string time = DateTime.Now.ToString(w.TimeFormat, CultureInfo.CurrentCulture);
            var box = new RectangleF(r.X + 4, r.Y, r.Width - 8, r.Height * 0.6f);
            float px = Math.Max(6f, w.FontSize * zoom * 2f);
            var font = Font(w.FontName, px, style);
            var size = g.MeasureString(time, font);
            if (size.Width > box.Width && size.Width > 0)
                font = Font(w.FontName, Math.Max(6f, px * (box.Width / size.Width)), style);
            g.DrawString(time, font, TextBrush, box, Center);
        }

        string date = w.ShowDate ? DateTime.Now.ToString(w.DateFormat, CultureInfo.CurrentCulture) : "";
        string day = w.ShowDayOfWeek ? CultureInfo.CurrentCulture.DateTimeFormat.GetDayName(DateTime.Now.DayOfWeek) : "";
        string sub = w.ShowDate && w.ShowDayOfWeek ? $"{day}, {date}" : (w.ShowDate ? date : day);
        if (sub.Length == 0) return;

        var small = Font(w.FontName, Math.Max(6f, w.FontSize * zoom), FontStyle.Regular);
        g.DrawString(sub, small, TextBrush, new RectangleF(r.X + 4, r.Y + r.Height * 0.6f, r.Width - 8, r.Height * 0.4f), Center);
    }

    private static void DrawWeather(Graphics g, WidgetData w, Rectangle r, float zoom)
    {
        var big = Font(w.FontName, Math.Max(6f, w.FontSize * zoom * 2f), w.FontBold ? FontStyle.Bold : FontStyle.Regular);
        var small = Font(w.FontName, Math.Max(6f, w.FontSize * zoom), FontStyle.Regular);
        g.DrawString(_temp, big, TextBrush, new RectangleF(r.X, r.Y, r.Width, r.Height * 0.6f), Center);
        g.DrawString(string.IsNullOrEmpty(_desc) ? Lang.Get("WeatherLoading") : _desc, small, TextBrush,
            new RectangleF(r.X + 4, r.Y + r.Height * 0.6f, r.Width - 8, r.Height * 0.4f), Center);
    }

    private static void DrawSystem(Graphics g, WidgetData w, Rectangle r, float zoom)
    {
        int pad = Math.Max(6, (int)(14 * zoom));
        var font = Font("Segoe UI", Math.Max(6f, w.FontSize * zoom), FontStyle.Bold);
        int halfW = r.Width / 2, halfH = r.Height / 2;

        if (w.ShowCpu)
            Gauge(g, r.X + pad, r.Y + pad, halfW - pad * 2, halfH - pad * 2,
                HardwareMonitor.CpuUsage, $"CPU\n{Temp(HardwareMonitor.CpuTemp)}", font, w.AccentColor);

        Gauge(g, r.X + halfW, r.Y + pad, halfW - pad * 2, halfH - pad * 2,
            HardwareMonitor.GpuUsage, $"GPU\n{Temp(HardwareMonitor.GpuTemp)}", font, Color.LimeGreen);

        if (w.ShowRam)
            g.DrawString($"RAM  {HardwareMonitor.RamUsagePercent:F0}%\n{HardwareMonitor.RamAvailableMb:F0} MB free",
                font, TextBrush, new RectangleF(r.X, r.Y + halfH, r.Width, halfH), Center);
    }

    /// Нет датчика (или программа запущена без прав администратора) — показываем «—», а не «0°C».
    private static string Temp(float t) => t > 0 ? t.ToString("F0", CultureInfo.InvariantCulture) + "°C" : "—";

    private static void Gauge(Graphics g, int x, int y, int w, int h, float value, string text, Font font, Color accent)
    {
        if (w <= 4 || h <= 4) return;
        value = Math.Clamp(value, 0, 100);
        int size = Math.Min(w, h);
        var rect = new Rectangle(x + (w - size) / 2, y + (h - size) / 2, size, size);
        float thickness = Math.Max(2f, size * 0.1f);
        var inner = new RectangleF(rect.X + thickness / 2, rect.Y + thickness / 2, rect.Width - thickness, rect.Height - thickness);
        if (inner.Width <= 1) return;

        using (var bg = new Pen(Color.FromArgb(40, 255, 255, 255), thickness)) g.DrawEllipse(bg, inner);
        float sweep = Math.Min(value * 3.6f, 359.9f);
        if (sweep > 0.5f)
        {
            using var fg = new Pen(accent, thickness) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(fg, inner, -90, sweep);
        }
        g.DrawString(text, font, TextBrush, rect, Center);
    }
}