using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>What stays of a person in the messages after their personal data was cleared (ADR-0025, ADR-0062).</summary>
public sealed class MessagePersonalDataTests(DatabaseFixture database, StorageFixture storage)
    : MessagingTestBase(database), IClassFixture<StorageFixture>
{
    protected override IReadOnlyDictionary<string, string?> Settings => storage.Settings;

    [Fact]
    public async Task ClearingKeepsTheMessagesWithoutTheName()
    {
        var id = await OpenAsync(Ada, Ben);
        var (sent, unsent) = (await UploadPdfAsync(Ada), await UploadPdfAsync(Ada));
        await WriteAsync(Ada, id, files: [sent]);
        await WriteAsync(Ben, id, "Thank you.", mentions: [Ada.Member]);
        await Organization.ExecuteAsync(
            "INSERT INTO org.presences (tenant_id, user_id, last_seen_at) "
            + "SELECT tenant_id, user_id, now() FROM identity.memberships WHERE id = $1", Ada.Member);
        using var browser = await Api.SignInAsync(Organization, Ada.Email);
        var confirmation = new Credentials(TestOrganization.Password, null, null);
        var asked = await OrganizationClient.AnswerAsync(
            browser.PostAsync("/api/v1/profile/data-requests", new { kind = "Deletion", confirmation }));
        Assert.Equal(HttpStatusCode.Created, asked.Status);

        // The data is cleared when the membership is over and the request is approved.
        using var left = await browser.PostAsync("/api/v1/profile/leave", confirmation);
        Assert.Equal(HttpStatusCode.NoContent, left.StatusCode);
        Assert.Equal((1L, 1L), (await CountAsync("org.conversation_receipts"), await CountAsync("org.presences")));

        var approved = await Admin.PostAsync(
            $"personal-data-requests/{asked.Id}/approve", new { reason = "Because.", version = 1 });

        Assert.True(approved.Status == HttpStatusCode.OK, $"approval: {approved.Status} {approved.Body}");
        Assert.Equal((0L, 0L), (await CountAsync("org.conversation_receipts"), await CountAsync("org.presences")));
        Assert.Equal(1L, await Organization.ExecuteAsync("SELECT count(*) FROM org.files WHERE id = $1", sent));
        Assert.Equal(0L, await Organization.ExecuteAsync("SELECT count(*) FROM org.files WHERE id = $1", unsent));
        var answer = await Ben.Client.GetAsync($"conversations/{id}/messages");
        var history = ItemsOf(answer.Body);
        Assert.Equal([Words, "Thank you."], history.Select(message => TextOf(message, "text")));
        var neutral = $"#{Ada.Member.ToString()[^8..]}";
        Assert.Equal([neutral, Ben.Email], history.Select(message => TextOf(message, "authorName")));
        Assert.DoesNotContain(Ada.Email, answer.Body.GetRawText(), StringComparison.Ordinal);
        Assert.Equal(neutral, TextOf(await Ben.Client.ReadAsync($"conversations/{id}"), "name"));
        Assert.Equal((HttpStatusCode.Conflict, "conversation.person_gone"), (await SendAsync(Ben, id)).Refusal);
    }

    private async Task<long> CountAsync(string table) => (long)(await Organization.ExecuteAsync(
        $"SELECT count(*) FROM {table} WHERE tenant_id = $1 "
        + "AND user_id = (SELECT user_id FROM identity.memberships WHERE id = $2)", Organization.Id, Ada.Member))!;
}
