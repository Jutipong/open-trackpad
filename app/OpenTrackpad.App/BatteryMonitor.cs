using OpenTrackpad.Core.Battery;
using OpenTrackpad.Interop.Driver;

namespace OpenTrackpad.App;

public sealed class BatteryMonitor : IDisposable
{
    private readonly TrackpadBatteryReader _reader;
    private readonly BatteryAlertPolicy _alerts = new();
    private static readonly TimeSpan NormalInterval = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan FastInterval = TimeSpan.FromSeconds(5);

    private readonly System.Threading.Timer _timer;
    private readonly object _gate = new();

    private int _lastLevel = -1;
    private DateTimeOffset _fastRefreshUntil = DateTimeOffset.MinValue;
    private bool _disposed;

    public BatteryMonitor(TrackpadBatteryReader reader)
    {
        _reader = reader;
        _timer = new System.Threading.Timer(_ => Refresh(), null, Timeout.Infinite, Timeout.Infinite);
    }

    public event Action<BatteryReading>? LevelChanged;
    public event Action<BatteryAlertKind>? AlertRaised;
    public event Action<string>? Error;

    public int LastLevel
    {
        get { lock (_gate) return _lastLevel; }
    }

    public void Start()
    {
        _timer.Change(TimeSpan.Zero, NormalInterval);
    }

    public void Stop() => _timer.Change(Timeout.Infinite, Timeout.Infinite);

    /// <summary>
    /// Right after a Bluetooth reconnect the BatteryLife property still holds the
    /// value from the previous Bluetooth session until the driver publishes a new
    /// one a few seconds later, so poll faster for a while to pick it up.
    /// </summary>
    public void RefreshFrequentlyFor(TimeSpan duration)
    {
        lock (_gate) _fastRefreshUntil = DateTimeOffset.Now + duration;
        _timer.Change(TimeSpan.Zero, FastInterval);
    }

    public void Refresh()
    {
        bool fastRefreshEnded;
        lock (_gate)
        {
            fastRefreshEnded = _fastRefreshUntil != DateTimeOffset.MinValue
                && DateTimeOffset.Now >= _fastRefreshUntil;
            if (fastRefreshEnded) _fastRefreshUntil = DateTimeOffset.MinValue;
        }
        if (fastRefreshEnded) _timer.Change(NormalInterval, NormalInterval);

        try
        {
            BatteryReading reading = _reader.Read();
            lock (_gate) _lastLevel = reading.Level;
            LevelChanged?.Invoke(reading);

            var alert = _alerts.Evaluate(reading.Level, DateTimeOffset.Now);
            if (alert.HasValue) AlertRaised?.Invoke(alert.Value);
        }
        catch (Exception ex)
        {
            Error?.Invoke(ex.Message);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Dispose();
    }
}
