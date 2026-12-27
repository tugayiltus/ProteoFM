using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>The end of a membership or of a department closes the history, the files and the open connections.</summary>
public sealed class MessageEndTests(DatabaseFixture database, StorageFixture storage)
    : MessagingTestBase(database), IClassFixture<StorageFixture>
{
    private static readonly (HttpStatusCode, string) SignInFirst = (HttpStatusCode.Unauthorized, "auth.required");

    protected override IReadOnlyDictionary<string, string?> Settings => storage.Settings;

    [Fact]
    public async Task TheEndOfTheMembershipClosesHistoryAndFiles()
    {
        var id = await OpenAsync(Ada, Ben);
        var file = await WriteWithFileAsync(id);
        Assert.Equal(TestImages.Pdf, await Ben.Client.ReadBytesAsync($"files/{file}/content"));

        await Organization.DeactivateMemberAsync(Ben.Email);

        string[] closed =
        [
            "conversations", $"conversations/{id}", $"conversations/{id}/messages?after=0", "messages/live",
            $"files/{file}/content",
        ];
        foreach (var path in closed)
        {
            Assert.Equal(SignInFirst, (await Ben.Client.GetAsync(path)).Refusal);
        }

        // The history belongs to the other person too. Nobody writes to somebody who cannot read it.
        Assert.Equal(Words, TextOf(Assert.Single(await HistoryAsync(Ada, id)), "text"));
        Assert.False((await Ada.Client.ReadAsync($"conversations/{id}")).GetProperty("canWrite").GetBoolean());
        Assert.Equal((HttpStatusCode.Conflict, "conversation.person_gone"), (await SendAsync(Ada, id)).Refusal);
        Assert.Equal([1L], NumbersOf(await HistoryAsync(Ada, id)));
    }

    [Fact]
    public async Task LeavingTheDepartmentClosesHistoryAndFiles()
    {
        var (department, id) = await OpenDepartmentAsync(Ada, Ben);
        var file = await WriteWithFileAsync(id);
        Assert.Equal(TestImages.Pdf, await Ben.Client.ReadBytesAsync($"files/{file}/content"));

        await SetDepartmentAsync(department, Ada);

        await AssertClosedAsync(Ben, id);
        Assert.Equal(NotFound, (await Ben.Client.GetAsync($"files/{file}/content")).Refusal);
        Assert.Equal(TestImages.Pdf, await Ada.Client.ReadBytesAsync($"files/{file}/content"));
    }

    [Fact]
    public async Task TheEndOfTheDepartmentClosesHistoryAndFiles()
    {
        var (department, id) = await OpenDepartmentAsync(Ada, Ben);
        var file = await WriteWithFileAsync(id);

        await CloseDepartmentAsync(department);

        foreach (var person in new[] { Ada, Ben })
        {
            await AssertClosedAsync(person, id);
            Assert.Equal(NotFound, (await person.Client.GetAsync($"files/{file}/content")).Refusal);
        }
    }

    [Fact]
    public async Task TheEndOfTheMembershipEndsAnOpenConnection()
    {
        var id = await OpenAsync(Ada, Ben);
        await WriteAsync(Ada, id);
        using var live = await FollowAsync(Ben);
        await live.WaitAsync("Position");

        await Organization.DeactivateMemberAsync(Ben.Email);

        await live.WaitAsync("Ended");
        Assert.Null(await live.ReadAsync());
    }

    [Fact]
    public async Task TheLossOfTheRightEndsAnOpenConnection()
    {
        using var live = await FollowAsync(Ben);
        await live.WaitAsync("Alive");

        await Organization.ExecuteAsync(
            "UPDATE identity.role_assignments SET role = 'Requester' WHERE membership_id = $1", Ben.Member);

        await live.WaitAsync("Ended");
        Assert.Null(await live.ReadAsync());
    }

    [Fact]
    public async Task SigningOutEndsTheConnectionOfThisWindowOnly()
    {
        using var browser = await Api.SignInAsync(Organization, Ben.Email);
        using var closing = await LiveConnection.OpenAsync(Api, Organization, browser);
        using var other = await FollowAsync(Ben);
        await closing.WaitAsync("Alive");
        await other.WaitAsync("Alive");

        using var left = await browser.PostAsync("/api/v1/auth/sign-out");

        Assert.True(left.IsSuccessStatusCode);
        await closing.WaitAsync("Ended");
        await WriteAsync(Ada, await OpenAsync(Ada, Ben));
        Assert.Equal(1L, (await WaitForMessageAsync(other)).GetProperty("lastSequence").GetInt64());
    }

    /// <summary>Nobody looks at a window that was forgotten, so its connection is no activity.</summary>
    [Fact]
    public async Task AnOpenConnectionDoesNotKeepTheSession()
    {
        using var live = await FollowAsync(Ben);
        await live.WaitAsync("Alive");

        Api.Clock.Advance(TimeSpan.FromHours(9));

        await live.WaitAsync("Ended");
    }

    [Fact]
    public async Task LeavingTheDepartmentClosesItsConversationOnAnOpenConnection()
    {
        var (department, id) = await OpenDepartmentAsync(Ada, Ben);
        var direct = await OpenAsync(Ada, Ben);
        using var live = await FollowAsync(Ben);
        await live.WaitAsync("Alive");

        await SetDepartmentAsync(department, Ada);

        Assert.Equal(id, (await live.WaitAsync("Closed")).GetProperty("conversationId").GetGuid());
        await WriteAsync(Ada, id);
        await WriteAsync(Ada, direct);

        // The rest goes on, and nothing of the closed one comes before it.
        Assert.Equal(direct, (await live.WaitAsync("Position")).GetProperty("conversationId").GetGuid());
    }

    [Fact]
    public async Task TheEndOfTheDepartmentClosesItsConversationOnAnOpenConnection()
    {
        var (department, id) = await OpenDepartmentAsync(Ada, Ben);
        using var live = await FollowAsync(Ben);
        await live.WaitAsync("Alive");

        await CloseDepartmentAsync(department);

        Assert.Equal(id, (await live.WaitAsync("Closed")).GetProperty("conversationId").GetGuid());
    }

    private static async Task<JsonElement> WaitForMessageAsync(LiveConnection live)
    {
        while (true)
        {
            var position = await live.WaitAsync("Position");
            if (position.GetProperty("lastSequence").GetInt64() > 0)
            {
                return position;
            }
        }
    }

    private async Task<Guid> WriteWithFileAsync(Guid conversation)
    {
        var file = await UploadPdfAsync(Ada);
        await WriteAsync(Ada, conversation, files: [file]);
        await Organization.PassFilesAsync();
        return file;
    }
}
