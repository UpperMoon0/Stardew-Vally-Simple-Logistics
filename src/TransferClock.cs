namespace NsTut.Automation;

internal sealed class ModConfig
{
    public Dictionary<string, ConnectorOverride> ConnectorOverrides { get; set; } = new();
    public int TransferIntervalMs { get; set; } = 250;
}

internal sealed class TransferClock
{
    private long next;
    public int Interval { get; }

    public TransferClock(int interval) => Interval = Math.Clamp(interval, 50, 5000);

    public bool Due(long now, bool playing)
    {
        if (!playing)
        {
            next = 0;
            return false;
        }
        if (next == 0)
        {
            next = now + Interval;
            return false;
        }
        if (now < next) return false;
        // Keep frame jitter from accumulating. Never replay missed work after a stall.
        next = now - next > Interval / 2 ? now + Interval : next + Interval;
        return true;
    }
}
