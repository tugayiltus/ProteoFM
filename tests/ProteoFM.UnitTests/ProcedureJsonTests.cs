using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Procedures;
using static ProteoFM.UnitTests.ProcedureSamples;

namespace ProteoFM.UnitTests;

public sealed class ProcedureJsonTests
{
    /// <summary>As the API writes. See its `Program.cs`.</summary>
    private static readonly JsonSerializerOptions Interface = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) },
        NumberHandling = JsonNumberHandling.Strict,
    };

    private const string Sample =
        """
        {"format":1,"sections":[{"id":"00000001-0000-0000-0000-000000000001","title":"Filter","fields":[
        {"type":"singleChoice","id":"00000002-0000-0000-0000-000000000001","phase":"work","label":"Colour",
        "options":[{"id":"00000003-0000-0000-0000-000000000001","label":"Grey"}]}]}]}
        """;

    /// <summary>What format 1 looks like in the storage. A change here breaks every stored version.</summary>
    private const string Stored =
        """
        {"format":1,"sections":[{"id":"000003e8-0000-0000-0000-000000000001","title":"Filter","fields":[
        {"type":"text","id":"00000001-0000-0000-0000-000000000001","phase":"start","label":"Remarks","isRequired":true,"itemCode":"4.2-b","instructions":"Şalteri kapatın."},
        {"type":"number","id":"00000002-0000-0000-0000-000000000001","phase":"work","label":"Pressure","isRequired":false,"unit":"bar","precision":1,"minimum":-0.5,"maximum":12.5,
        "expected":{"minimum":1.5,"maximum":8},"visibleWhen":{"type":"answered","fieldId":"00000001-0000-0000-0000-000000000001"}},
        {"type":"checkbox","id":"00000003-0000-0000-0000-000000000001","phase":"work","label":"Is clean","isRequired":false,
        "requiredWhen":{"type":"number","fieldId":"00000002-0000-0000-0000-000000000001","comparison":"greaterOrEqual","value":2.5}},
        {"type":"singleChoice","id":"00000004-0000-0000-0000-000000000001","phase":"work","label":"Colour","isRequired":false,
        "options":[{"id":"00000385-0000-0000-0000-000000000001","label":"Grey"},{"id":"00000386-0000-0000-0000-000000000001","label":"Black"}],
        "visibleWhen":{"type":"boolean","fieldId":"00000003-0000-0000-0000-000000000001","value":false}},
        {"type":"multipleChoice","id":"00000005-0000-0000-0000-000000000001","phase":"work","label":"Damage","isRequired":false,
        "options":[{"id":"00000385-0000-0000-0000-000000000001","label":"Dent"},{"id":"00000386-0000-0000-0000-000000000001","label":"Rust"}],
        "requiredWhen":{"type":"all","conditions":[{"type":"option","fieldId":"00000004-0000-0000-0000-000000000001","optionId":"00000386-0000-0000-0000-000000000001"},
        {"type":"any","conditions":[{"type":"answered","fieldId":"00000001-0000-0000-0000-000000000001"},
        {"type":"boolean","fieldId":"00000003-0000-0000-0000-000000000001","value":true}]}]}},
        {"type":"date","id":"00000006-0000-0000-0000-000000000001","phase":"work","label":"Next change","isRequired":false},
        {"type":"photo","id":"00000007-0000-0000-0000-000000000001","phase":"work","label":"Photo of the filter","isRequired":false,
        "contentTypes":["image/jpeg","image/png"],"largestBytes":1000,"requiredWhen":{"type":"outsideExpected","fieldId":"00000002-0000-0000-0000-000000000001"}},
        {"type":"signature","id":"00000008-0000-0000-0000-000000000001","phase":"handOver","label":"Signature","isRequired":false,"contentTypes":["image/png"],"largestBytes":1000},
        {"type":"yesNo","id":"00000009-0000-0000-0000-000000000001","phase":"work","label":"Is the unit off?","isRequired":false},
        {"type":"picture","id":"0000000a-0000-0000-0000-000000000001","phase":"work","label":"Where the filter is","isRequired":false,"fileId":"00000320-0000-0000-0000-000000000001"},
        {"type":"sound","id":"0000000b-0000-0000-0000-000000000001","phase":"work","label":"Noise of the fan","isRequired":false,"contentTypes":["audio/mpeg"],"largestBytes":1000},
        {"type":"place","id":"0000000c-0000-0000-0000-000000000001","phase":"work","label":"Position","isRequired":false},
        {"type":"file","id":"0000000d-0000-0000-0000-000000000001","phase":"work","label":"Report","isRequired":false,"contentTypes":["application/pdf"],"largestBytes":1000},
        {"type":"score","id":"0000000e-0000-0000-0000-000000000001","phase":"work","label":"Tidiness","isRequired":false,"minimum":1,"maximum":5,"expected":{"minimum":3,"maximum":5}},
        {"type":"barcode","id":"0000000f-0000-0000-0000-000000000001","phase":"work","label":"Code on the filter","isRequired":false},
        {"type":"checkbox","id":"00000010-0000-0000-0000-000000000001","phase":"work","label":"Is clean","isRequired":false,
        "responsibleId":"0000032a-0000-0000-0000-000000000001","note":"Two people.","webAddress":"https://example.test/manual",
        "documentId":"00000321-0000-0000-0000-000000000001","videoId":"00000322-0000-0000-0000-000000000001","assetId":"00000334-0000-0000-0000-000000000001"},
        {"type":"checkbox","id":"00000011-0000-0000-0000-000000000001","phase":"work","label":"Is clean","isRequired":false,"responsibleRole":"facilityAdmin"}]}]}
        """;

    [Fact]
    public void TheFormatInTheStorageStaysTheSame()
    {
        var expected = JsonNode.Parse(Stored);

        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(ProcedureSamples.Write(Everything()))));
        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(ProcedureSamples.Write(ProcedureJson.Read(Stored)))));
    }

    [Theory]
    [InlineData(typeof(ProcedureField))]
    [InlineData(typeof(ProcedureCondition))]
    public void TheStoredTextHoldsEveryType(Type type) => Assert.All(
        type.GetCustomAttributes<JsonDerivedTypeAttribute>(),
        derived => Assert.Contains($"\"type\":\"{derived.TypeDiscriminator}\"", Stored, StringComparison.Ordinal));

    [Fact]
    public void EveryTypeComesBackAsItWasWritten()
    {
        var written = ProcedureSamples.Write(Everything());

        var read = ProcedureJson.Read(written);

        Assert.Equal(written, ProcedureSamples.Write(read));
        Assert.Equal(
            Everything().Sections[0].Fields.Select(field => field.GetType()),
            read.Sections[0].Fields.Select(field => field.GetType()));
        Assert.Contains("Şalteri", written, StringComparison.Ordinal);
    }

    [Fact]
    public void TheOrderOfThePropertiesDoesNotMatter()
    {
        var written = ProcedureSamples.Write(Everything());

        var sorted = Reverse(JsonNode.Parse(written)!).ToJsonString();

        Assert.NotEqual(written, sorted);
        Assert.Equal(written, ProcedureSamples.Write(ProcedureJson.Read(sorted)));
    }

    /// <summary>They came later. A definition without them is written as before, and format 1 stays.</summary>
    [Fact]
    public void TheCodeAndTheNumberOfASectionAreKept()
    {
        var plain = Define(Text(1));
        var printed = plain with { Sections = [plain.Sections[0] with { Code = "F-7", Number = "3.1" }] };

        var read = ProcedureJson.Read(ProcedureSamples.Write(printed)).Sections[0];

        Assert.Equal(("F-7", "3.1"), (read.Code, read.Number));
        Assert.Null(ProcedureJson.Read(Stored).Sections[0].Code);
        Assert.DoesNotContain("\"number\":", ProcedureSamples.Write(plain), StringComparison.Ordinal);
    }

    /// <summary>They came later too, so a definition from before them has to come back without them.</summary>
    [Fact]
    public void AStepWithoutContentsIsWrittenAsBefore()
    {
        var written = JsonNode.Parse(ProcedureSamples.Write(Define(Text(1))))!["sections"]![0]!["fields"]![0]!.AsObject();

        Assert.Equal(["id", "isRequired", "label", "phase", "type"], written.Select(property => property.Key).Order());
    }

    /// <summary>What publishing writes without a second check is what the check would have written.</summary>
    [Fact]
    public void ACheckedProcedureIsWrittenLikeItsDefinition()
    {
        var procedure = ProcedureSamples.Check(Text(1), Single(2));

        Assert.Equal(ProcedureSamples.Write(procedure.Definition), ProcedureJson.Write(procedure));
    }

    [Fact]
    public void ADraftWithFaultsCanBeStored()
    {
        var draft = Define(Text(1) with { Label = "", VisibleWhen = Answered(1) });

        var read = ProcedureJson.Read(ProcedureSamples.Write(draft));

        Assert.NotEmpty(ProcedureCheck.FindFaults(draft));
        Assert.Equal(ProcedureCheck.FindFaults(draft).AsEnumerable(), ProcedureCheck.FindFaults(read));
    }

    [Fact]
    public void TheSampleIsRead() => Assert.IsType<SingleChoiceField>(Assert.Single(ProcedureJson.Read(Sample).Sections[0].Fields));

    [Theory]
    [InlineData("\"singleChoice\"", "\"slider\"")]
    [InlineData("\"type\":\"singleChoice\",", "")]
    [InlineData("\"phase\":\"work\"", "\"phase\":\"work\",\"colour\":\"red\"")]
    [InlineData("\"title\":\"Filter\"", "\"title\":\"Filter\",\"colour\":\"red\"")]
    [InlineData("\"format\":1", "\"format\":1,\"colour\":\"red\"")]
    [InlineData("\"format\":1", "\"format\":2")]
    [InlineData("\"format\":1,", "")]
    [InlineData("\"phase\":\"work\"", "\"phase\":\"later\"")]
    [InlineData("\"phase\":\"work\"", "\"phase\":1")]
    [InlineData("\"phase\":\"work\"", "\"phase\":\"1\"")]
    [InlineData("\"phase\":\"work\"", "\"phase\":\"Work\"")]
    [InlineData("\"phase\":\"work\"", "\"phase\":\"start, work\"")]
    [InlineData("\"phase\":\"work\"", "\"phase\":\"work, handOver\"")]
    [InlineData("\"phase\":\"work\",", "")]
    [InlineData("\"phase\":\"work\"", "\"phase\":\"work\",\"responsibleRole\":\"Planner\"")]
    [InlineData("\"phase\":\"work\"", "\"phase\":\"work\",\"responsibleRole\":2")]
    [InlineData("\"phase\":\"work\"", "\"phase\":\"work\",\"responsibleRole\":\"owner\"")]
    [InlineData("\"phase\":\"work\"", "\"phase\":\"work\",\"documentId\":\"a\"")]
    [InlineData("\"label\":\"Colour\"", "\"label\":null")]
    [InlineData("\"label\":\"Colour\"", "\"label\":\"Colour\",\"label\":\"Color\"")]
    [InlineData("\"label\":\"Colour\"", "\"Label\":\"Colour\"")]
    [InlineData("\"label\":\"Grey\"}", "\"label\":\"Grey\"},null")]
    public void WhateverIsNotKnownIsRefused(string known, string changed)
    {
        var json = Sample.Replace(known, changed, StringComparison.Ordinal);

        Assert.NotEqual(Sample, json);
        Assert.ThrowsAny<JsonException>(() => ProcedureJson.Read(json));
    }

    [Fact]
    public void ATextThatIsTooLongIsNotRead() => Assert.ThrowsAny<JsonException>(
        () => ProcedureJson.Read(Sample + new string(' ', 2 * ProcedureLimits.LongestDefinition)));

    [Fact]
    public void AConditionOfTheDeepestLevelComesBack()
    {
        var condition = Enumerable.Range(1, ProcedureLimits.DeepestCondition - 1)
            .Aggregate((ProcedureCondition)Has(1, FirstOption), (inner, _) => All(inner));
        var definition = Define(Single(1), Text(2) with { VisibleWhen = condition });
        Assert.Empty(ProcedureCheck.FindFaults(definition));

        var written = ProcedureSamples.Write(definition);

        Assert.Equal(written, ProcedureSamples.Write(ProcedureJson.Read(written)));
    }

    /// <summary>The interface writes with the options of the API, and a client sends the same definition back.</summary>
    [Fact]
    public async Task WhatTheInterfaceGivesCanBeSentBack()
    {
        var condition = Enumerable.Range(1, ProcedureLimits.DeepestCondition - 1)
            .Aggregate((ProcedureCondition)Has(1, FirstOption), (inner, _) => All(inner));
        foreach (var definition in new[] { Everything(), Define(Single(1), Text(2) with { VisibleWhen = condition }) })
        {
            var sent = JsonSerializer.SerializeToUtf8Bytes(new ProcedureDraftChange(4, definition), Interface);

            var read = await ReadAsync<ProcedureDraftChange>(sent);

            Assert.Equal(4, read.Version);
            Assert.Equal(ProcedureSamples.Write(definition), ProcedureSamples.Write(read.Definition));
        }
    }

    /// <summary>A version from before the weights is written as it was, so its stored text does not change.</summary>
    /// <summary>A version from before stays byte for byte the same.</summary>
    [Fact]
    public void TheLastControlIsWrittenOnlyWhereItIsAskedFor()
    {
        var asking = ProcedureSamples.Write(Define(YesNo(3)) with { LastControlProcedureId = Id(830) });

        Assert.Equal(Id(830), ProcedureJson.Read(asking).LastControlProcedureId);
        Assert.Null(ProcedureJson.Read(Stored).LastControlProcedureId);
        Assert.DoesNotContain("lastControlProcedureId", ProcedureSamples.Write(Define(YesNo(3))), StringComparison.Ordinal);
    }

    [Fact]
    public void MarksAreWrittenOnlyWhereTheyWereSet()
    {
        var marked = ProcedureSamples.Write(Define(
            YesNo(3) with { MayBeNotApplicable = true, Weight = 5, IsCritical = true, NeedsPhotoOnFailure = true }));
        var plain = ProcedureSamples.Write(Define(YesNo(3)));

        Assert.Equal(marked, ProcedureSamples.Write(ProcedureJson.Read(marked)));
        foreach (var name in new[] { "mayBeNotApplicable", "weight", "isCritical", "needsPhotoOnFailure" })
        {
            Assert.Contains($"\"{name}\"", marked, StringComparison.Ordinal);
            Assert.DoesNotContain($"\"{name}\"", plain, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AStoredAnswerIsReadBackAsItWas()
    {
        ProcedureAnswer[] answers =
        [
            new PlaceAnswer(Id(5), 41.0082m, 28.9784m, 12.5m), new NumberAnswer(Id(2), 1.50m),
            new NotApplicableAnswer(Id(9), "Gone"),
        ];

        Assert.Equal(answers, answers.Select(answer => ProcedureJson.ReadAnswer(ProcedureJson.WriteAnswer(answer))));
    }

    [Fact]
    public async Task EveryKindOfAnswerIsReadFromARequest()
    {
        ProcedureAnswer[] answers =
        [
            new TextAnswer(Id(1), "Clean"), new NumberAnswer(Id(2), 1.5m), new BooleanAnswer(Id(3), false),
            new DateAnswer(Id(4), new DateOnly(2026, 12, 26)), new PlaceAnswer(Id(5), 41, 29),
            new FileAnswer(Id(6), Id(7), "image/jpeg", 10), new NotApplicableAnswer(Id(9), "Gone"),
            new ChoiceAnswer(Id(8), [FirstOption]),
        ];

        var read = await ReadAsync<ProcedurePreview>(
            JsonSerializer.SerializeToUtf8Bytes(new ProcedurePreview([.. answers]), Interface));

        Assert.Equal(answers[..^1], read.Answers.AsEnumerable().SkipLast(1));
        Assert.Equal([FirstOption], Assert.IsType<ChoiceAnswer>(read.Answers[^1]).OptionIds.AsEnumerable());
        Assert.Equal(
            typeof(ProcedureAnswer).Assembly.GetTypes().Where(type => type.IsSubclassOf(typeof(ProcedureAnswer))).Count(),
            answers.Length);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"answers":null}""")]
    [InlineData("""{"answers":[],"more":1}""")]
    [InlineData("""{"answers":[],"answers":[]}""")]
    [InlineData("""{"answers":[{"fieldId":"00000001-0000-0000-0000-000000000001","value":true}]}""")]
    [InlineData("""{"answers":[{"type":"boolean","fieldId":"00000001-0000-0000-0000-000000000001"}]}""")]
    [InlineData("""{"answers":[{"type":"boolean","fieldId":"00000001-0000-0000-0000-000000000001","value":"true"}]}""")]
    [InlineData("""{"answers":[{"type":"text","fieldId":"00000001-0000-0000-0000-000000000001","value":null}]}""")]
    public async Task ARequestThatDoesNotFitIsRefused(string body) =>
        await Assert.ThrowsAnyAsync<JsonException>(() => ReadAsync<ProcedurePreview>(Encoding.UTF8.GetBytes(body)));

    [Fact]
    public void ADraftThatCannotBeReadAgainIsRefusedBeforeItIsStored()
    {
        var tooDeep = Enumerable.Range(1, 40).Aggregate((ProcedureCondition)Answered(1), (inner, _) => All(inner));
        var tooMany = Enumerable.Repeat<ProcedureCondition>(Answered(1), ProcedureLimits.MostConditionParts);

        AssertRefused(ProcedureFaultKind.ConditionTooLarge, Text(1), Text(2) with { VisibleWhen = All([.. tooMany]) });
        AssertRefused(ProcedureFaultKind.ConditionTooDeep, Text(1), Text(2) with { VisibleWhen = tooDeep });
        AssertRefused(
            ProcedureFaultKind.TooManyOptions,
            Single(1) with { Options = [.. Enumerable.Repeat(new ChoiceOption(FirstOption, "Grey"), ProcedureLimits.MostOptions + 1)] });
        AssertRefused(ProcedureFaultKind.NoValue, Text(1), null!);
        AssertRefused(ProcedureFaultKind.NoValue, Single(1) with { Options = default });
        AssertRefused(ProcedureFaultKind.ForbiddenCharacter, Text(1) with { Label = "a\0b" });
        AssertRefused(ProcedureFaultKind.UnknownPhase, Text(1) with { Phase = (ProcedurePhase)7 });
        AssertRefused(ProcedureFaultKind.UnknownRole, Text(1) with { ResponsibleRole = (Role)99 });
        AssertRefused(
            ProcedureFaultKind.UnknownComparison,
            Number(1),
            Text(2) with { VisibleWhen = Compare(1, (NumberComparison)7, 1) });
        AssertRefused(ProcedureFaultKind.TooLarge, [.. LongTexts()]);
    }

    /// <summary>A version is only read, so nothing that it is made of may have a setter or a list that can change.</summary>
    [Fact]
    public void NothingInAPublishedVersionCanChange()
    {
        Type[] parts =
        [
            typeof(ProcedureVersion),
            typeof(CheckedProcedure),
            typeof(ProcedureDefinition),
            typeof(ProcedureSection),
            typeof(ChoiceOption),
            typeof(ExpectedRange),
            .. typeof(ProcedureField).Assembly.GetTypes().Where(
                type => type.IsAssignableTo(typeof(ProcedureField)) || type.IsAssignableTo(typeof(ProcedureCondition))),
        ];

        Assert.All(parts.SelectMany(part => part.GetProperties()), property =>
        {
            Assert.True(IsReadOnly(property), $"{property.DeclaringType!.Name}.{property.Name} can be set.");
            Assert.True(IsFixed(property.PropertyType, parts), $"{property.DeclaringType!.Name}.{property.Name} can change.");
        });
        Assert.All(parts, part => Assert.Empty(part.GetFields(BindingFlags.Instance | BindingFlags.Public)));
    }

    private static bool IsReadOnly(PropertyInfo property) => property.SetMethod is null
        || property.SetMethod.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit));

    private static bool IsFixed(Type type, Type[] parts) =>
        type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ImmutableArray<>)
            ? IsFixed(type.GetGenericArguments()[0], parts)
            : type.IsValueType || type == typeof(string) || parts.Contains(type);

    private static void AssertRefused(ProcedureFaultKind kind, params ProcedureField[] fields)
    {
        Assert.False(ProcedureJson.TryWrite(Define([.. fields]), out var json, out var faults));
        Assert.Null(json);
        Assert.Equal([kind], faults.Select(fault => fault.Kind));
    }

    /// <summary>Puts the type last, as `jsonb` can do.</summary>
    private static JsonNode Reverse(JsonNode node) => node switch
    {
        JsonObject properties => new JsonObject(properties.Reverse().Select(
            property => KeyValuePair.Create(property.Key, property.Value is null ? null : Reverse(property.Value)))),
        JsonArray items => new JsonArray([.. items.Select(item => Reverse(item!))]),
        _ => node.DeepClone(),
    };

    private static async Task<T> ReadAsync<T>(byte[] body)
        where T : class
    {
        using var stream = new MemoryStream(body);
        return await ProcedureJson.ReadRequestAsync<T>(stream, TestContext.Current.CancellationToken);
    }
}
