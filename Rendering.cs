using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace EndlessDesktop;

public static class DrawHelper
{
    public static GraphicsPath RoundRect(Rectangle r, int radius) { var p = new GraphicsPath(); BuildRoundRect(p, r, radius); return p; }
    public static void RoundRectInto(GraphicsPath p, Rectangle r, int radius) { p.Reset(); BuildRoundRect(p, r, radius); }
    private static void BuildRoundRect(GraphicsPath p, Rectangle r, int radius)
    {
        if (radius <= 0) { p.AddRectangle(r); return; }
        int d = radius * 2; if (r.Width < d || r.Height < d) { p.AddRectangle(r); return; }
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure();
    }
}

public interface ICanvasRenderer
{
    void DrawRoundedRectangle(Graphics g, Brush brush, Rectangle rect, int radius);
    void DrawCloseButton(Graphics g, Brush brush, Pen pen, Rectangle titleBar, int zoom);
    void DrawResizeCorner(Graphics g, Pen pen, Rectangle windowRect, float zoom);
}

public static class ChromeMetrics
{
    public static int CloseButtonSize(int titleBarHeight) => Math.Max(4, Math.Min(titleBarHeight - 4, (int)(titleBarHeight * 0.6f)));
    public static int ResizeCornerSize(int windowHeight, float zoom) => Math.Max(6, Math.Min(windowHeight - 2, (int)(20 * zoom)));
}

internal static class NineSlice
{
    public static void Draw(Graphics g, Bitmap tile, Rectangle dest, int corner, int margin)
    {
        if (tile == null || tile.Width < 4 || tile.Height < 4) return;
        int x0 = dest.X - margin, y0 = dest.Y - margin;
        int x3 = dest.Right + margin, y3 = dest.Bottom + margin;
        if (corner <= 0 || margin < 0) { g.DrawImage(tile, x0, y0, x3 - x0, y3 - y0); return; }
        int x1 = x0 + corner, x2 = x3 - corner, y1 = y0 + corner, y2 = y3 - corner;
        if (x2 <= x1 || y2 <= y1) { g.DrawImage(tile, x0, y0, x3 - x0, y3 - y0); return; }
        int c = Math.Min(corner, Math.Min(tile.Width, tile.Height) / 2);
        int core = tile.Width - 2 * c;
        int coreH = tile.Height - 2 * c;
        if (core < 1 || coreH < 1) { g.DrawImage(tile, x0, y0, x3 - x0, y3 - y0); return; }
        var oldInterp = g.InterpolationMode; var oldPixel = g.PixelOffsetMode;
        g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(tile, new Rectangle(x0, y0, c, c), new Rectangle(0, 0, c, c), GraphicsUnit.Pixel);
        g.DrawImage(tile, new Rectangle(x2, y0, c, c), new Rectangle(tile.Width - c, 0, c, c), GraphicsUnit.Pixel);
        g.DrawImage(tile, new Rectangle(x0, y2, c, c), new Rectangle(0, tile.Height - c, c, c), GraphicsUnit.Pixel);
        g.DrawImage(tile, new Rectangle(x2, y2, c, c), new Rectangle(tile.Width - c, tile.Height - c, c, c), GraphicsUnit.Pixel);
        g.DrawImage(tile, new Rectangle(x1, y0, x2 - x1, c), new Rectangle(c, 0, core, c), GraphicsUnit.Pixel);
        g.DrawImage(tile, new Rectangle(x1, y2, x2 - x1, c), new Rectangle(c, tile.Height - c, core, c), GraphicsUnit.Pixel);
        g.DrawImage(tile, new Rectangle(x0, y1, c, y2 - y1), new Rectangle(0, c, c, coreH), GraphicsUnit.Pixel);
        g.DrawImage(tile, new Rectangle(x2, y1, c, y2 - y1), new Rectangle(tile.Width - c, c, c, coreH), GraphicsUnit.Pixel);
        g.DrawImage(tile, new Rectangle(x1, y1, x2 - x1, y2 - y1), new Rectangle(c, c, core, coreH), GraphicsUnit.Pixel);
        g.InterpolationMode = oldInterp; g.PixelOffsetMode = oldPixel;
    }
    public static Bitmap BuildRoundedTile(int radius, Color color)
    {
        int side = 2 * radius + 2;
        var tile = new Bitmap(side, side, PixelFormat.Format32bppPArgb);
        using var gb = Graphics.FromImage(tile);
        gb.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = DrawHelper.RoundRect(new Rectangle(0, 0, side, side), radius);
        using var b = new SolidBrush(color);
        gb.FillPath(b, path);
        return tile;
    }
}

public class GdiRenderer : ICanvasRenderer
{
    public void DrawRoundedRectangle(Graphics g, Brush brush, Rectangle rect, int radius)
    {
        if (radius <= 0) { g.FillRectangle(brush, rect); return; }
        int d = radius * 2;
        if (rect.Width < d || rect.Height < d) { g.FillRectangle(brush, rect); return; }
        g.FillRectangle(brush, rect.X + radius, rect.Y, rect.Width - d, rect.Height);
        g.FillRectangle(brush, rect.X, rect.Y + radius, rect.Width, rect.Height - d);
        g.FillEllipse(brush, rect.X, rect.Y, d, d);
        g.FillEllipse(brush, rect.Right - d, rect.Y, d, d);
        g.FillEllipse(brush, rect.X, rect.Bottom - d, d, d);
        g.FillEllipse(brush, rect.Right - d, rect.Bottom - d, d, d);
    }
    public void DrawCloseButton(Graphics g, Brush brush, Pen pen, Rectangle titleBar, int zoom)
    {
        int size = ChromeMetrics.CloseButtonSize(titleBar.Height);
        int x = titleBar.Right - size - 4;
        int y = titleBar.Y + (titleBar.Height - size) / 2;
        g.FillEllipse(brush, x, y, size, size);
        float padding = size * 0.3f;
        g.DrawLine(pen, x + padding, y + padding, x + size - padding, y + size - padding);
        g.DrawLine(pen, x + padding, y + size - padding, x + size - padding, y + padding);
    }
    public void DrawResizeCorner(Graphics g, Pen pen, Rectangle windowRect, float zoom)
    {
        int size = ChromeMetrics.ResizeCornerSize(windowRect.Height, zoom);
        int x = windowRect.Right - size; int y = windowRect.Bottom - size;
        for (int i = 1; i <= 3; i++) { int offset = i * (size / 4); g.DrawLine(pen, x + offset, windowRect.Bottom - 2, windowRect.Right - 2, y + offset); }
    }
}

public sealed class GpuRenderer : ICanvasRenderer, IDisposable
{
    private const int MaxTiles = 256;
    private readonly Dictionary<string, LinkedListNode<KeyValuePair<string, Bitmap>>> _cache = new();
    private readonly LinkedList<KeyValuePair<string, Bitmap>> _lru = new();
    private readonly object _lock = new();

    public void DrawRoundedRectangle(Graphics g, Brush brush, Rectangle rect, int radius)
    {
        if (rect.Width <= 0 || rect.Height <= 0) return;
        var color = (brush as SolidBrush)?.Color ?? Color.Black;
        int maxRadius = Math.Min(rect.Width, rect.Height) / 2;
        if (radius > maxRadius) radius = maxRadius;
        if (radius <= 0) { g.FillRectangle(brush, rect); return; }
        string key = $"rr_{radius}_{color.ToArgb()}";
        var tile = GetTile(key, s => NineSlice.BuildRoundedTile(s, color), radius);
        NineSlice.Draw(g, tile, rect, radius, 0);
    }
    public void DrawCloseButton(Graphics g, Brush brush, Pen pen, Rectangle titleBar, int zoom)
    {
        if (titleBar.Width <= 0 || titleBar.Height <= 0) return;
        var brushColor = (brush as SolidBrush)?.Color ?? Color.Red;
        var penColor = pen.Color;
        int size = ChromeMetrics.CloseButtonSize(titleBar.Height);
        int x = titleBar.Right - size - 4; int y = titleBar.Y + (titleBar.Height - size) / 2;
        string key = $"cb_{size}_{brushColor.ToArgb()}_{penColor.ToArgb()}";
        var tile = GetTile(key, s =>
        {
            var bmp = new Bitmap(s, s, PixelFormat.Format32bppPArgb);
            using var gb = Graphics.FromImage(bmp);
            gb.SmoothingMode = SmoothingMode.AntiAlias;
            using var b = new SolidBrush(brushColor); using var p = new Pen(penColor, 1.5f);
            gb.FillEllipse(b, 0, 0, s, s);
            float padding = s * 0.3f;
            gb.DrawLine(p, padding, padding, s - padding, s - padding);
            gb.DrawLine(p, padding, s - padding, s - padding, padding);
            return bmp;
        }, size);
        g.DrawImageUnscaled(tile, x, y);
    }
    public void DrawResizeCorner(Graphics g, Pen pen, Rectangle windowRect, float zoom)
    {
        if (windowRect.Width <= 0 || windowRect.Height <= 0) return;
        int size = ChromeMetrics.ResizeCornerSize(windowRect.Height, zoom);
        int x = windowRect.Right - size; int y = windowRect.Bottom - size;
        string key = $"rc_{size}_{pen.Color.ToArgb()}_{(int)(pen.Width * 10)}";
        var tile = GetTile(key, s =>
        {
            var bmp = new Bitmap(s, s, PixelFormat.Format32bppPArgb);
            using var gb = Graphics.FromImage(bmp);
            gb.SmoothingMode = SmoothingMode.AntiAlias;
            using var p = new Pen(pen.Color, pen.Width);
            for (int i = 1; i <= 3; i++) { int offset = i * (s / 4); gb.DrawLine(p, offset, s - 2, s - 2, offset); }
            return bmp;
        }, size);
        g.DrawImageUnscaled(tile, x, y);
    }
    private Bitmap GetTile(string key, Func<int, Bitmap> build, int size)
    {
        lock (_lock)
        {
            if (_cache.TryGetValue(key, out var node)) { _lru.Remove(node); _lru.AddFirst(node); return node.Value.Value; }
            var tile = build(Math.Max(2, size));
            var newNode = _lru.AddFirst(new KeyValuePair<string, Bitmap>(key, tile));
            _cache[key] = newNode;
            while (_cache.Count > MaxTiles) { var tail = _lru.Last; if (tail == null) break; _lru.RemoveLast(); _cache.Remove(tail.Value.Key); tail.Value.Value.Dispose(); }
            return tile;
        }
    }
    public void Dispose() { lock (_lock) { foreach (var kv in _cache.Values) kv.Value.Value.Dispose(); _cache.Clear(); _lru.Clear(); } }
}

public static class WidgetsRenderer
{
    private static readonly GraphicsPath _pathBuf = new();
    private static string _weatherTemp = "...", _weatherDesc = "Loading...";
    private static DateTime _lastWeatherUpdate = DateTime.MinValue;
    private static readonly HttpClient _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };

    private static readonly StringFormat CenterFormat = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
    private static readonly StringFormat LeftFormat = new() { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };

    public static async Task UpdateWeatherAsync()
    {
        if ((DateTime.Now - _lastWeatherUpdate).TotalMinutes < 15) return;
        _lastWeatherUpdate = DateTime.Now;
        try
        {
            var response = await _httpClient.GetStringAsync("https://api.open-meteo.com/v1/forecast?latitude=55.75&longitude=37.61&current_weather=true");
            using var doc = JsonDocument.Parse(response);
            var current = doc.RootElement.GetProperty("current_weather");
            _weatherTemp = current.GetProperty("temperature").GetDouble().ToString("F0") + "°C";
            int code = current.GetProperty("weathercode").GetInt32();
            _weatherDesc = code switch { 0 => "Ясно", 1 or 2 or 3 => "Облачно", 45 or 48 => "Туман", 51 or 53 or 55 or 61 or 63 or 65 => "Дождь", 71 or 73 or 75 => "Снег", 95 or 96 or 99 => "Гроза", _ => "Пасмурно" };
        }
        catch { _weatherDesc = "Нет сети"; }
    }

    public static void UpdateSystemStats() { /* Пустой метод, так как HardwareMonitor работает в фоне */ }

    public static void DrawWidget(Graphics g, WidgetData w, float zoom, PointF pan, int opacity, bool isDarkTheme)
    {
        int rX = (int)(w.X * zoom + pan.X), rY = (int)(w.Y * zoom + pan.Y);
        int rW = Math.Max(1, (int)(w.W * zoom)), rH = Math.Max(1, (int)(w.H * zoom));
        var r = new Rectangle(rX, rY, rW, rH);

        float alphaMul = Math.Clamp(opacity / 255f, 0f, 1f);

        DrawHelper.RoundRectInto(_pathBuf, r, Math.Max(1, (int)(12 * zoom)));
        if (w.BgColor.A > 0)
        {
            using (var bgBrush = new SolidBrush(Color.FromArgb((int)(w.BgColor.A * alphaMul), w.BgColor)))
                g.FillPath(bgBrush, _pathBuf);
            Color borderColor = isDarkTheme ? Color.FromArgb(50, 255, 255, 255) : Color.FromArgb(50, 0, 0, 0);
            using (var borderPen = new Pen(Color.FromArgb((int)(borderColor.A * alphaMul), borderColor), 1f))
                g.DrawPath(borderPen, _pathBuf);
        }

        using var textBrush = new SolidBrush(Color.FromArgb((int)(w.TextColor.A * alphaMul), w.TextColor));

        if (w.Type == "Clock")
        {
            int timeFontSize = Math.Max(1, (int)(w.FontSize * zoom * 2f));
            var fontBig = FontCache.Get(w.FontName, timeFontSize, w.FontBold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
            string timeStr = w.ShowTime ? DateTime.Now.ToString(w.TimeFormat) : "";
            if (!string.IsNullOrEmpty(timeStr))
            {
                var size = g.MeasureString(timeStr, fontBig);
                if (size.Width > rW - 16 * zoom)
                {
                    timeFontSize = (int)(timeFontSize * ((rW - 16 * zoom) / size.Width));
                    var newFontBig = FontCache.Get(w.FontName, Math.Max(1, timeFontSize), w.FontBold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
                    g.DrawString(timeStr, newFontBig, textBrush, new RectangleF(r.X, r.Y, r.Width, rH * 0.6f), CenterFormat);
                }
                else g.DrawString(timeStr, fontBig, textBrush, new RectangleF(r.X, r.Y, r.Width, rH * 0.6f), CenterFormat);
            }
            int dateFontSize = Math.Max(1, (int)(w.FontSize * zoom * 1f));
            var fontSmall = FontCache.Get(w.FontName, dateFontSize, FontStyle.Regular, GraphicsUnit.Pixel);
            string dateStr = w.ShowDate ? DateTime.Now.ToString(w.DateFormat) : "";
            string dayStr = w.ShowDayOfWeek ? DateTime.Now.ToString("dddd") : "";
            string subStr = "";
            if (w.ShowDate && w.ShowDayOfWeek) subStr = $"{dayStr}, {dateStr}";
            else if (w.ShowDate) subStr = dateStr;
            else if (w.ShowDayOfWeek) subStr = dayStr;
            if (!string.IsNullOrEmpty(subStr))
                g.DrawString(subStr, fontSmall, textBrush, new RectangleF(r.X, r.Y + rH * 0.6f, r.Width, rH * 0.4f), CenterFormat);
        }
        else if (w.Type == "Weather")
        {
            int tempFontSize = Math.Max(1, (int)(w.FontSize * zoom * 2f));
            int descFontSize = Math.Max(1, (int)(w.FontSize * zoom * 1f));
            var fontBig = FontCache.Get(w.FontName, tempFontSize, w.FontBold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
            var fontSmall = FontCache.Get(w.FontName, descFontSize, FontStyle.Regular, GraphicsUnit.Pixel);
            g.DrawString(_weatherTemp, fontBig, textBrush, new RectangleF(r.X, r.Y, r.Width, rH * 0.6f), CenterFormat);
            g.DrawString(_weatherDesc, fontSmall, textBrush, new RectangleF(r.X, r.Y + rH * 0.6f, r.Width, rH * 0.4f), CenterFormat);
        }
        else if (w.Type == "System")
        {
            int pad = Math.Max(8, (int)(15 * zoom));
            var fontSmall = FontCache.Get("Segoe UI", Math.Max(1, (int)(w.FontSize * zoom)), FontStyle.Bold, GraphicsUnit.Pixel);
            int halfW = rW / 2;
            int halfH = rH / 2;

            DrawGauge(g, rX + pad, rY + pad, halfW - pad * 2, halfH - pad * 2, HardwareMonitor.CpuUsage, $"CPU\n{HardwareMonitor.CpuTemp:F0}°C", fontSmall, w.AccentColor, textBrush);
            DrawGauge(g, rX + halfW, rY + pad, halfW - pad * 2, halfH - pad * 2, HardwareMonitor.GpuUsage, $"GPU\n{HardwareMonitor.GpuTemp:F0}°C", fontSmall, Color.LimeGreen, textBrush);
            string ramText = $"RAM\n{HardwareMonitor.RamAvailableMb:F0} MB";
            g.DrawString(ramText, fontSmall, textBrush, new RectangleF(rX, rY + halfH, rW, halfH), new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
        }
    }

    private static void DrawGauge(Graphics g, int x, int y, int w, int h, float value, string text, Font font, Color accent, Brush textBrush)
    {
        value = Math.Clamp(value, 0, 100);
        int size = Math.Min(w, h);
        var rect = new Rectangle(x + (w - size) / 2, y + (h - size) / 2, size, size);
        
        using var bgPen = new Pen(Color.FromArgb(40, 255, 255, 255), Math.Max(2f, size * 0.1f));
        g.DrawEllipse(bgPen, rect);

        using var fgPen = new Pen(accent, Math.Max(2f, size * 0.1f));
        fgPen.StartCap = LineCap.Round;
        fgPen.EndCap = LineCap.Round;
        g.DrawArc(fgPen, rect, -90, value * 3.6f);

        var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(text, font, textBrush, rect, sf);
    }
}

// АНИМИРОВАННОЕ КОНТЕКСТНОЕ МЕНЮ
public class ModernContextMenuStrip : ContextMenuStrip
{
    public ModernContextMenuStrip()
    {
        this.SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        this.BackColor = Color.FromArgb(32, 32, 36);
        this.ShowImageMargin = false;
        this.DropShadowEnabled = true;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Width > 0 && Height > 0)
        {
            using var path = Sx.RoundRect(new Rectangle(0, 0, Width, Height), 8);
            this.Region = new Region(path);
        }
    }

    // ИСПРАВЛЕНИЕ: EventArgs вместо ToolStripDropDownEventArgs
    protected override void OnOpened(EventArgs e) 
    {
        base.OnOpened(e);
        this.Opacity = 0;
        var timer = new System.Windows.Forms.Timer { Interval = 15 };
        timer.Tick += (s, args) =>
        {
            this.Opacity += 0.15;
            if (this.Opacity >= 1.0)
            {
                this.Opacity = 1.0;
                timer.Stop();
                timer.Dispose();
            }
        };
        timer.Start();
    }
}

public class ModernMenuRenderer : ToolStripProfessionalRenderer
{
    private static readonly SolidBrush BgBrush = new(Color.FromArgb(32, 32, 36));
    private static readonly SolidBrush HoverBrush = new(Color.FromArgb(60, 60, 65));
    private static readonly Pen SeparatorPen = new(Color.FromArgb(60, 60, 65), 1f);
    public ModernMenuRenderer() : base(new ModernColorTable()) { }
    
    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { e.Graphics.Clear(Color.FromArgb(32, 32, 36)); }
    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { }
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e) { if (!e.Item.Selected) return; e.Graphics.SmoothingMode = SmoothingMode.AntiAlias; using var path = GetRoundedRect(new Rectangle(4, 2, e.Item.Width - 8, e.Item.Height - 4), 6); e.Graphics.FillPath(HoverBrush, path); }
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { e.TextColor = e.Item.Selected ? Color.White : Color.FromArgb(220, 220, 220); base.OnRenderItemText(e); }
    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Color.FromArgb(200, 200, 200); base.OnRenderArrow(e); }
    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) { e.Graphics.DrawLine(SeparatorPen, 10, e.Item.Height / 2, e.Item.Width - 10, e.Item.Height / 2); }
    private GraphicsPath GetRoundedRect(Rectangle rect, int radius) { var path = new GraphicsPath(); int d = radius * 2; path.AddArc(rect.X, rect.Y, d, d, 180, 90); path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90); path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90); path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90); path.CloseFigure(); return path; }
}

public class ModernColorTable : ProfessionalColorTable
{
    public override Color MenuItemSelected => Color.Transparent; public override Color MenuItemBorder => Color.Transparent;
    public override Color ToolStripDropDownBackground => Color.Transparent; public override Color ImageMarginGradientBegin => Color.Transparent;
    public override Color ImageMarginGradientMiddle => Color.Transparent; public override Color ImageMarginGradientEnd => Color.Transparent; public override Color MenuBorder => Color.Transparent;
}