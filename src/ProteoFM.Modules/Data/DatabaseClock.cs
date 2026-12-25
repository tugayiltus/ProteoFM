namespace ProteoFM.Modules.Data;

/// <summary>
/// The time of the system in whole microseconds, as PostgreSQL stores it. Linux gives a finer time. Without this an
/// answer right after a change names another moment than the same record read later.
/// </summary>
public sealed class DatabaseClock : TimeProvider
{
    public override DateTimeOffset GetUtcNow()
    {
        var now = base.GetUtcNow();
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
    }
}
