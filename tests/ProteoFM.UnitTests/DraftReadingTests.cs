using ProteoFM.Modules.Assistance;

namespace ProteoFM.UnitTests;

/// <summary>What of the answer of a server can be used. Everything else is left out (ADR-0080).</summary>
public sealed class DraftReadingTests
{
    private const string Field = "text";

    private static readonly Guid Known = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly HashSet<Guid> One = [Known];
    private static readonly string[] Answered = ["title", "symptom", "summary", "steps", "assetLabel"];
    private static readonly DraftChoices Choices = new(One, One, One, One);

    [Theory]
    [InlineData("title", " Leak ", "Leak")]
    [InlineData("assetLabel", "Press 7", "Press 7")]
    [InlineData("workTypeId", "11111111-1111-1111-1111-111111111111", "11111111-1111-1111-1111-111111111111")]
    [InlineData("priority", "High", "High")]
    [InlineData("estimateMinutes", "45", "45")]
    [InlineData("dueAt", "2026-01-02T10:00:00+02:00", "2026-01-02T08:00:00Z")]
    public void AValueThatFitsIsTaken(string name, string value, string expected)
    {
        var read = Assert.Single(Read(new DraftedField(name, value, 0.7)));

        Assert.Equal(
            new SuggestedField(name, expected, expected, Field, SuggestedBy.Machine, 0.7, IsChanged: false), read);
    }

    [Theory]
    [InlineData("rootCause", "Worn seal")]
    [InlineData("status", "Closed")]
    [InlineData("Title", "Leak")]
    [InlineData("title", "  ")]
    [InlineData("title", "a\0b")]
    [InlineData("assetId", "11111111-1111-1111-1111-111111111111")]
    [InlineData("locationId", "11111111-1111-1111-1111-111111111111")]
    [InlineData("workTypeId", "22222222-2222-2222-2222-222222222222")]
    [InlineData("categoryId", "water")]
    [InlineData("priority", "high")]
    [InlineData("priority", "4")]
    [InlineData("estimateMinutes", "0")]
    [InlineData("estimateMinutes", "1.5")]
    [InlineData("dueAt", "2025-12-31T08:00:00Z")]
    [InlineData("dueAt", "soon")]
    public void AValueThatDoesNotFitIsLeftOut(string name, string value) =>
        Assert.Empty(Read(new DraftedField(name, value, 1)));

    [Fact]
    public void TextsThatAreTooLongAreLeftOut() => Assert.Empty(Read(
        new DraftedField("title", new string('a', 201), 1), new DraftedField("summary", new string('a', 2000), 1),
        new DraftedField("steps", new string('a', 2000), 1), new DraftedField("symptom", new string('a', 4001), 1)));

    [Theory]
    [InlineData(1, DraftReading.MostConfidence)]
    [InlineData(-3, 0)]
    [InlineData(double.NaN, 0)]
    [InlineData(double.PositiveInfinity, 0)]
    public void AServerIsNeverAsSureAsAPerson(double said, double counted) =>
        Assert.Equal(counted, Assert.Single(Read(new DraftedField("title", "Leak", said))).Confidence);

    [Fact]
    public void EmptyAnswersAndEmptyPlacesAreNoError()
    {
        Assert.Empty(DraftReading.Read(new DraftAnswer(null, null), Choices, Field, Now));
        Assert.Empty(Read(null, new DraftedField(null, "x", 1), new DraftedField("title", null, 1)));
        Assert.Empty(DraftReading.Grounds(new DraftAnswer(null, null), Choices));
    }

    [Fact]
    public void TheFirstValueOfANameCounts() => Assert.Equal(
        "First", Assert.Single(Read(new DraftedField("title", "First", 1), new DraftedField("title", "Second", 1))).Value);

    [Fact]
    public void OnlyOfferedGroundsAreCited() =>
        Assert.Equal([Known], DraftReading.Grounds(new DraftAnswer(null, [Guid.NewGuid(), Known, Known]), Choices));

    [Fact]
    public void WhatAPersonOrARecordSaysIsNotOverwritten()
    {
        SuggestedField[] present =
        [
            SuggestedField.Of("title", "Guess", Field, 0.5), SuggestedField.Of("symptom", "Words", Field, 1),
            SuggestedField.Of("summary", "Guess", Field, 0.5).With("Person"),
            SuggestedField.Of("steps", (string?)null, Field, 0).With("Person").With(null),
        ];

        var merged = DraftReading.Merge(
            present,
            Read([.. Answered.Select(name => new DraftedField(name, "Server", 1))]));

        Assert.Equal(
            ["Server", "Words", "Person", null, "Server"], merged.Select(field => field.Value));
    }

    [Fact]
    public void AValueThatAPersonLeavesKeepsItsOrigin()
    {
        var field = SuggestedField.Of("title", "Leak", Field, 0.5);

        Assert.Same(field, field.With("Leak"));
        var changed = field.With("Flood");
        Assert.Equal(("Flood", "Leak", SuggestedBy.Person, 1.0, true),
            (changed.Value, changed.Proposed, changed.By, changed.Confidence, changed.IsChanged));
        Assert.False(changed.With("Leak").IsChanged);
    }

    private static IReadOnlyList<SuggestedField> Read(params DraftedField?[] fields) =>
        DraftReading.Read(new DraftAnswer(fields, []), Choices, Field, Now);
}
