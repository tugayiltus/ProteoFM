namespace ProteoFM.Modules.Data;

/// <summary>
/// The time of the system in whole microseconds, as PostgreSQL stores it. Linux gives a finer time. Without this an
/// answer right after a change names another moment than the same record read later.
/// </summary>
public sealed class DatabaseClock : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => ToStored(base.GetUtcNow());

    /// <summary>A moment as PostgreSQL keeps it: in UTC and in whole microseconds.</summary>
    public static DateTimeOffset ToStored(DateTimeOffset moment)
    {
        var utc = moment.ToUniversalTime();
        return utc.AddTicks(-(utc.Ticks % TimeSpan.TicksPerMicrosecond));
    }
}
