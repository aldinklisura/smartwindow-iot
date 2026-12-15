public class SimClock
{
    private readonly object _lock = new();
    private DateTime _simStart;
    private DateTime _realStart;
    private double _speed = 1;
    private bool _active;

    public bool Active { get { lock (_lock) return _active; } }
    public double Speed { get { lock (_lock) return _speed; } }

    public DateTime Now
    {
        get
        {
            lock (_lock)
            {
                if (!_active) return DateTime.Now;
                var elapsed = DateTime.UtcNow - _realStart;
                return _simStart + TimeSpan.FromTicks((long)(elapsed.Ticks * _speed));
            }
        }
    }

    public void Start(DateTime simStart, double speed)
    {
        lock (_lock) { _simStart = simStart; _realStart = DateTime.UtcNow; _speed = speed; _active = true; }
    }

    public void Stop()
    {
        lock (_lock) { _active = false; _speed = 1; }
    }
}

public record SimDto(double Speed, string StartAt);