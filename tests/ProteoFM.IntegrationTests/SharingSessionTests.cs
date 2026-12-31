using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Only the person starts it, only in the own shift, and it ends by itself.</summary>
public sealed class SharingSessionTests(DatabaseFixture database) : LocationSharingTestBase(database)
{
    private static readonly (HttpStatusCode, string) NotSharing = (HttpStatusCode.Conflict, "sharing.not_sharing");
    private static readonly (HttpStatusCode, string) NotOnShift = (HttpStatusCode.Conflict, "sharing.not_on_shift");
    private static readonly (HttpStatusCode, string) Outside = (HttpStatusCode.Conflict, "sharing.outside_session");

    [Fact]
    public async Task WithoutADecisionNobodyCanStart()
    {
        var ada = await SignInAsync("ada", Role.Technician);
        var shift = await AddRunningShiftAsync(ada.Member);

        var refused = await ada.Client.PostAsync($"{Own}/start", new { shiftId = shift, policyNumber = 0 });

        Assert.Equal((HttpStatusCode.Conflict, "sharing.no_policy"), refused.Refusal);
        Assert.Equal(NotSharing, (await SendAsync(ada.Client)).Refusal);
        Assert.Empty((await ada.Client.ReadAsync(Own)).GetProperty("shifts").EnumerateArray());
        Assert.Equal(0L, await CountAsync("sharing_sessions"));
    }

    [Fact]
    public async Task APersonSharesInTheOwnRunningShift()
    {
        await PublishAsync();
        var ada = await SignInAsync("ada", Role.Technician);
        var shift = await AddRunningShiftAsync(ada.Member);
        var before = await ada.Client.ReadAsync(Own);
        Assert.Equal(JsonValueKind.Null, before.GetProperty("session").ValueKind);
        var offered = Assert.Single(before.GetProperty("shifts").EnumerateArray());
        Assert.Equal(shift, offered.GetProperty("shiftId").GetGuid());

        var session = (await StartAsync(ada.Client, shift)).GetProperty("session");
        await StoreAsync(ada.Client);

        Assert.True(session.GetProperty("isThisDevice").GetBoolean());
        Assert.False(session.GetProperty("isPaused").GetBoolean());
        Assert.False(session.GetProperty("needsConsent").GetBoolean());
        Assert.Equal(offered.GetProperty("endsAt").GetDateTimeOffset(), session.GetProperty("endsAt").GetDateTimeOffset());
        Assert.NotEqual(
            JsonValueKind.Null,
            (await ada.Client.ReadAsync(Own)).GetProperty("session").GetProperty("lastPointAt").ValueKind);
        Assert.Equal(1L, await CountAsync("sharing_points"));
    }

    [Fact]
    public async Task NobodyStartsOutsideTheOwnShift()
    {
        var number = await PublishAsync();
        var ada = await SignInAsync("ada", Role.Technician);
        var ben = await SignInAsync("ben", Role.Technician);
        var shift = await AddRunningShiftAsync(ben.Member);
        var start = new { shiftId = shift, policyNumber = number };

        Assert.Equal(NotOnShift, (await ada.Client.PostAsync($"{Own}/start", start)).Refusal);
        Api.Clock.Advance(TimeSpan.FromMinutes(61));
        Assert.Equal(NotOnShift, (await ben.Client.PostAsync($"{Own}/start", start)).Refusal);
        Assert.Equal(0L, await CountAsync("sharing_sessions"));
    }

    [Fact]
    public async Task NoSampleIsTakenInABreak()
    {
        await PublishAsync();
        var ada = await SharingPersonAsync();
        await StoreAsync(ada.Client);
        Api.Clock.Advance(TimeSpan.FromMinutes(5));

        Assert.True((await TellAsync(ada.Client, "pause")).GetProperty("session").GetProperty("isPaused").GetBoolean());
        Api.Clock.Advance(TimeSpan.FromMinutes(5));
        var inBreak = Api.Clock.GetUtcNow();
        Assert.Equal((HttpStatusCode.Conflict, "sharing.paused"), (await SendAsync(ada.Client)).Refusal);

        Api.Clock.Advance(TimeSpan.FromMinutes(5));
        await TellAsync(ada.Client, "resume");

        // The device kept a position from the break and sends it late.
        Assert.Equal(Outside, (await SendAsync(ada.Client, inBreak)).Refusal);
        Assert.Equal(1L, await CountAsync("sharing_points"));
        await StoreAsync(ada.Client);
    }

    [Fact]
    public async Task NoSampleIsTakenAfterTheShift()
    {
        await PublishAsync();
        var ada = await SharingPersonAsync();
        Api.Clock.Advance(TimeSpan.FromMinutes(61));

        Assert.Equal(NotSharing, (await SendAsync(ada.Client)).Refusal);
        Assert.Equal(NotSharing, (await SendAsync(ada.Client, Api.Clock.GetUtcNow().AddMinutes(-30))).Refusal);
        Assert.Equal(JsonValueKind.Null, (await ada.Client.ReadAsync(Own)).GetProperty("session").ValueKind);
        Assert.Equal(0L, await CountAsync("sharing_points"));
    }

    [Fact]
    public async Task NoSampleIsTakenAfterTheMembershipEnded()
    {
        await PublishAsync();
        var ada = await SharingPersonAsync();
        await StoreAsync(ada.Client);
        Api.Clock.Advance(TimeSpan.FromMinutes(5));

        var closed = await Admin.PostAsync(
            $"members/{ada.Member}/deactivate", new { version = await MemberVersionAsync(ada.Member) });
        Assert.True(closed.Status is HttpStatusCode.OK or HttpStatusCode.NoContent, $"{closed.Status} {closed.Body}");

        Assert.NotEqual(HttpStatusCode.OK, (await SendAsync(ada.Client)).Status);
        Assert.Equal(1L, await CountAsync("sharing_points"));
    }

    [Fact]
    public async Task NoSampleIsTakenAfterThePersonLeftTheSite()
    {
        await PublishAsync();
        var ada = await SharingPersonAsync();

        await Organization.ExecuteAsync(
            "UPDATE identity.role_assignments SET role = 'Requester' WHERE membership_id = $1", ada.Member);

        Assert.Equal(NotSharing, (await SendAsync(ada.Client)).Refusal);
        Assert.Equal(0L, await CountAsync("sharing_points"));
    }

    [Fact]
    public async Task AnAbsenceEndsIt()
    {
        await PublishAsync();
        var ada = await SharingPersonAsync();
        var now = Api.Clock.GetUtcNow();

        var absent = await Admin.PostAsync(
            $"workforce/{ada.Member}/absences", new { startsAt = now.AddMinutes(-10), endsAt = now.AddHours(2) });

        Assert.True(absent.Status is HttpStatusCode.OK or HttpStatusCode.Created, $"absence: {absent.Status} {absent.Body}");
        Assert.Equal(NotSharing, (await SendAsync(ada.Client)).Refusal);
        Assert.Empty((await ada.Client.ReadAsync(Own)).GetProperty("shifts").EnumerateArray());
    }

    [Fact]
    public async Task AnAbsenceFromAnOutsideSystemEndsIt()
    {
        await PublishAsync();
        var ada = await SharingPersonAsync();
        var now = Api.Clock.GetUtcNow();

        await OutsideStaff.SayAwayAsync(Api, Organization, Admin, ada.Member, now.AddMinutes(-10), now.AddHours(2));

        Assert.Equal(NotSharing, (await SendAsync(ada.Client)).Refusal);
        Assert.Empty((await ada.Client.ReadAsync(Own)).GetProperty("shifts").EnumerateArray());
    }

    [Fact]
    public async Task SigningOutEndsItAndANewSignInStartsAnew()
    {
        await PublishAsync();
        var shift = await AddRunningShiftAsync(await Admin.AddMemberAsync("ada", Role.Technician));
        using var browser = await Api.SignInAsync(Organization, EmailOf("ada"));
        await StartAsync(new OrganizationClient(browser, Organization), shift);

        using var left = await browser.PostAsync("/api/v1/auth/sign-out");
        Assert.True(left.IsSuccessStatusCode);
        var again = new OrganizationClient(await Api.SignInAsync(Organization, EmailOf("ada")), Organization);

        Assert.Equal(NotSharing, (await SendAsync(again)).Refusal);
        await StartAsync(again, shift);
        await StoreAsync(again);
        Assert.Equal(
            "SignedOut",
            await Organization.ExecuteAsync(
                "SELECT end_reason FROM org.sharing_sessions WHERE tenant_id = $1 AND ended_at IS NOT NULL",
                Organization.Id));
    }

    [Fact]
    public async Task OnlyTheDeviceThatStartedSendsAndEveryDeviceStops()
    {
        var number = await PublishAsync();
        var ada = await SignInAsync("ada", Role.Technician);
        var shift = await AddRunningShiftAsync(ada.Member);
        await StartAsync(ada.Client, shift);
        var other = new OrganizationClient(await Api.SignInAsync(Organization, ada.Email), Organization);

        Assert.False((await other.ReadAsync(Own)).GetProperty("session").GetProperty("isThisDevice").GetBoolean());
        Assert.Equal(NotSharing, (await SendAsync(other)).Refusal);
        Assert.Equal(
            (HttpStatusCode.Conflict, "sharing.already_sharing"),
            (await other.PostAsync($"{Own}/start", new { shiftId = shift, policyNumber = number })).Refusal);

        Assert.Equal(JsonValueKind.Null, (await TellAsync(other, "stop")).GetProperty("session").ValueKind);
        Assert.Equal(NotSharing, (await SendAsync(ada.Client)).Refusal);
        await TellAsync(ada.Client, "stop");
    }

    [Fact]
    public async Task ALatePointFromOutsideTheSessionIsRefused()
    {
        await PublishAsync();
        var early = Api.Clock.GetUtcNow();
        Api.Clock.Advance(TimeSpan.FromMinutes(2));
        var ada = await SharingPersonAsync();

        Assert.Equal(Outside, (await SendAsync(ada.Client, early)).Refusal);
        Assert.Equal(
            (HttpStatusCode.Conflict, "sharing.position_time"),
            (await SendAsync(ada.Client, Api.Clock.GetUtcNow().AddMinutes(2))).Refusal);
        Assert.Equal(0L, await CountAsync("sharing_points"));
    }

    [Fact]
    public async Task ALateOrInaccuratePointInsideTheSessionIsMarked()
    {
        await PublishAsync();
        var ada = await SharingPersonAsync();
        var start = Api.Clock.GetUtcNow();
        Api.Clock.Advance(TimeSpan.FromMinutes(20));
        await StoreAsync(ada.Client, start.AddMinutes(1));
        await StoreAsync(ada.Client, accuracyMeters: 450);

        var session = ItemsOf(await ada.Client.ReadAsync($"{Own}/sessions"))[0];
        var points = ItemsOf(await ada.Client.ReadAsync($"{Own}/sessions/{session.GetProperty("id").GetGuid()}/points"));

        Assert.Equal(2, session.GetProperty("pointCount").GetInt32());
        Assert.Equal(
            [(true, false, 12d), (false, true, 450d)],
            points.Select(point => (
                point.GetProperty("isOld").GetBoolean(), point.GetProperty("isInaccurate").GetBoolean(),
                point.GetProperty("accuracyMeters").GetDouble())));
    }

    [Fact]
    public async Task TheDeviceCannotSendMoreOftenThanTheOrganizationDecided()
    {
        await PublishAsync(samplingSeconds: 60);
        var ada = await SharingPersonAsync();
        await StoreAsync(ada.Client);
        Api.Clock.Advance(TimeSpan.FromSeconds(30));

        var early = await SendAsync(ada.Client);

        Assert.Equal(HttpStatusCode.OK, early.Status);
        Assert.False(early.Body.GetProperty("isStored").GetBoolean());
        Assert.Equal(1L, await CountAsync("sharing_points"));
    }

    [Fact]
    public async Task ANewDecisionNeedsANewConsentBeforeTheNextPoint()
    {
        await PublishAsync();
        var ada = await SharingPersonAsync();
        Api.Clock.Advance(TimeSpan.FromMinutes(2));
        var number = await PublishAsync(samplingSeconds: 30);

        Assert.Equal((HttpStatusCode.Conflict, "sharing.consent_needed"), (await SendAsync(ada.Client)).Refusal);
        Assert.True(
            (await ada.Client.ReadAsync(Own)).GetProperty("session").GetProperty("needsConsent").GetBoolean());
        Assert.Equal(
            (HttpStatusCode.Conflict, "sharing.policy_changed"),
            (await ada.Client.PostAsync($"{Own}/consent", new { policyNumber = number - 1 })).Refusal);

        var before = Api.Clock.GetUtcNow();
        Api.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(
            HttpStatusCode.OK, (await ada.Client.PostAsync($"{Own}/consent", new { policyNumber = number })).Status);

        Assert.Equal(Outside, (await SendAsync(ada.Client, before)).Refusal);
        await StoreAsync(ada.Client);
        Assert.Equal(
            2L,
            await Organization.ExecuteAsync(
                "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND action = 'sharing_session.consented'",
                Organization.Id));
    }

    [Fact]
    public async Task AWithdrawnDecisionEndsEverySession()
    {
        await PublishAsync();
        var ada = await SharingPersonAsync();
        await WithdrawAsync();

        Assert.Equal(NotSharing, (await SendAsync(ada.Client)).Refusal);

        // A later decision does not bring the session back.
        await PublishAsync();
        Assert.Equal(NotSharing, (await SendAsync(ada.Client)).Refusal);
        Assert.Equal(0L, await CountAsync("sharing_points"));
    }

    [Fact]
    public async Task AShorterRetentionCountsForThePointsThatExist()
    {
        await PublishAsync(retentionHours: 24);
        var ada = await SharingPersonAsync();
        await StoreAsync(ada.Client);

        await PublishAsync(retentionHours: 2);
        Assert.Equal(2d, await HoursKeptAsync());

        await PublishAsync(retentionHours: 48);
        Assert.Equal(2d, await HoursKeptAsync());
    }

    [Fact]
    public async Task NobodyReadsTheTrackOfAnotherPerson()
    {
        await PublishAsync();
        var ada = await SharingPersonAsync();
        await StoreAsync(ada.Client);
        var session = ItemsOf(await ada.Client.ReadAsync($"{Own}/sessions"))[0].GetProperty("id").GetGuid();

        Assert.Equal(NotFound, (await Admin.GetAsync($"{Own}/sessions/{session}/points")).Refusal);
        Assert.Empty(ItemsOf(await Admin.ReadAsync($"{Own}/sessions")));
    }

    private async Task<object?> HoursKeptAsync() => await Organization.ExecuteAsync(
        "SELECT (extract(epoch FROM keep_until - measured_at) / 3600)::float8 FROM org.sharing_points WHERE tenant_id = $1",
        Organization.Id);
}
