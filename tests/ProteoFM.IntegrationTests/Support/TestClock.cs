using ProteoFM.Modules.Data;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>A clock that a test moves by hand.</summary>
public sealed class TestClock : TimeProvider
{
    private DateTimeOffset now = new DatabaseClock().GetUtcNow();

    /// <summary>What passes with each reading. Without it two readings in one request give the same time.</summary>
    public TimeSpan Step { get; set; }

    public override DateTimeOffset GetUtcNow()
    {
        var read = now;
        now += Step;
        return read;
    }

    public void Advance(TimeSpan duration) => now += duration;
}
