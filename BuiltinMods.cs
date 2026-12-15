using System;
using System.IO;

namespace EndlessDesktop;

/// Встроенные виджеты (часы, погода, система) теперь обычные моды: их можно открыть в редакторе,
/// скопировать, заменить своими или удалить. При запуске приложение само кладёт их в папку модов.
internal static class BuiltinMods
{
    /// Увеличьте номер, когда меняете код ниже: более старые копии обновятся при запуске.
    private const int Version = 1;
    private const string Marker = "// builtin: v";

    public const string ClockId = "official.clock";
    public const string WeatherId = "official.weather";
    public const string SystemId = "official.system";

    private static readonly (string Id, string Code)[] Sources =
    {
        (ClockId, ClockSource),
        (WeatherId, WeatherSource),
        (SystemId, SystemSource)
    };

    public static void Install()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.Mods);
            foreach (var (id, code) in Sources)
            {
                string path = Path.Combine(AppPaths.Mods, id + ".cs");
                if (File.Exists(path))
                {
                    string head = FirstLine(path);
                    // Файл без нашей метки — пользователь заменил мод своим, его не трогаем.
                    if (!head.StartsWith(Marker, StringComparison.Ordinal)) continue;
                    if (int.TryParse(head[Marker.Length..].Trim(), out int installed) && installed >= Version) continue;
                }
                AppPaths.WriteAtomic(path, code.Replace("@VERSION@", Version.ToString()));
            }
        }
        catch (Exception ex) { Logger.Error("BuiltinMods.Install", ex); }
    }

    private static string FirstLine(string path)
    {
        try
        {
            using var reader = new StreamReader(path);
            return reader.ReadLine() ?? "";
        }
        catch { return ""; }
    }

    public static string? TypeFor(string? id) => id switch
    {
        ClockId => "Clock",
        WeatherId => "Weather",
        SystemId => "System",
        _ => null
    };

    /// Идентификатор мода для виджета старого формата (Type = Clock / Weather / System).
    public static string? ForLegacyType(string? type) => type switch
    {
        "Clock" => ClockId,
        "Weather" => WeatherId,
        "System" => SystemId,
        _ => null
    };

    // ═════════════════════════════════════════════════════════════

    private const string ClockSource = """
// builtin: v@VERSION@
using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using EndlessDesktop;

public sealed class ClockWidget : IWidgetMod, IWidgetModEditable, IWidgetModInfo
{
    public string Name => ModKit.T("Часы", "Clock");
    public string Author => "EndlessDesktop";
    public string Description => ModKit.T("Время, дата и день недели.", "Time, date and weekday.");
    public string Icon => "";
    public Size PreferredSize => new Size(220, 130);

    public void Update() { }

    public void Edit(WidgetData data, IWin32Window owner) => ModKit.EditWithForm(data, owner);

    public void Draw(Graphics g, WidgetData w, Rectangle r, float zoom)
    {
        if (r.Width < 8 || r.Height < 8) return;
        ModKit.DrawPanel(g, r, w, zoom);

        using var brush = new SolidBrush(ModKit.Faded(w.TextColor));
        var style = w.FontBold ? FontStyle.Bold : FontStyle.Regular;
        var now = DateTime.Now;

        if (w.ShowTime)
        {
            string time = now.ToString(w.TimeFormat, CultureInfo.CurrentCulture);
            var box = new RectangleF(r.X + 4, r.Y, r.Width - 8, r.Height * 0.6f);
            float px = Math.Max(6f, w.FontSize * zoom * 2f);
            var font = ModKit.Font(w.FontName, px, style);
            var size = g.MeasureString(time, font);
            if (size.Width > box.Width && size.Width > 0)
                font = ModKit.Font(w.FontName, Math.Max(6f, px * (box.Width / size.Width)), style);
            g.DrawString(time, font, brush, box, ModKit.Center);
        }

        string date = w.ShowDate ? now.ToString(w.DateFormat, CultureInfo.CurrentCulture) : "";
        string day = w.ShowDayOfWeek ? CultureInfo.CurrentCulture.DateTimeFormat.GetDayName(now.DayOfWeek) : "";
        string sub = w.ShowDate && w.ShowDayOfWeek ? day + ", " + date : (w.ShowDate ? date : day);
        if (sub.Length == 0) return;

        var small = ModKit.Font(w.FontName, Math.Max(6f, w.FontSize * zoom), FontStyle.Regular);
        g.DrawString(sub, small, brush, new RectangleF(r.X + 4, r.Y + r.Height * 0.6f, r.Width - 8, r.Height * 0.4f), ModKit.Center);
    }
}

new ClockWidget();
""";

    private const string WeatherSource = """
// builtin: v@VERSION@
using System;
using System.Drawing;
using System.Windows.Forms;
using EndlessDesktop;

public sealed class WeatherWidget : IWidgetMod, IWidgetModEditable, IWidgetModInfo
{
    public string Name => ModKit.T("Погода", "Weather");
    public string Author => "EndlessDesktop";
    public string Description => ModKit.T("Текущая температура (Open-Meteo). Город задаётся в настройках.", "Current temperature (Open-Meteo). Set the city in Settings.");
    public string Icon => "";
    public Size PreferredSize => new Size(220, 130);

    public void Update() { _ = WeatherService.UpdateAsync(); }

    public void Edit(WidgetData data, IWin32Window owner) => ModKit.EditWithForm(data, owner);

    public void Draw(Graphics g, WidgetData w, Rectangle r, float zoom)
    {
        if (r.Width < 8 || r.Height < 8) return;
        ModKit.DrawPanel(g, r, w, zoom);

        using var brush = new SolidBrush(ModKit.Faded(w.TextColor));
        var big = ModKit.Font(w.FontName, Math.Max(6f, w.FontSize * zoom * 2f), w.FontBold ? FontStyle.Bold : FontStyle.Regular);
        var small = ModKit.Font(w.FontName, Math.Max(6f, w.FontSize * zoom), FontStyle.Regular);

        g.DrawString(WeatherService.Temperature, big, brush, new RectangleF(r.X, r.Y, r.Width, r.Height * 0.6f), ModKit.Center);
        string desc = string.IsNullOrEmpty(WeatherService.Description) ? Lang.Get("WeatherLoading") : WeatherService.Description;
        g.DrawString(desc, small, brush, new RectangleF(r.X + 4, r.Y + r.Height * 0.6f, r.Width - 8, r.Height * 0.4f), ModKit.Center);
    }
}

new WeatherWidget();
""";

    private const string SystemSource = """
// builtin: v@VERSION@
using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using EndlessDesktop;

public sealed class SystemWidget : IWidgetMod, IWidgetModEditable, IWidgetModInfo
{
    public string Name => ModKit.T("Система", "System");
    public string Author => "EndlessDesktop";
    public string Description => ModKit.T("Загрузка процессора, видеокарты и памяти.", "CPU, GPU and memory load.");
    public string Icon => "";
    public Size PreferredSize => new Size(260, 180);

    public void Update() { }

    public void Edit(WidgetData data, IWin32Window owner) => ModKit.EditWithForm(data, owner);

    private static string Temp(float t) => t > 0 ? t.ToString("F0", CultureInfo.InvariantCulture) + "°C" : "—";

    public void Draw(Graphics g, WidgetData w, Rectangle r, float zoom)
    {
        if (r.Width < 8 || r.Height < 8) return;
        ModKit.DrawPanel(g, r, w, zoom);

        using var brush = new SolidBrush(ModKit.Faded(w.TextColor));
        int pad = Math.Max(6, (int)(14 * zoom));
        var font = ModKit.Font("Segoe UI", Math.Max(6f, w.FontSize * zoom), FontStyle.Bold);
        int halfW = r.Width / 2, halfH = r.Height / 2;

        if (w.ShowCpu)
            ModKit.Gauge(g, new Rectangle(r.X + pad, r.Y + pad, halfW - pad * 2, halfH - pad * 2),
                HardwareMonitor.CpuUsage, "CPU\n" + Temp(HardwareMonitor.CpuTemp), font, brush, w.AccentColor);

        ModKit.Gauge(g, new Rectangle(r.X + halfW, r.Y + pad, halfW - pad * 2, halfH - pad * 2),
            HardwareMonitor.GpuUsage, "GPU\n" + Temp(HardwareMonitor.GpuTemp), font, brush, Color.LimeGreen);

        if (w.ShowRam)
        {
            string ram = "RAM  " + HardwareMonitor.RamUsagePercent.ToString("F0", CultureInfo.InvariantCulture) + "%\n"
                       + HardwareMonitor.RamAvailableMb.ToString("F0", CultureInfo.InvariantCulture) + " MB " + ModKit.T("свободно", "free");
            g.DrawString(ram, font, brush, new RectangleF(r.X, r.Y + halfH, r.Width, halfH), ModKit.Center);
        }
    }
}

new SystemWidget();
""";
}
