using ProteoFM.Modules.Procedures;
using static ProteoFM.UnitTests.ProcedureSamples;

namespace ProteoFM.UnitTests;

public sealed class ProcedurePublishingTests
{
    private static readonly string[] Stored = ["image/jpeg", "image/png", "application/pdf"];

    [Fact]
    public void ASoundDraftBecomesAVersion()
    {
        var definition = Define(Text(1), Photo(2));

        Assert.True(ProcedurePublishing.TryPublish(Id(500), 3, definition, Stored, out var version, out var faults));

        Assert.True(faults.IsEmpty);
        Assert.Equal((Id(500), 3), (version.ProcedureId, version.Number));
        Assert.Same(definition, version.Procedure.Definition);
    }

    [Theory]
    [InlineData("image/heic")]
    [InlineData("image/heic image/png")]
    public void AKindThatTheStorageDoesNotTakeCannotBePublished(string contentTypes)
    {
        var photo = Photo(1) with { ContentTypes = [.. contentTypes.Split(' ')] };

        Assert.Equal([new ProcedureFault(ProcedureFaultKind.ContentTypeNotStored, Id(1))], Publish(photo));
    }

    [Fact]
    public void TheKindsComeFromOutside()
    {
        var sound = new SoundField
        {
            Id = Id(1),
            Phase = ProcedurePhase.Work,
            Label = "Noise of the fan",
            ContentTypes = ["audio/mpeg"],
            LargestBytes = 1000,
        };

        Assert.Single(Publish(sound));
        Assert.True(ProcedurePublishing.TryPublish(Id(500), 1, Define(sound), ["audio/mpeg"], out _, out _));
    }

    [Fact]
    public void AllFaultsComeTogether() => Assert.Equal(
        [
            new ProcedureFault(ProcedureFaultKind.NoText, Id(1)),
            new ProcedureFault(ProcedureFaultKind.UnknownPhase, Id(3)),
            new ProcedureFault(ProcedureFaultKind.ContentTypeNotStored, Id(2)),
        ],
        Publish(
            Text(1) with { Label = "" },
            Photo(2) with { ContentTypes = ["image/heic"] },
            Text(3) with { Phase = (ProcedurePhase)7 }));

    /// <summary>Otherwise a smaller limit would make published versions unreadable.</summary>
    [Fact]
    public void TheLengthCountsForPublishingAndNotForReading()
    {
        Assert.Equal([new ProcedureFault(ProcedureFaultKind.TooLarge)], Publish([.. LongTexts()]));
        Assert.True(CheckedProcedure.TryCreate(Define([.. LongTexts()]), out _, out _));
    }

    private static ProcedureFault[] Publish(params ProcedureField[] fields)
    {
        Assert.False(ProcedurePublishing.TryPublish(Id(500), 1, Define([.. fields]), Stored, out var version, out var faults));
        Assert.Null(version);
        return [.. faults];
    }
}
