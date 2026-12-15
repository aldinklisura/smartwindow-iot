using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;

public class WeatherWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly WeatherService _weather;
    private readonly double _windLimit;
    private readonly ConcurrentDictionary<int, bool> _windy = new();   // po korisniku: da li vjetar trenutno traje

    public WeatherWorker(IServiceScopeFactory scopes, WeatherService weather, IConfiguration cfg)
    {
        _scopes = scopes;
        _weather = weather;
        _windLimit = WeatherRules.WindLimit(cfg);
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await Tick(); }
            catch (Exception ex) { Console.WriteLine("Greška u automatici: " + ex.Message); }
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
        }
    }

    private async Task Tick()
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();

        // kiša: otvorene prozore zatvara samo senzor (ili simulirana kiša).
        // Internet prognoza ne utiče, jer prozor može biti natkriven.
        var open = await db.Windows.Where(w => w.IsOpen).ToListAsync();
        foreach (var w in open)
        {
            if (!_weather.SimRain && !await SensorRules.IsRainingAsync(db, w.Id)) continue;
            w.IsOpen = false;
            db.WindowLogs.Add(new WindowLog { WindowId = w.Id, Action = "close", Source = "rain" });
        }
        await db.SaveChangesAsync();

        // vjetar: samo obavještenje, ništa se ne zatvara
        var userIds = await db.Windows.Select(w => w.UserId).Distinct().ToListAsync();
        foreach (var uid in userIds)
        {
            var u = await db.Users.FindAsync(uid);
            if (u?.Latitude == null || u.Longitude == null) continue;

            var wx = await _weather.GetAsync(u.Latitude.Value, u.Longitude.Value);
            var windy = WeatherRules.Advice(wx, u.WindLimitKmh ?? _windLimit) == "wind";
            var was = _windy.GetValueOrDefault(uid);
            _windy[uid] = windy;

            if (windy && !was && wx != null)
            {
                var openNow = await db.Windows.Where(w => w.UserId == uid && w.IsOpen).ToListAsync();
                if (openNow.Count > 0)
                {
                    var names = string.Join(", ", openNow.Select(w => $"{w.Name} ({w.Room})"));
                    db.Notifications.Add(new AppNotification
                    {
                        UserId = uid,
                        Type = "wind",
                        Message = $"Jak vjetar (udari do {wx.WindGusts:0} km/h). Preporučujemo da zatvoriš: {names}."
                    });
                }
            }
        }
        await db.SaveChangesAsync();
    }
}