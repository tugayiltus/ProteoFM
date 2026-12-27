using System.Collections.Immutable;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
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

        Assert.True(ProcedurePublishing.TryPublish(Id(500), 3, definition, Stored, KnownReferences.None, out var version, out var faults));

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
    public void APictureNeedsACleanImageOfItsProcedure()
    {
        var picture = Picture(1);

        Assert.Equal([ProcedureFaultKind.FileNotStored], Refused(KnownReferences.None, picture));
        Assert.Equal([ProcedureFaultKind.WrongFileKind], Refused(With("application/pdf"), picture));
        Assert.Equal([ProcedureFaultKind.FileNotClean], Refused(With("image/png", FileScanState.Waiting), picture));
        Assert.Empty(Refused(With("image/png"), picture));
        Assert.Empty(ProcedureCheck.FindFaults(Define(picture)));
    }

    [Theory]
    [InlineData(FileScanState.Waiting)]
    [InlineData(FileScanState.Refused)]
    [InlineData(FileScanState.Failed)]
    [InlineData(FileScanState.Uncheckable)]
    public void OnlyACleanFileCanBePublished(FileScanState state) => Assert.Equal(
        [ProcedureFaultKind.FileNotClean], Refused(With("application/pdf", state), Text(1) with { DocumentId = Id(800) }));

    [Theory]
    [InlineData("image/png", true, true)]
    [InlineData("application/pdf", false, true)]
    [InlineData("video/mp4", true, false)]
    [InlineData("audio/mp4", true, true)]
    public void ADocumentIsAPdfAndAVideoIsAVideo(string contentType, bool isNoDocument, bool isNoVideo)
    {
        var known = With(contentType);

        Assert.Equal(
            isNoDocument ? [ProcedureFaultKind.WrongFileKind] : [], Refused(known, Text(1) with { DocumentId = Id(800) }));
        Assert.Equal(isNoVideo ? [ProcedureFaultKind.WrongFileKind] : [], Refused(known, Text(1) with { VideoId = Id(800) }));
    }

    [Fact]
    public void ThePersonAndTheAssetHaveToBeThere()
    {
        var field = Text(1) with { ResponsibleId = Id(810), AssetId = Id(820) };
        var known = KnownReferences.None with
        {
            MemberIds = new HashSet<Guid> { Id(810) },
            AssetIds = new HashSet<Guid> { Id(820) },
        };

        Assert.Equal([ProcedureFaultKind.UnknownPerson, ProcedureFaultKind.UnknownAsset], Refused(KnownReferences.None, field));
        Assert.Empty(Refused(known, field));
        Assert.Empty(Refused(KnownReferences.None, Text(1) with { ResponsibleRole = Role.Technician }));
    }

    /// <summary>The result of a draft says it as well, so nobody finds out only at the end.</summary>
    [Fact]
    public void TheProcedureOfTheLastControlHasToBePublished()
    {
        var definition = Define(Text(1)) with { LastControlProcedureId = Id(830) };
        var known = KnownReferences.None with { ProcedureIds = new HashSet<Guid> { Id(830) } };

        var fault = Assert.Single(ProcedurePublishing.FindFaults(definition, Stored, KnownReferences.None, out _));
        Assert.Equal((ProcedureFaultKind.UnknownLastControl, (Guid?)null), (fault.Kind, fault.FieldId));
        Assert.False(ProcedurePublishing.TryPublish(Id(500), 1, definition, Stored, KnownReferences.None, out _, out _));
        Assert.True(ProcedurePublishing.TryPublish(Id(500), 1, definition, Stored, known, out var version, out _));
        Assert.Equal(Id(830), ProcedureJson.Read(ProcedureJson.Write(version.Procedure)).LastControlProcedureId);
    }

    /// <summary>What nobody looks up is no reference, so a version would keep a file without knowing it.</summary>
    [Fact]
    public void EveryFileOfAStepIsAReference() => Assert.Equal(
        [Id(800), Id(801), Id(802)],
        ProcedureReferences.FileIds(Define(
            Picture(1) with { DocumentId = Id(801), VideoId = Id(802) },
            Text(2) with { DocumentId = Id(801) })).AsEnumerable());

    [Fact]
    public void ADraftShowsTheSameFaultsAsPublishing()
    {
        var draft = Define(Text(1) with { Label = "" }, Picture(2), Photo(3) with { ContentTypes = ["image/heic"] });

        ProcedurePublishing.TryPublish(Id(500), 1, draft, Stored, KnownReferences.None, out _, out var published);
        var shown = ProcedurePublishing.FindFaults(draft, Stored, KnownReferences.None, out var json);

        Assert.Equal(3, shown.Length);
        Assert.Equal(published.AsEnumerable(), shown);
        Assert.Equal(ProcedureSamples.Write(draft), json);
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
        Assert.True(ProcedurePublishing.TryPublish(Id(500), 1, Define(sound), ["audio/mpeg"], KnownReferences.None, out _, out _));
    }

    /// <summary>What can be published can also be uploaded, because both read the same list.</summary>
    [Fact]
    public void EveryKindThatTheStorageTakesCanBePublished()
    {
        ImmutableArray<ProcedureField> fields =
        [
            .. FileKinds.Storable.Select((type, index) => Photo(index + 1) with { ContentTypes = [type] })
                .Where(field => field.ContentTypes[0].StartsWith("image/", StringComparison.Ordinal)),
            new SoundField
            {
                Id = Id(100),
                Phase = ProcedurePhase.Work,
                Label = "Noise of the fan",
                ContentTypes = [.. FileKinds.Storable.Where(type => type.StartsWith("audio/", StringComparison.Ordinal))],
                LargestBytes = FileService.LargestSize,
            },
        ];

        Assert.True(ProcedurePublishing.TryPublish(Id(500), 1, Define(fields), FileKinds.Storable, KnownReferences.None, out _, out _));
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

    private static KnownReferences With(string contentType, FileScanState state = FileScanState.Clean) =>
        KnownReferences.None with { Files = new Dictionary<Guid, KnownFile> { [Id(800)] = new(contentType, state) } };

    private static ProcedureFaultKind[] Refused(KnownReferences known, params ProcedureField[] fields)
    {
        var isPublished = ProcedurePublishing.TryPublish(Id(500), 1, Define([.. fields]), Stored, known, out _, out var faults);
        Assert.Equal(faults.IsEmpty, isPublished);
        return [.. faults.Select(fault => fault.Kind)];
    }

    private static ProcedureFault[] Publish(params ProcedureField[] fields)
    {
        Assert.False(ProcedurePublishing.TryPublish(Id(500), 1, Define([.. fields]), Stored, KnownReferences.None, out var version, out var faults));
        Assert.Null(version);
        return [.. faults];
    }
}
