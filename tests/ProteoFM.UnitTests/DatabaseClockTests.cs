using ProteoFM.Modules.Data;

namespace ProteoFM.UnitTests;

public sealed class DatabaseClockTests
{
    /// <summary>One reading can be whole by chance, so there are many.</summary>
    [Fact]
    public void TheTimeHasNoPartThatTheDatabaseWouldDrop()
    {
        var clock = new DatabaseClock();

        Assert.All(
            Enumerable.Range(0, 1000).Select(_ => clock.GetUtcNow().Ticks),
            ticks => Assert.Equal(0, ticks % TimeSpan.TicksPerMicrosecond));
    }
}
