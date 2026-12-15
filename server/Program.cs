using System.Net.Mail;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using System.Globalization;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDb>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("Default")));

builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.ExpireTimeSpan = TimeSpan.FromHours(8);
        o.SlidingExpiration = true;
        // ako nije prijavljen: API vraća 401, a stranice šalju na login
        o.Events.OnRedirectToLogin = ctx =>
        {
            if (ctx.Request.Path.StartsWithSegments("/api"))
                ctx.Response.StatusCode = 401;
            else
                ctx.Response.Redirect("/login.html");
            return Task.CompletedTask;
        };
    });
builder.Services.AddAuthorization();

builder.Services.AddHttpClient();
builder.Services.AddMemoryCache();

builder.Services.AddHostedService<ScheduleWorker>();

builder.Services.AddSingleton<SimClock>();

builder.Services.AddSingleton<WeatherService>();
builder.Services.AddHostedService<WeatherWorker>();

builder.Services.AddHostedService<LogCleanupWorker>();

var app = builder.Build();

// bez keširanja, da se uvijek vidi zadnja verzija
app.Use(async (ctx, next) =>
{
    ctx.Response.OnStarting(() =>
    {
        ctx.Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
        ctx.Response.Headers["Pragma"] = "no-cache";
        ctx.Response.Headers["Expires"] = "0";
        return Task.CompletedTask;
    });
    await next();
});

app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", (HttpContext http) =>
    http.User.Identity?.IsAuthenticated == true
        ? Results.Redirect("/dashboard")
        : Results.Redirect("/login.html"));

// samo za prijavljene korisnike
app.MapGet("/dashboard", (IWebHostEnvironment env) =>
    Results.File(Path.Combine(env.ContentRootPath, "Private", "dashboard.html"), "text/html"))
    .RequireAuthorization();

app.MapGet("/manage", (IWebHostEnvironment env) =>
    Results.File(Path.Combine(env.ContentRootPath, "Private", "manage.html"), "text/html"))
    .RequireAuthorization();

app.MapGet("/settings", (IWebHostEnvironment env) =>
    Results.File(Path.Combine(env.ContentRootPath, "Private", "settings.html"), "text/html"))
    .RequireAuthorization();

app.MapGet("/stats", (IWebHostEnvironment env) =>
    Results.File(Path.Combine(env.ContentRootPath, "Private", "stats.html"), "text/html"))
    .RequireAuthorization();

// ovdje ESP32 šalje očitanja (provjerava se API ključ)
app.MapPost("/api/device/readings", async (ReadingDto dto, HttpRequest req, AppDb db, IConfiguration cfg) =>
{
    if (!ValidKey(req, cfg)) return Results.Unauthorized();

    if (dto.Temperature == null && dto.Humidity == null && dto.Light == null && dto.Rain == null)
        return Results.BadRequest("Nema nijedne vrijednosti.");
    if (OutOfRange(dto.Temperature, -40, 85) || OutOfRange(dto.Humidity, 0, 100) ||
        OutOfRange(dto.Light, 0, 100) || OutOfRange(dto.Rain, 0, 100))
        return Results.BadRequest("Vrijednosti su van dozvoljenog opsega.");

    if (!await db.Windows.AnyAsync(w => w.Id == dto.WindowId))
        return Results.NotFound("Nepoznat prozor.");

    db.SensorReadings.Add(new SensorReading
    {
        WindowId = dto.WindowId,
        Temperature = dto.Temperature,
        Humidity = dto.Humidity,
        Light = dto.Light,
        Rain = dto.Rain
    });
    await db.SaveChangesAsync();
    return Results.Ok();
});

app.MapPost("/api/register", async (AuthDto dto, AppDb db) =>
{
    var email = dto.Email?.Trim() ?? "";
    if (!IsValidEmail(email))
        return Results.BadRequest("Unesi ispravnu email adresu.");
    if (string.IsNullOrEmpty(dto.Password) || dto.Password.Length < 8)
        return Results.BadRequest("Lozinka mora imati najmanje 8 znakova.");
    if (await db.Users.AnyAsync(u => u.Email == email))
        return Results.Conflict("Račun s tim emailom već postoji.");

    db.Users.Add(new User { Email = email, PasswordHash = BCrypt.Net.BCrypt.HashPassword(dto.Password) });
    await db.SaveChangesAsync();
    return Results.Ok();
});

app.MapPost("/api/login", async (AuthDto dto, AppDb db, HttpContext http) =>
{
    var email = dto.Email?.Trim() ?? "";
    var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email);
    if (user == null || !BCrypt.Net.BCrypt.Verify(dto.Password ?? "", user.PasswordHash))
        return Results.Unauthorized();

    var claims = new List<Claim>
    {
        new(ClaimTypes.NameIdentifier, user.Id.ToString()),
        new(ClaimTypes.Email, user.Email)
    };
    var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
    await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
        new ClaimsPrincipal(identity));
    return Results.Ok();
});

app.MapPost("/api/logout", async (HttpContext http) =>
{
    await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Ok();
});

app.MapGet("/api/me", async (ClaimsPrincipal user, AppDb db) =>
{
    var uid = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    var u = await db.Users.FindAsync(uid);
    if (u == null) return Results.Unauthorized();
    return Results.Ok(new { email = u.Email, timeFormat = u.TimeFormat == "12h" ? "12h" : "24h" });
}).RequireAuthorization();

app.MapGet("/api/windows", async (ClaimsPrincipal user, AppDb db) =>
{
    var uid = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    var windows = await db.Windows.Where(w => w.UserId == uid).OrderBy(w => w.Id).ToListAsync();

    var since = DateTime.UtcNow.AddMinutes(-2);
    var result = new List<object>();
    foreach (var w in windows)
    {
        // za svaku vrijednost uzmi najnovije koje nije prazno
        var recent = await db.SensorReadings
            .Where(r => r.WindowId == w.Id && r.Timestamp >= since)
            .OrderByDescending(r => r.Timestamp).Take(20).ToListAsync();
        var online = recent.Count > 0;
        double? rain = recent.Select(r => r.Rain).FirstOrDefault(v => v != null);

        result.Add(new
        {
            w.Id, w.Name, w.Room, w.IsOpen, w.IsLocked,
            online,
            temperature = recent.Select(r => r.Temperature).FirstOrDefault(v => v != null),
            humidity = recent.Select(r => r.Humidity).FirstOrDefault(v => v != null),
            light = recent.Select(r => r.Light).FirstOrDefault(v => v != null),
            rainSensor = rain != null ? (bool?)(rain >= SensorRules.RainWet) : null
        });
    }
    return Results.Ok(result);
}).RequireAuthorization();

app.MapPost("/api/windows", async (NewWindowDto dto, ClaimsPrincipal user, AppDb db) =>
{
    var room = dto.Room?.Trim() ?? "";
    if (room.Length == 0 || room.Length > 50)
        return Results.BadRequest("Naziv prostorije je obavezan (najviše 50 znakova).");

    var uid = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

    var names = await db.Windows.Where(x => x.UserId == uid).Select(x => x.Name).ToListAsync();

    var n = 1;
    while (names.Contains($"Prozor {n}")) n++;

    var w = new WindowUnit { UserId = uid, Name = $"Prozor {n}", Room = room };
    db.Windows.Add(w);
    await db.SaveChangesAsync();
    return Results.Ok(w);
}).RequireAuthorization();

app.MapPost("/api/windows/{id:int}/command",
    async (int id, WindowCommandDto dto, ClaimsPrincipal user, AppDb db,
           WeatherService weather) =>
{
    var uid = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    var w = await db.Windows.FirstOrDefaultAsync(x => x.Id == id && x.UserId == uid);
    if (w == null) return Results.NotFound();

    // otvaranje blokira samo senzor kiše (ili simulirana kiša)
    if (dto.Action == "open" && (weather.SimRain || await SensorRules.IsRainingAsync(db, w.Id)))
        return Results.BadRequest("Senzor detektuje kišu – otvaranje je blokirano.");

    switch (dto.Action)
    {
        case "open":
            if (w.IsLocked) return Results.BadRequest("Prozor je zaključan.");
            if (w.IsOpen) return Results.BadRequest("Prozor je već otvoren.");
            w.IsOpen = true;
            break;
        case "close":
            if (!w.IsOpen) return Results.BadRequest("Prozor je već zatvoren.");
            w.IsOpen = false;
            break;
        case "lock":
            if (w.IsOpen) return Results.BadRequest("Prvo zatvori prozor.");
            if (w.IsLocked) return Results.BadRequest("Prozor je već zaključan.");
            w.IsLocked = true;
            break;
        case "unlock":
            if (!w.IsLocked) return Results.BadRequest("Prozor nije zaključan.");
            w.IsLocked = false;
            break;
        default:
            return Results.BadRequest("Nepoznata komanda.");
    }

    db.WindowLogs.Add(new WindowLog { WindowId = w.Id, Action = dto.Action, Source = "app" });
    await db.SaveChangesAsync();
    return Results.Ok(w);
}).RequireAuthorization();

app.MapGet("/api/log", async (ClaimsPrincipal user, AppDb db) =>
{
    var uid = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    var rows = await (
        from l in db.WindowLogs
        join w in db.Windows on l.WindowId equals w.Id
        where w.UserId == uid
        orderby l.Timestamp descending
        select new { l.WindowId, w.Name, w.Room, l.Action, l.Source, l.Timestamp }
    ).Take(50).ToListAsync();
    return Results.Ok(rows);
}).RequireAuthorization();

// adresa javnog linka se čita iz tunnel.log (upisuje je cloudflared iz start.bat)
app.MapGet("/api/tunnel", (IWebHostEnvironment env) =>
{
    try
    {
        var path = Path.Combine(env.ContentRootPath, "tunnel.log");
        if (!File.Exists(path)) return Results.Ok(new { url = (string?)null });
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs);
        var text = sr.ReadToEnd();
        foreach (System.Text.RegularExpressions.Match m in
                 System.Text.RegularExpressions.Regex.Matches(text, @"https://[a-z0-9-]+\.trycloudflare\.com"))
        {
            if (m.Value != "https://api.trycloudflare.com")      // api.* je adresa Cloudflare servisa, ne naseg tunela
                return Results.Ok(new { url = (string?)m.Value });
        }
        return Results.Ok(new { url = (string?)null });
    }
    catch { return Results.Ok(new { url = (string?)null }); }
}).RequireAuthorization();

app.MapGet("/api/weather", async (ClaimsPrincipal user, AppDb db, WeatherService weather, IConfiguration cfg) =>
{
    var uid = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    var u = await db.Users.FindAsync(uid);
    if (u?.Latitude == null || u.Longitude == null)
        return Results.NotFound("Lokacija nije postavljena.");

    var wx = await weather.GetAsync(u.Latitude.Value, u.Longitude.Value);
    if (wx == null) return Results.StatusCode(502);

    return Results.Json(new
    {
        temperature_2m = wx.Temperature,
        relative_humidity_2m = wx.Humidity,
        precipitation = wx.Precipitation,
        wind_speed_10m = wx.WindSpeed,
        wind_gusts_10m = wx.WindGusts,
        alert = WeatherRules.BadReason(wx),
        advice = WeatherRules.Advice(wx, u.WindLimitKmh ?? WeatherRules.WindLimit(cfg))
    });
}).RequireAuthorization();

app.MapGet("/api/geocode", async (string q, IHttpClientFactory f, IConfiguration cfg) =>
{
    q = q?.Trim() ?? "";
    if (q.Length < 2) return Results.BadRequest("Unesi najmanje 2 znaka.");
    try
    {
        var url = "https://nominatim.openstreetmap.org/search?format=jsonv2&limit=6" +
                  "&accept-language=bs&q=" + Uri.EscapeDataString(q);

        var client = f.CreateClient();
        // Nominatim traži User-Agent
        var contact = cfg["Nominatim:Contact"] ?? "nije podešeno";
        client.DefaultRequestHeaders.Add("User-Agent", "SmartWindow-student-project/1.0 (kontakt: " + contact + ")");

        var json = await client.GetStringAsync(url);
        using var doc = JsonDocument.Parse(json);

        var list = new List<object>();
        foreach (var r in doc.RootElement.EnumerateArray())
        {
            var parts = (r.GetProperty("display_name").GetString() ?? "")
                .Split(',').Select(s => s.Trim()).ToList();
            // skraćen naziv: prva tri dijela i država
            var label = parts.Count > 4
                ? string.Join(", ", parts.Take(3).Append(parts.Last()))
                : string.Join(", ", parts);

            list.Add(new
            {
                name = label,
                latitude = double.Parse(r.GetProperty("lat").GetString()!, CultureInfo.InvariantCulture),
                longitude = double.Parse(r.GetProperty("lon").GetString()!, CultureInfo.InvariantCulture)
            });
        }
        return Results.Ok(list);
    }
    catch
    {
        return Results.StatusCode(502);
    }
}).RequireAuthorization();

app.MapGet("/api/location", async (ClaimsPrincipal user, AppDb db) =>
{
    var uid = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    var u = await db.Users.FindAsync(uid);
    if (u?.Latitude == null || u.Longitude == null) return Results.NoContent();
    return Results.Ok(new { name = u.LocationName, latitude = u.Latitude, longitude = u.Longitude });
}).RequireAuthorization();

app.MapPost("/api/location", async (LocationDto dto, ClaimsPrincipal user, AppDb db) =>
{
    var name = dto.Name?.Trim() ?? "";
    if (name.Length == 0 || name.Length > 200)
        return Results.BadRequest("Neispravan naziv lokacije.");
    if (dto.Latitude < -90 || dto.Latitude > 90 || dto.Longitude < -180 || dto.Longitude > 180)
        return Results.BadRequest("Neispravne koordinate.");

    var uid = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    var u = await db.Users.FindAsync(uid);
    if (u == null) return Results.NotFound();

    u.LocationName = name;
    u.Latitude = dto.Latitude;
    u.Longitude = dto.Longitude;
    await db.SaveChangesAsync();
    return Results.Ok();
}).RequireAuthorization();

app.MapDelete("/api/windows/{id:int}", async (int id, ClaimsPrincipal user, AppDb db) =>
{
    var uid = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    var w = await db.Windows.FirstOrDefaultAsync(x => x.Id == id && x.UserId == uid);
    if (w == null) return Results.NotFound();

    await db.SensorReadings.Where(r => r.WindowId == id).ExecuteDeleteAsync();
    // log i rasporedi nemaju foreign key, pa ih brišem ručno
    db.WindowLogs.RemoveRange(db.WindowLogs.Where(l => l.WindowId == id));
    db.Schedules.RemoveRange(db.Schedules.Where(s => s.WindowId == id));
    db.Windows.Remove(w);
    await db.SaveChangesAsync();
    return Results.NoContent();
}).RequireAuthorization();

app.MapGet("/api/windows/{id:int}/schedules", async (int id, ClaimsPrincipal user, AppDb db) =>
{
    var uid = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    if (!await db.Windows.AnyAsync(w => w.Id == id && w.UserId == uid))
        return Results.NotFound();
    var list = await db.Schedules.Where(s => s.WindowId == id).OrderBy(s => s.OpenAt).ToListAsync();
    return Results.Ok(list.Select(ScheduleToDto));
}).RequireAuthorization();

app.MapPost("/api/windows/{id:int}/schedules",
    async (int id, ScheduleDto dto, ClaimsPrincipal user, AppDb db) =>
{
    var uid = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    if (!await db.Windows.AnyAsync(w => w.Id == id && w.UserId == uid))
        return Results.NotFound();

    if (!TryParseTime(dto.OpenAt, out var open) || !TryParseTime(dto.CloseAt, out var close))
        return Results.BadRequest("Neispravno vrijeme.");
    if (close <= open)
        return Results.BadRequest("Vrijeme zatvaranja mora biti poslije vremena otvaranja.");
    if (dto.DaysMask < 1 || dto.DaysMask > 127)
        return Results.BadRequest("Izaberi bar jedan dan.");
    if (await db.Schedules.CountAsync(x => x.WindowId == id) >= 10)
        return Results.BadRequest("Najviše 10 rasporeda po prozoru.");

    var sch = new Schedule { WindowId = id, OpenAt = open, CloseAt = close, DaysMask = dto.DaysMask };
    db.Schedules.Add(sch);
    await db.SaveChangesAsync();
    return Results.Ok(ScheduleToDto(sch));
}).RequireAuthorization();

app.MapPost("/api/schedules/{id:int}/toggle", async (int id, ClaimsPrincipal user, AppDb db) =>
{
    var uid = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    var sch = await (from s in db.Schedules
                     join w in db.Windows on s.WindowId equals w.Id
                     where s.Id == id && w.UserId == uid
                     select s).FirstOrDefaultAsync();
    if (sch == null) return Results.NotFound();
    sch.Enabled = !sch.Enabled;
    await db.SaveChangesAsync();
    return Results.Ok(ScheduleToDto(sch));
}).RequireAuthorization();

app.MapDelete("/api/schedules/{id:int}", async (int id, ClaimsPrincipal user, AppDb db) =>
{
    var uid = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    var sch = await (from s in db.Schedules
                     join w in db.Windows on s.WindowId equals w.Id
                     where s.Id == id && w.UserId == uid
                     select s).FirstOrDefaultAsync();
    if (sch == null) return Results.NotFound();
    db.Schedules.Remove(sch);
    await db.SaveChangesAsync();
    return Results.NoContent();
}).RequireAuthorization();

app.MapGet("/api/sim", (SimClock sim, WeatherService weather, IConfiguration cfg) =>
    Results.Ok(new
    {
        enabled = cfg.GetValue<bool>("Simulation:Enabled", true),
        active = sim.Active,
        speed = sim.Speed,
        now = sim.Now,
        simRain = weather.SimRain,
        simWind = weather.SimWind
    })).RequireAuthorization();

app.MapPost("/api/sim/weather", (SimWeatherDto dto, WeatherService weather, IConfiguration cfg) =>
{
    if (!cfg.GetValue<bool>("Simulation:Enabled", true)) return Results.NotFound();
    weather.SimRain = dto.Rain;
    weather.SimWind = dto.Wind;
    return Results.Ok();
}).RequireAuthorization();

app.MapPost("/api/sim/start", async (SimDto dto, SimClock sim, AppDb db, IConfiguration cfg) =>
{
    if (!cfg.GetValue<bool>("Simulation:Enabled", true)) return Results.NotFound();
    if (dto.Speed < 1 || dto.Speed > 3600) return Results.BadRequest("Neispravna brzina.");
    if (!TryParseTime(dto.StartAt, out var t)) return Results.BadRequest("Neispravno vrijeme.");
    sim.Start(DateTime.Today + t, dto.Speed);
    await ResetMarkers(db);
    return Results.Ok();
}).RequireAuthorization();

app.MapPost("/api/sim/stop", async (SimClock sim, AppDb db, IConfiguration cfg) =>
{
    if (!cfg.GetValue<bool>("Simulation:Enabled", true)) return Results.NotFound();
    sim.Stop();
    await ResetMarkers(db);
    return Results.Ok();
}).RequireAuthorization();

app.MapGet("/api/notifications", async (ClaimsPrincipal user, AppDb db) =>
{
    var uid = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    var items = await db.Notifications
        .Where(n => n.UserId == uid)
        .OrderByDescending(n => n.Id).Take(30)
        .Select(n => new { n.Id, n.Type, n.Message, n.CreatedAt, n.IsRead })
        .ToListAsync();
    var unread = await db.Notifications.CountAsync(n => n.UserId == uid && !n.IsRead);
    return Results.Ok(new { unread, items });
}).RequireAuthorization();

app.MapPost("/api/notifications/read", async (ClaimsPrincipal user, AppDb db) =>
{
    var uid = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    await db.Notifications.Where(n => n.UserId == uid && !n.IsRead)
        .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true));
    return Results.Ok();
}).RequireAuthorization();

app.MapDelete("/api/notifications", async (ClaimsPrincipal user, AppDb db) =>
{
    var uid = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    await db.Notifications.Where(n => n.UserId == uid).ExecuteDeleteAsync();
    return Results.NoContent();
}).RequireAuthorization();

app.MapPut("/api/windows/{id:int}", async (int id, UpdateWindowDto dto, ClaimsPrincipal user, AppDb db) =>
{
    var name = dto.Name?.Trim() ?? "";
    var room = dto.Room?.Trim() ?? "";
    if (name.Length == 0 || name.Length > 50 || room.Length == 0 || room.Length > 50)
        return Results.BadRequest("Naziv prozora i prostorije su obavezni (najviše 50 znakova).");

    var uid = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    var w = await db.Windows.FirstOrDefaultAsync(x => x.Id == id && x.UserId == uid);
    if (w == null) return Results.NotFound();

    if (await db.Windows.AnyAsync(x => x.UserId == uid && x.Id != id && x.Name == name))
        return Results.Conflict("Već imaš prozor sa tim nazivom.");

    w.Name = name;
    w.Room = room;
    await db.SaveChangesAsync();
    return Results.Ok(w);
}).RequireAuthorization();

app.MapGet("/api/windows/{id:int}/log", async (int id, ClaimsPrincipal user, AppDb db) =>
{
    var uid = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    if (!await db.Windows.AnyAsync(w => w.Id == id && w.UserId == uid))
        return Results.NotFound();

    var rows = await db.WindowLogs.Where(l => l.WindowId == id)
        .OrderByDescending(l => l.Timestamp).Take(10)
        .Select(l => new { l.Action, l.Source, l.Timestamp })
        .ToListAsync();
    return Results.Ok(rows);
}).RequireAuthorization();

app.MapGet("/api/settings", async (ClaimsPrincipal user, AppDb db, IConfiguration cfg) =>
{
    var uid = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    var u = await db.Users.FindAsync(uid);
    if (u == null) return Results.Unauthorized();
    var def = (int)WeatherRules.WindLimit(cfg);
    return Results.Ok(new
    {
        email = u.Email,
        timeFormat = u.TimeFormat == "12h" ? "12h" : "24h",
        windLimitKmh = u.WindLimitKmh ?? def,
        logRetentionDays = u.LogRetentionDays ?? 30,
        logMaxPerWindow = u.LogMaxPerWindow ?? 200
    });
}).RequireAuthorization();

app.MapPut("/api/settings", async (SettingsDto dto, ClaimsPrincipal user, AppDb db) =>
{
    if (dto.TimeFormat != "24h" && dto.TimeFormat != "12h")
        return Results.BadRequest("Neispravan format vremena.");
    if (dto.WindLimitKmh < 10 || dto.WindLimitKmh > 120)
        return Results.BadRequest("Prag vjetra mora biti između 10 i 120 km/h.");
    if (!new[] { 30, 90, 180, 365 }.Contains(dto.LogRetentionDays) ||
        !new[] { 100, 200, 500, 1000 }.Contains(dto.LogMaxPerWindow))
        return Results.BadRequest("Neispravna postavka historije.");

    var uid = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    var u = await db.Users.FindAsync(uid);
    if (u == null) return Results.Unauthorized();

    u.TimeFormat = dto.TimeFormat;
    u.WindLimitKmh = dto.WindLimitKmh;
    u.LogRetentionDays = dto.LogRetentionDays;
    u.LogMaxPerWindow = dto.LogMaxPerWindow;
    await db.SaveChangesAsync();
    return Results.Ok();
}).RequireAuthorization();

app.MapPost("/api/password", async (PasswordDto dto, ClaimsPrincipal user, AppDb db) =>
{
    var uid = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    var u = await db.Users.FindAsync(uid);
    if (u == null) return Results.Unauthorized();

    if (!BCrypt.Net.BCrypt.Verify(dto.Current ?? "", u.PasswordHash))
        return Results.BadRequest("Trenutna lozinka nije ispravna.");
    if (string.IsNullOrEmpty(dto.New) || dto.New.Length < 8)
        return Results.BadRequest("Nova lozinka mora imati najmanje 8 znakova.");

    u.PasswordHash = BCrypt.Net.BCrypt.HashPassword(dto.New);
    await db.SaveChangesAsync();
    return Results.Ok();
}).RequireAuthorization();

app.MapGet("/api/windows/{id:int}/stats", async (int id, string? range, ClaimsPrincipal user, AppDb db) =>
{
    var uid = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    var w = await db.Windows.FirstOrDefaultAsync(x => x.Id == id && x.UserId == uid);
    if (w == null) return Results.NotFound();

    range = range == "7d" || range == "30d" ? range : "24h";
    var span = range == "30d" ? TimeSpan.FromDays(30)
             : range == "7d" ? TimeSpan.FromDays(7) : TimeSpan.FromHours(24);
    var bucket = TimeSpan.FromMinutes(range == "30d" ? 360 : range == "7d" ? 60 : 15);
    var now = DateTime.UtcNow;
    var from = now - span;

    var rows = await db.SensorReadings
        .Where(r => r.WindowId == id && r.Timestamp >= from)
        .OrderBy(r => r.Timestamp).ToListAsync();
    var last = await db.SensorReadings.Where(r => r.WindowId == id)
        .OrderByDescending(r => r.Timestamp).FirstOrDefaultAsync();

    // prosjek po intervalima za grafikone
    var series = rows
        .GroupBy(r => r.Timestamp.Ticks / bucket.Ticks)
        .OrderBy(g => g.Key)
        .Select(g => new
        {
            t = new DateTime(g.Key * bucket.Ticks, DateTimeKind.Utc),
            temp = R(g.Average(x => x.Temperature), 1),
            hum = R(g.Average(x => x.Humidity), 1),
            light = R(g.Average(x => x.Light), 0),
            rain = R(g.Max(x => x.Rain), 0)
        }).ToList();

    // svaki prelazak iz suhog u mokro je jedna kiša
    var episodes = 0;
    var wet = false;
    foreach (var r in rows.Where(x => x.Rain != null))
    {
        var isWet = r.Rain >= SensorRules.RainWet;
        if (isWet && !wet) episodes++;
        wet = isWet;
    }

    object? summary = rows.Count == 0 ? null : new
    {
        readings = rows.Count,
        temp = new
        {
            min = rows.Min(r => r.Temperature),
            avg = R(rows.Average(r => r.Temperature), 1),
            max = rows.Max(r => r.Temperature)
        },
        hum = new
        {
            min = rows.Min(r => r.Humidity),
            avg = R(rows.Average(r => r.Humidity), 1),
            max = rows.Max(r => r.Humidity)
        },
        lightAvg = R(rows.Average(r => r.Light), 0),
        lightMax = rows.Max(r => r.Light),
        rainEpisodes = episodes
    };

    object? latest = last == null ? null : new
    {
        last.Temperature,
        last.Humidity,
        last.Light,
        last.Rain,
        timestamp = AsUtc(last.Timestamp)
    };

    // aktivnost prozora iz loga
    var logs = await db.WindowLogs.Where(l => l.WindowId == id && l.Timestamp >= from)
        .OrderBy(l => l.Timestamp).ToListAsync();

    DateTime? openedAt = null;
    double openMinutes = 0;
    foreach (var l in logs)
    {
        if (l.Action == "open") openedAt = l.Timestamp;
        else if (l.Action == "close")
        {
            openMinutes += (l.Timestamp - (openedAt ?? from)).TotalMinutes;
            openedAt = null;
        }
    }
    if (w.IsOpen) openMinutes += (now - (openedAt ?? from)).TotalMinutes;

    var openTimes = logs.Where(l => l.Action == "open").Select(l => AsUtc(l.Timestamp)).ToList();
    var bySource = logs.GroupBy(l => l.Source).ToDictionary(g => g.Key, g => g.Count());

    return Results.Ok(new
    {
        window = new { w.Id, w.Name, w.Room, w.IsOpen, w.IsLocked },
        range,
        latest,
        summary,
        series,
        activity = new { opens = openTimes.Count, openMinutes = Math.Round(openMinutes), bySource, openTimes }
    });
}).RequireAuthorization();

// lažni podaci za test bez ESP32 (7 dana, na svakih 10 minuta)
app.MapPost("/api/windows/{id:int}/seed-demo", async (int id, ClaimsPrincipal user, AppDb db) =>
{
    var uid = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    if (!await db.Windows.AnyAsync(w => w.Id == id && w.UserId == uid)) return Results.NotFound();
    if (await db.SensorReadings.AnyAsync(r => r.WindowId == id))
        return Results.BadRequest("Prozor već ima podatke. Prvo ih obriši.");

    var rnd = new Random(42);
    var now = DateTime.UtcNow;
    var list = new List<SensorReading>();
    var rainUntil = DateTime.MinValue;

    for (var t = now.AddDays(-7); t <= now; t = t.AddMinutes(10))
    {
        var h = t.Hour + t.Minute / 60.0;
        var sun = Math.Max(0, Math.Sin(Math.PI * (h - 5) / 14));
        if (t > rainUntil && rnd.NextDouble() < 0.004) rainUntil = t.AddMinutes(rnd.Next(30, 180));
        var raining = t <= rainUntil;

        list.Add(new SensorReading
        {
            WindowId = id,
            Timestamp = t,
            Temperature = Math.Round(19 + 4 * sun * (raining ? 0.5 : 1) + (rnd.NextDouble() - 0.5), 1),
            Humidity = Math.Round(Math.Clamp(55 - 12 * sun + (raining ? 20 : 0) + (rnd.NextDouble() - 0.5) * 3, 20, 95), 1),
            Light = Math.Round(Math.Clamp(sun * 100 * (raining ? 0.25 : 1) * (0.8 + rnd.NextDouble() * 0.2), 0, 100)),
            Rain = raining ? Math.Round(40 + rnd.NextDouble() * 55) : 0
        });
    }
    db.SensorReadings.AddRange(list);
    await db.SaveChangesAsync();
    return Results.Ok(new { count = list.Count });
}).RequireAuthorization();

app.MapDelete("/api/windows/{id:int}/readings", async (int id, ClaimsPrincipal user, AppDb db) =>
{
    var uid = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    if (!await db.Windows.AnyAsync(w => w.Id == id && w.UserId == uid)) return Results.NotFound();
    await db.SensorReadings.Where(r => r.WindowId == id).ExecuteDeleteAsync();
    return Results.NoContent();
}).RequireAuthorization();

app.MapDelete("/api/log", async (ClaimsPrincipal user, AppDb db) =>
{
    var uid = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    var ids = db.Windows.Where(w => w.UserId == uid).Select(w => w.Id);
    await db.WindowLogs.Where(l => ids.Contains(l.WindowId)).ExecuteDeleteAsync();
    return Results.NoContent();
}).RequireAuthorization();

app.MapDelete("/api/windows/{id:int}/log", async (int id, ClaimsPrincipal user, AppDb db) =>
{
    var uid = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    if (!await db.Windows.AnyAsync(w => w.Id == id && w.UserId == uid)) return Results.NotFound();
    await db.WindowLogs.Where(l => l.WindowId == id).ExecuteDeleteAsync();
    return Results.NoContent();
}).RequireAuthorization();

// ESP32 pita kakvo stanje prozora treba biti
app.MapGet("/api/device/state", async (int windowId, HttpRequest req, AppDb db, IConfiguration cfg) =>
{
    if (!ValidKey(req, cfg)) return Results.Unauthorized();
    var w = await db.Windows.AsNoTracking().FirstOrDefaultAsync(x => x.Id == windowId);
    if (w == null) return Results.NotFound("Nepoznat prozor.");
    return Results.Ok(new { open = w.IsOpen, locked = w.IsLocked});
});


app.Run();

static bool IsValidEmail(string email)
{
    if (!MailAddress.TryCreate(email, out var addr) || addr.Address != email)
        return false;
    return addr.Host.Contains('.');
}

static bool TryParseTime(string? s, out TimeSpan t) =>
    TimeSpan.TryParseExact(s ?? "", @"hh\:mm", CultureInfo.InvariantCulture, out t);

static object ScheduleToDto(Schedule s) => new
{
    s.Id,
    s.WindowId,
    openAt = s.OpenAt.ToString(@"hh\:mm"),
    closeAt = s.CloseAt.ToString(@"hh\:mm"),
    s.DaysMask,
    s.Enabled
};

static DateTime AsUtc(DateTime d) => DateTime.SpecifyKind(d, DateTimeKind.Utc);

// briše oznake "već izvršeno danas", da simulacija ne pokvari rasporede
static Task<int> ResetMarkers(AppDb db) =>
    db.Schedules.ExecuteUpdateAsync(s => s
        .SetProperty(x => x.LastOpenDate, (DateOnly?)null)
        .SetProperty(x => x.LastCloseDate, (DateOnly?)null));

static bool ValidKey(HttpRequest req, IConfiguration cfg)
{
    var key = cfg["Device:ApiKey"];
    return !string.IsNullOrEmpty(key) && req.Headers["X-Api-Key"] == key;
}

static bool OutOfRange(double? v, double min, double max) => v.HasValue && (v.Value < min || v.Value > max);

static double? R(double? v, int d) => v.HasValue ? Math.Round(v.Value, d) : null;

