using Microsoft.EntityFrameworkCore;

public class ScheduleWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly SimClock _clock;
    private readonly WeatherService _weather;

    public ScheduleWorker(IServiceScopeFactory scopes, SimClock clock, WeatherService weather)
    {
        _scopes = scopes;
        _clock = clock;
        _weather = weather;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await Tick(); }
            catch (Exception ex) { Console.WriteLine("Greška u rasporedu: " + ex.Message); }
            await Task.Delay(_clock.Active ? TimeSpan.FromMilliseconds(100) : TimeSpan.FromSeconds(20), ct);
        }
    }

    // po rasporedu se ne otvara ako senzor (ili simulacija) javi kišu
    private async Task<string?> BadWeather(AppDb db, WindowUnit w)
        => _weather.SimRain || await SensorRules.IsRainingAsync(db, w.Id) ? "rain" : null;

    private async Task Tick()
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();

        var now = _clock.Now;
        var today = DateOnly.FromDateTime(now);
        var time = now.TimeOfDay;
        var dayBit = 1 << (int)now.DayOfWeek;

        var schedules = await db.Schedules.Where(s => s.Enabled).ToListAsync();
        foreach (var s in schedules)
        {
            if ((s.DaysMask & dayBit) == 0) continue;
            var w = await db.Windows.FindAsync(s.WindowId);
            if (w == null) continue;

            // otvaranje: jednom dnevno, unutar intervala
            if (time >= s.OpenAt && time < s.CloseAt && s.LastOpenDate != today)
            {
                if (w.IsLocked)
                {
                    s.LastOpenDate = today;            // zaključan, preskoči za danas
                }
                else if (await BadWeather(db, w) == null)
                {
                    s.LastOpenDate = today;
                    if (!w.IsOpen)
                    {
                        w.IsOpen = true;
                        db.WindowLogs.Add(new WindowLog { WindowId = w.Id, Action = "open", Source = "schedule" });
                    }
                }
                // kiša: ne označavam dan kao završen, pokušaće opet dok traje interval
            }

            // zatvaranje: jednom dnevno, tek kad je otvaranje za danas obrađeno
            if (time >= s.CloseAt && s.LastOpenDate == today && s.LastCloseDate != today)
            {
                s.LastCloseDate = today;
                if (w.IsOpen)
                {
                    w.IsOpen = false;
                    db.WindowLogs.Add(new WindowLog { WindowId = w.Id, Action = "close", Source = "schedule" });
                }
            }
        }
        await db.SaveChangesAsync();
    }
}