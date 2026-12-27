using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Controls;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// The reminder that a certificate ends soon. Runs alone, because the worker takes the certificates and events of every
/// organization.
/// </summary>
[Collection(nameof(RunsAlone))]
public sealed class CertificateReminderTests(DatabaseFixture database) : MaintenanceTestBase(database)
{
    private const string Certificates = "certificates";

    /// <summary>How long before its end a certificate comes into the list of what ends soon.</summary>
    private const int Notice = 60;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();

        // What other tests left behind is not looked at here.
        await Organization.ExecuteAsync("UPDATE platform.outbox SET processed_at = now() WHERE processed_at IS NULL");
        await Organization.ExecuteAsync(
            "UPDATE org.certificates SET next_notice_at = NULL WHERE next_notice_at IS NOT NULL");
    }

    [Fact]
    public async Task ThePlannersAreRemindedOnceAlsoByTwoWorkers()
    {
        var until = Today.AddDays(90);
        var id = await AddAsync(until);
        await RemindAsync();
        Assert.Empty(await ToldAsync());

        await GoToAsync(At(until.AddDays(-Notice)));
        await Task.WhenAll(RemindAsync(), RemindAsync());
        await RemindAsync();

        var told = Assert.Single(await ToldAsync());
        Assert.Equal(id, told.GetProperty("certificateId").GetGuid());
        Assert.Equal("Pressure test", TextOf(told, "title"));
        Assert.DoesNotContain(
            ItemsOf(await Technician.ReadAsync("notifications")), row => TextOf(row, "kind") == "CertificateEnding");
    }

    [Fact]
    public async Task ARenewalSilencesTheOldVersionAndRemindsOfTheNewOne()
    {
        var until = Today.AddDays(90);
        var id = await AddAsync(until);
        await GoToAsync(At(until.AddDays(-Notice)));
        await RenewAsync(id, 1, until.AddDays(30));

        await RemindAsync();
        Assert.Empty(await ToldAsync());

        await GoToAsync(At(until.AddDays(30 - Notice)));
        await RemindAsync();
        Assert.Single(await ToldAsync());

        // Once more after the next renewal.
        await RenewAsync(id, 2, until.AddDays(60));
        await GoToAsync(At(until));
        await RemindAsync();
        Assert.Equal(2, (await ToldAsync()).Count);
    }

    /// <summary>The worker made the event before the renewal, and people would hear it after that.</summary>
    [Fact]
    public async Task ARenewalStopsAReminderThatIsOnItsWay()
    {
        var until = Today.AddDays(90);
        var id = await AddAsync(until);
        await GoToAsync(At(until.AddDays(-Notice)));
        await RemindAsync();
        await RenewAsync(id, 1, until.AddYears(1));

        Assert.Empty(await ToldAsync());
    }

    [Fact]
    public async Task AnEndedCertificateSendsNothing()
    {
        await AddAsync(Today.AddDays(-1));
        var until = Today.AddDays(90);
        await AddAsync(until);

        // The worker did not run for a long time.
        await GoToAsync(At(until.AddDays(1)));
        await RemindAsync();

        Assert.Empty(await ToldAsync());
        Assert.Equal(0L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.certificates WHERE tenant_id = $1 AND next_notice_at IS NOT NULL", Organization.Id));
    }

    [Fact]
    public async Task AnAssetOutOfUseIsNotRemindedOfUntilItIsBack()
    {
        var until = Today.AddDays(90);
        var id = await AddAsync(until);
        await UseAssetAsync(Pump, isActive: false);
        await GoToAsync(At(until.AddDays(-Notice)));
        await RemindAsync();
        await RemindAsync();
        Assert.Empty(await ToldAsync());

        await UseAssetAsync(Pump, isActive: true);
        await GoToAsync(At(until.AddDays(1 - Notice)));
        await RemindAsync();

        Assert.Equal(id, Assert.Single(await ToldAsync()).GetProperty("certificateId").GetGuid());
    }

    [Fact]
    public async Task TheDayIsTheOneOfTheSite()
    {
        var boiler = await AddIstanbulAssetAsync();
        const int HalfPastTen = (22 * 60) + 30;
        var utcDay = Today.AddDays(1);
        await GoToAsync(At(utcDay, HalfPastTen));
        var ended = await AddAsync(utcDay, boiler);
        var soon = await AddAsync(utcDay.AddDays(31), boiler);
        var here = await AddAsync(utcDay);
        await AddAsync(utcDay.AddDays(31));
        var coming = await AddAsync(utcDay.AddDays(90), boiler);

        Assert.Equal("Ended", TextOf(await Planner.ReadAsync($"{Certificates}/{ended}"), "state"));
        Assert.Equal("Valid", TextOf(await Planner.ReadAsync($"{Certificates}/{here}"), "state"));
        var found = ItemsOf(await Planner.ReadAsync($"{Certificates}/expiring?days=30"));
        Assert.Equal(new[] { ended, soon, here }.Order(), found.Select(row => row.GetProperty("id").GetGuid()).Order());

        // Six in the morning in Istanbul.
        Assert.Equal(At(utcDay.AddDays(90 - Notice), 3 * 60).UtcDateTime, await Organization.ExecuteAsync(
            "SELECT next_notice_at FROM org.certificates WHERE id = $1", coming));
    }

    private static object TermsOf(DateOnly until) => new
    {
        documentNumber = "A-1",
        issuer = "Test house",
        validFrom = Text(until.AddYears(-1)),
        validUntil = Text(until),
    };

    private async Task<Guid> AddAsync(DateOnly until, Guid? asset = null)
    {
        var created = await Planner.PostAsync(
            Certificates, new { assetId = asset ?? Pump, name = "Pressure test", terms = TermsOf(until) });
        Assert.True(created.Status == HttpStatusCode.Created, $"certificate: {created.Status} {created.Body}");
        return created.Id;
    }

    private async Task RenewAsync(Guid id, int version, DateOnly until)
    {
        var renewed = await Planner.PostAsync($"{Certificates}/{id}/renew", new { version, terms = TermsOf(until) });
        Assert.True(renewed.Status == HttpStatusCode.OK, $"renew: {renewed.Status} {renewed.Body}");
    }

    private async Task RemindAsync()
    {
        await using var worker = CreateWorker();
        using var logs = new LogRecorder();
        logs.Listen(worker);
        await worker.GetRequiredService<CertificateSweep>().RunAsync(Token);
        Assert.DoesNotContain(logs.Lines, line => line.Contains("could not be sent", StringComparison.Ordinal));
    }

    private async Task<IReadOnlyList<JsonElement>> ToldAsync()
    {
        await DeliverAsync();
        return [.. ItemsOf(await Planner.ReadAsync("notifications"))
            .Where(row => TextOf(row, "kind") == "CertificateEnding")];
    }
}
