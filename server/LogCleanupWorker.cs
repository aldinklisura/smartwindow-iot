using Microsoft.EntityFrameworkCore;

public class LogCleanupWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly int _sensorDays;

    public LogCleanupWorker(IServiceScopeFactory scopes, IConfiguration cfg)
    {
        _scopes = scopes;
        _sensorDays = cfg.GetValue<int>("Retention:SensorDays", 35);
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Task.Delay(TimeSpan.FromSeconds(30), ct);       // čekaj da se server podigne
        while (!ct.IsCancellationRequested)
        {
            try { await Cleanup(); }
            catch (Exception ex) { Console.WriteLine("Greška pri čišćenju: " + ex.Message); }
            await Task.Delay(TimeSpan.FromHours(1), ct);
        }
    }

    private async Task Cleanup()
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var now = DateTime.UtcNow;

        var users = await db.Users
            .Select(u => new { u.Id, Days = u.LogRetentionDays ?? 30, Max = u.LogMaxPerWindow ?? 200 })
            .ToListAsync();

        foreach (var u in users)
        {
            var windowIds = await db.Windows.Where(w => w.UserId == u.Id).Select(w => w.Id).ToListAsync();
            if (windowIds.Count == 0) continue;

            // događaji stariji od roka
            var limit = now.AddDays(-u.Days);
            await db.WindowLogs
                .Where(l => windowIds.Contains(l.WindowId) && l.Timestamp < limit)
                .ExecuteDeleteAsync();

            // najviše N događaja po prozoru, ostalo se briše
            foreach (var wid in windowIds)
            {
                var cutoff = await db.WindowLogs
                    .Where(l => l.WindowId == wid)
                    .OrderByDescending(l => l.Timestamp)
                    .Skip(u.Max)
                    .Select(l => (DateTime?)l.Timestamp)
                    .FirstOrDefaultAsync();
                if (cutoff != null)
                    await db.WindowLogs.Where(l => l.WindowId == wid && l.Timestamp <= cutoff).ExecuteDeleteAsync();
            }
        }

        // stara očitanja senzora
        var sensorLimit = now.AddDays(-_sensorDays);
        await db.SensorReadings.Where(r => r.Timestamp < sensorLimit).ExecuteDeleteAsync();
    }
}