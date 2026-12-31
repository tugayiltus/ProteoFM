using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>After a trial that leaves people reading only, no word leaves the installation any more (ADR-0080).</summary>
[Collection(nameof(RunsAlone))]
public sealed class SuggestionTrialTests(DatabaseFixture database, StorageFixture storage, MailFixture mail)
    : SuggestionTestBase(database, storage, mail), IClassFixture<StorageFixture>, IClassFixture<MailFixture>
{
    private const int Days = 30;

    private static readonly Dictionary<string, string?> ReadOnlyTrial = new()
    {
        ["Trial:Enabled"] = "true",
        ["Trial:Days"] = $"{Days}",
        ["Trial:KeepDataDays"] = "90",
        ["Trial:ContactUrl"] = "https://example.test/contact",
        ["Trial:AtEnd"] = "ReadOnly",
    };

    protected override IReadOnlyDictionary<string, string?> Settings =>
        new Dictionary<string, string?>(base.Settings.Concat(ReadOnlyTrial));

    protected override IReadOnlyDictionary<string, string?> WorkerSettings =>
        new Dictionary<string, string?>(base.WorkerSettings.Concat(ReadOnlyTrial));

    [Fact]
    public async Task WhatWaitsAtTheEndOfTheTrialIsNotSent()
    {
        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync("trials", new { })).Status);
        await TurnOnAsync();
        await SuggestAsync();
        await SpokenAsync(Planner.Client);

        Api.Clock.Advance(TimeSpan.FromDays(Days + 1));
        await DeliverAsync();

        Assert.Empty(Drafter.Calls);
        Assert.Empty(Transcriber.Calls);
        Assert.Equal(
            0L,
            await Organization.ExecuteAsync(
                "SELECT count(*) FROM org.suggestions WHERE tenant_id = $1 AND draft = 'Waiting'", Organization.Id));
    }
}
