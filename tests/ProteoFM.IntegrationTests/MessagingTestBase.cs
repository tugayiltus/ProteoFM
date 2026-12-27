using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Two technicians who can write to each other, and helpers for conversations.</summary>
public abstract class MessagingTestBase(DatabaseFixture database) : WorkOrderTestBase(database)
{
    /// <summary>Stands nowhere but in the message.</summary>
    protected const string Words = "The spare key lies below the blue bucket.";

    protected Person Ada { get; private set; } = null!;

    protected Person Ben { get; private set; } = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        Ada = await SignInAsync("ada", Role.Technician);
        Ben = await SignInAsync("ben", Role.Technician);
    }

    protected static async Task<Guid> OpenAsync(Person from, Person with)
    {
        var opened = await from.Client.PostAsync("conversations", new { personId = with.Member });
        Assert.True(opened.Status == HttpStatusCode.OK, $"conversation: {opened.Status} {opened.Body}");
        return opened.Id;
    }

    /// <summary>Makes a department with these members, and its conversation.</summary>
    protected async Task<(Guid Department, Guid Conversation)> OpenDepartmentAsync(params Person[] members)
    {
        var created = await Admin.PostAsync(
            "departments", new { code = Guid.NewGuid().ToString("N")[..8], name = "Heating" });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        await SetDepartmentAsync(created.Id, members);
        var opened = await members[0].Client.PostAsync("conversations", new { departmentId = created.Id });
        Assert.True(opened.Status == HttpStatusCode.OK, $"conversation: {opened.Status} {opened.Body}");
        return (created.Id, opened.Id);
    }

    protected async Task SetDepartmentAsync(Guid department, params Person[] members)
    {
        var saved = await Admin.PutAsync($"departments/{department}/members", new
        {
            version = await DepartmentVersionAsync(department),
            memberIds = members.Select(person => person.Member),
        });
        Assert.True(saved.Status == HttpStatusCode.OK, $"department: {saved.Status} {saved.Body}");
    }

    protected async Task CloseDepartmentAsync(Guid department)
    {
        var closed = await Admin.PostAsync(
            $"departments/{department}/deactivate", new { version = await DepartmentVersionAsync(department) });
        Assert.True(closed.Status == HttpStatusCode.OK, $"department: {closed.Status} {closed.Body}");
    }

    protected static Task<Answer> SendAsync(
        Person from, Guid conversation, string? text = Words, Guid[]? mentions = null, Guid[]? files = null, Guid? work = null,
        string? key = null) =>
        from.Client.PostAsync(
            $"conversations/{conversation}/messages", new { text, mentions, fileIds = files, workOrderId = work },
            key ?? Guid.NewGuid().ToString());

    /// <summary>Sends a message that has to arrive, and returns its number.</summary>
    protected static async Task<long> WriteAsync(
        Person from, Guid conversation, string? text = Words, Guid[]? mentions = null, Guid[]? files = null, Guid? work = null)
    {
        var sent = await SendAsync(from, conversation, text, mentions, files, work);
        Assert.True(sent.Status == HttpStatusCode.Created, $"message: {sent.Status} {sent.Body}");
        return sent.Body.GetProperty("sequence").GetInt64();
    }

    protected static async Task<IReadOnlyList<JsonElement>> HistoryAsync(Person person, Guid conversation, string query = "") =>
        ItemsOf(await person.Client.ReadAsync($"conversations/{conversation}/messages{query}"));

    protected static IEnumerable<long> NumbersOf(IEnumerable<JsonElement> messages) =>
        messages.Select(message => message.GetProperty("sequence").GetInt64());

    protected static async Task ReadUpToAsync(Person person, Guid conversation, long sequence) =>
        Assert.Equal(
            HttpStatusCode.NoContent,
            (await person.Client.PutAsync($"conversations/{conversation}/read", new { sequence })).Status);

    /// <summary>Says for every address of a conversation that there is no such one.</summary>
    protected static async Task AssertClosedAsync(Person person, Guid conversation)
    {
        foreach (var path in new[] { "", "/messages", "/messages?after=0", "/people" })
        {
            Assert.Equal(NotFound, (await person.Client.GetAsync($"conversations/{conversation}{path}")).Refusal);
        }

        Assert.Equal(NotFound, (await SendAsync(person, conversation)).Refusal);
        Assert.Equal(
            NotFound, (await person.Client.PutAsync($"conversations/{conversation}/read", new { sequence = 0 })).Refusal);
        Assert.Equal(
            NotFound, (await person.Client.PutAsync($"conversations/{conversation}/mute", new { isMuted = true })).Refusal);
        Assert.DoesNotContain(
            ItemsOf(await person.Client.ReadAsync("conversations")), row => row.GetProperty("id").GetGuid() == conversation);
    }

    protected static async Task<Answer> UploadAsync(Person person, string type, byte[] content)
    {
        using var body = new ByteArrayContent(content) { Headers = { ContentType = new MediaTypeHeaderValue(type) } };
        return await person.Client.PostAsync("messages/files?name=note", body);
    }

    protected static async Task<Guid> UploadPdfAsync(Person person)
    {
        var file = await UploadAsync(person, "application/pdf", TestImages.Pdf);
        Assert.True(file.Status == HttpStatusCode.Created, $"file: {file.Status} {file.Body}");
        return file.Id;
    }

    /// <summary>Opens one more window of a person and follows the messages there.</summary>
    protected async Task<LiveConnection> FollowAsync(Person person)
    {
        var live = await LiveConnection.OpenAsync(Api, Organization, await Api.SignInAsync(Organization, person.Email));
        Assert.Equal((HttpStatusCode.OK, "text/event-stream"), (live.Status, live.ContentType));
        return live;
    }

    private async Task<int> DepartmentVersionAsync(Guid department) =>
        (int)(await Organization.ExecuteAsync("SELECT version FROM org.departments WHERE id = $1", department))!;
}
