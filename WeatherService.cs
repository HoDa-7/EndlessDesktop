using System;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace EndlessDesktop;

/// Данные о погоде для модов (Open-Meteo). Раньше жили внутри WidgetsRenderer вместе с отрисовкой.
public static class WeatherService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };
    private static DateTime _lastUpdate = DateTime.MinValue;
    private static int _busy;

    public static string Temperature { get; private set; } = "…";
    public static string Description { get; private set; } = "";
    public static double Latitude { get; private set; } = 55.7558;
    public static double Longitude { get; private set; } = 37.6173;
    public static bool Fahrenheit { get; private set; }

    public static void Configure(double lat, double lon, bool fahrenheit)
    {
        bool changed = Math.Abs(Latitude - lat) > 0.0001 || Math.Abs(Longitude - lon) > 0.0001 || Fahrenheit != fahrenheit;
        Latitude = Math.Clamp(lat, -90, 90);
        Longitude = Math.Clamp(lon, -180, 180);
        Fahrenheit = fahrenheit;
        if (changed) _lastUpdate = DateTime.MinValue;
    }

    public static void ForceRefresh() => _lastUpdate = DateTime.MinValue;

    /// Безопасно вызывать часто: запрос уходит не чаще раза в 15 минут.
    public static async Task UpdateAsync()
    {
        if ((DateTime.Now - _lastUpdate).TotalMinutes < 15) return;
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        _lastUpdate = DateTime.Now;
        try
        {
            string url = string.Create(CultureInfo.InvariantCulture,
                $"https://api.open-meteo.com/v1/forecast?latitude={Latitude:F4}&longitude={Longitude:F4}&current_weather=true&temperature_unit={(Fahrenheit ? "fahrenheit" : "celsius")}");
            string json = await Http.GetStringAsync(url).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var cur = doc.RootElement.GetProperty("current_weather");
            Temperature = cur.GetProperty("temperature").GetDouble().ToString("F0", CultureInfo.InvariantCulture) + (Fahrenheit ? "°F" : "°C");
            Description = Describe(cur.GetProperty("weathercode").GetInt32());
        }
        catch
        {
            Description = Lang.Get("WeatherNoNetwork");
            _lastUpdate = DateTime.Now.AddMinutes(-10);   // повторим через 5 минут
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
}
