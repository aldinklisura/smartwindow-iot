using Microsoft.EntityFrameworkCore;

public class User
{
    public int Id { get; set; }
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public string? LocationName { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }

    public string TimeFormat { get; set; } = "24h";
    public int? WindLimitKmh { get; set; }

    public int? LogRetentionDays { get; set; }
    public int? LogMaxPerWindow { get; set; }
}

public class AppDb : DbContext
{
    public AppDb(DbContextOptions<AppDb> o) : base(o) { }
    public DbSet<User> Users => Set<User>();
    public DbSet<WindowUnit> Windows => Set<WindowUnit>();
    public DbSet<WindowLog> WindowLogs => Set<WindowLog>();
    public DbSet<Schedule> Schedules => Set<Schedule>();
    public DbSet<AppNotification> Notifications => Set<AppNotification>();
    public DbSet<SensorReading> SensorReadings => Set<SensorReading>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<User>().HasIndex(u => u.Email).IsUnique();
        b.Entity<SensorReading>().HasIndex(r => new { r.WindowId, r.Timestamp });
    }
}

public class WindowUnit
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string Name { get; set; } = "";   // npr. "Prozor 1"
    public string Room { get; set; } = "";   // npr. "Dnevni boravak"
    public bool IsOpen { get; set; }
    public bool IsLocked { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class WindowLog
{
    public int Id { get; set; }
    public int WindowId { get; set; }
    public string Action { get; set; } = "";   // open, close, lock, unlock
    public string Source { get; set; } = "";   // app, rain, schedule
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}

public class Schedule
{
    public int Id { get; set; }
    public int WindowId { get; set; }
    public TimeSpan OpenAt { get; set; }
    public TimeSpan CloseAt { get; set; }
    public int DaysMask { get; set; }          // bit po danu: nedjelja=1, ponedjeljak=2, utorak=4 ...
    public bool Enabled { get; set; } = true;
    public DateOnly? LastOpenDate { get; set; }
    public DateOnly? LastCloseDate { get; set; }
}

public class AppNotification
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string Type { get; set; } = "";      // wind, heat...
    public string Message { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public bool IsRead { get; set; }
}

public class SensorReading
{
    public int Id { get; set; }
    public int WindowId { get; set; }
    public double? Temperature { get; set; }   // °C
    public double? Humidity { get; set; }      // %
    public double? Light { get; set; }         // 0-100 %
    public double? Rain { get; set; }          // 0-100 % (0 = suho)
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}

public record ReadingDto(int WindowId, double? Temperature, double? Humidity, double? Light, double? Rain);

public record ScheduleDto(string OpenAt, string CloseAt, int DaysMask);

public record WindowCommandDto(string Action);

public record NewWindowDto(string Room);

public record AuthDto(string Email, string Password);

public record LocationDto(string Name, double Latitude, double Longitude);

public record UpdateWindowDto(string Name, string Room);

public record SettingsDto(string TimeFormat, int WindLimitKmh, int LogRetentionDays, int LogMaxPerWindow);
public record PasswordDto(string Current, string New);