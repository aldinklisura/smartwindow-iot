using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

public record WeatherNow(double Temperature, double Humidity, double Precipitation,
                         double WindSpeed, double WindGusts);

public record SimWeatherDto(bool Rain, bool Wind);

public static class WeatherRules
{
    public static double WindLimit(IConfiguration cfg) =>
        cfg.GetValue<double>("Automation:WindLimitKmh", 40);

    public static string? BadReason(WeatherNow? w)
        => w != null && w.Precipitation > 0 ? "rain" : null;

    // preporuka (obavještenje), ne zatvara ništa
    public static string? Advice(WeatherNow? w, double windLimit)
    {
        if (w == null) return null;
        return w.WindGusts >= windLimit ? "wind" : null;
    }
}

public class WeatherService
{
    private readonly IHttpClientFactory _f;
    private readonly IMemoryCache _cache;

    // prekidači simulacije
    public volatile bool SimRain;
    public volatile bool SimWind;

    public WeatherService(IHttpClientFactory f, IMemoryCache cache)
    {
        _f = f;
        _cache = cache;
    }

    public async Task<WeatherNow?> GetAsync(double lat, double lon)
    {
        var la = lat.ToString("0.####", CultureInfo.InvariantCulture);
        var lo = lon.ToString("0.####", CultureInfo.InvariantCulture);

        WeatherNow? w = null;
        try
        {
            w = await _cache.GetOrCreateAsync($"weather:{la}:{lo}", async e =>
            {
                e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
                var url = "https://api.open-meteo.com/v1/forecast" +
                          $"?latitude={la}&longitude={lo}" +
                          "&current=temperature_2m,relative_humidity_2m,precipitation,wind_speed_10m,wind_gusts_10m" +
                          "&wind_speed_unit=kmh&timezone=auto";
                var json = await _f.CreateClient().GetStringAsync(url);
                using var doc = JsonDocument.Parse(json);
                var c = doc.RootElement.GetProperty("current");
                return new WeatherNow(
                    c.GetProperty("temperature_2m").GetDouble(),
                    c.GetProperty("relative_humidity_2m").GetDouble(),
                    c.GetProperty("precipitation").GetDouble(),
                    c.GetProperty("wind_speed_10m").GetDouble(),
                    c.GetProperty("wind_gusts_10m").GetDouble());
            });
        }
        catch { /* nema interneta ili greška API-ja */ }

        // bez stvarnih podataka, a sa simulacijom: izmišljeno mirno vrijeme
        if (w == null && (SimRain || SimWind))
            w = new WeatherNow(18, 60, 0, 5, 8);
        if (w == null) return null;

        if (SimRain) w = w with { Precipitation = Math.Max(w.Precipitation, 2.0) };
        if (SimWind) w = w with { WindSpeed = Math.Max(w.WindSpeed, 40), WindGusts = Math.Max(w.WindGusts, 60) };
        return w;
    }
}

public static class SensorRules
{
    public const double RainWet = 20;   // očitanje >= 20 % znači da je senzor mokar

    // pada li kiša prema senzoru (zadnje očitanje staro najviše 2 minute)
    public static async Task<bool> IsRainingAsync(AppDb db, int windowId)
    {
        var since = DateTime.UtcNow.AddMinutes(-2);
        var rain = await db.SensorReadings
            .Where(r => r.WindowId == windowId && r.Rain != null && r.Timestamp >= since)
            .OrderByDescending(r => r.Timestamp)
            .Select(r => r.Rain)
            .FirstOrDefaultAsync();
        return rain != null && rain >= RainWet;
    }
}
