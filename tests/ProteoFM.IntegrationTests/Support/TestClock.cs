using ProteoFM.Modules.Data;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>A clock that a test moves by hand.</summary>
public sealed class TestClock : TimeProvider
{
    private DateTimeOffset now = new DatabaseClock().GetUtcNow();

    public override DateTimeOffset GetUtcNow() => now;

    public void Advance(TimeSpan duration) => now += duration;
}
