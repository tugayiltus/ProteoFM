using System.Text.Json;
using System.Text.Json.Nodes;
using ProteoFM.Modules.Procedures;
using static ProteoFM.UnitTests.ProcedureSamples;

namespace ProteoFM.UnitTests;

public sealed class ProcedureJsonTests
{
    private const string Sample =
        """
        {"format":1,"sections":[{"id":"00000001-0000-0000-0000-000000000001","title":"Filter","fields":[
        {"type":"singleChoice","id":"00000002-0000-0000-0000-000000000001","phase":"work","label":"Colour",
        "options":[{"id":"00000003-0000-0000-0000-000000000001","label":"Grey"}]}]}]}
        """;

    [Fact]
    public void EveryTypeComesBackAsItWasWritten()
    {
        var written = ProcedureJson.Write(Everything());

        var read = ProcedureJson.Read(written);

        Assert.Equal(written, ProcedureJson.Write(read));
        Assert.Equal(
            Everything().Sections[0].Fields.Select(field => field.GetType()),
            read.Sections[0].Fields.Select(field => field.GetType()));
        Assert.Contains("Şalteri", written, StringComparison.Ordinal);
    }

    [Fact]
    public void TheOrderOfThePropertiesDoesNotMatter()
    {
        var written = ProcedureJson.Write(Everything());

        var sorted = Reverse(JsonNode.Parse(written)!).ToJsonString();

        Assert.NotEqual(written, sorted);
        Assert.Equal(written, ProcedureJson.Write(ProcedureJson.Read(sorted)));
    }

    [Fact]
    public void ADraftWithFaultsCanBeStored()
    {
        var draft = Define(Text(1) with { Label = "", VisibleWhen = Answered(1) });

        var read = ProcedureJson.Read(ProcedureJson.Write(draft));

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
    [InlineData("\"phase\":\"work\",", "")]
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
    public void APublishedVersionKeepsItsContent()
    {
        var first = new ProcedureVersion(Id(500), 1, Check(Text(1)));

        var second = new ProcedureVersion(Id(500), 2, Check([.. first.Procedure.Definition.Sections[0].Fields, Text(2)]));

        Assert.Single(first.Procedure.Definition.Sections[0].Fields);
        Assert.Equal(2, second.Procedure.Definition.Sections[0].Fields.Length);
        Assert.All(
            typeof(ProcedureVersion).GetProperties().Concat(typeof(CheckedProcedure).GetProperties()),
            property => Assert.False(property.CanWrite));
    }

    /// <summary>Puts the type last, as `jsonb` can do.</summary>
    private static JsonNode Reverse(JsonNode node) => node switch
    {
        JsonObject properties => new JsonObject(properties.Reverse().Select(
            property => KeyValuePair.Create(property.Key, property.Value is null ? null : Reverse(property.Value)))),
        JsonArray items => new JsonArray([.. items.Select(item => Reverse(item!))]),
        _ => node.DeepClone(),
    };
}
