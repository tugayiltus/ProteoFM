using System.Net;
using System.Net.Http.Headers;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Photos that answer a question of a form: who may use them, and who reads them.</summary>
public sealed class RequestAnswerFileTests(DatabaseFixture database, StorageFixture storage)
    : CatalogTestBase(database), IClassFixture<StorageFixture>
{
    private const string NotSupported = "not_supported";
    private const int MostUnused = 10;
    private static readonly string[] ContentTypes = ["image/jpeg"];
    private readonly Guid photo = Guid.NewGuid();
    private Guid version;

    protected override IReadOnlyDictionary<string, string?> Settings => storage.Settings;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        version = await VersionOfAsync(await AddServiceAsync("Terminal fault", PhotoForm("Photo of the screen")));
    }

    [Fact]
    public async Task APhotoAnswersOneRequestOfItsOwner()
    {
        var other = await SignInAsync("other", Role.Requester);
        var file = (await UploadAsync(Requester.Client)).Id;

        Assert.Equal(NotSupported, CodeOf(await SendAsync(other.Client, file), photo));
        Assert.Equal(NotSupported, CodeOf(await SendAsync(Requester.Client, Guid.NewGuid()), photo));
        Assert.Equal(NotFound, (await other.Client.GetAsync($"files/{file}/content")).Refusal);
        Assert.Equal(NotFound, (await Admin.GetAsync($"files/{file}/content")).Refusal);
        Assert.Equal(NotFound, (await other.Client.DeleteAsync($"files/{file}")).Refusal);

        var sent = await SendAsync(Requester.Client, file);
        Assert.Equal(HttpStatusCode.Created, sent.Status);
        Assert.Equal(["Photo of the screen"], LabelsOf(sent.Body));
        Assert.Equal(NotSupported, CodeOf(await SendAsync(Requester.Client, file), photo));
    }

    [Fact]
    public async Task TwoRequestsAtTheSameMomentDoNotShareAPhoto()
    {
        var file = (await UploadAsync(Requester.Client)).Id;

        var sent = await Task.WhenAll(SendAsync(Requester.Client, file), SendAsync(Requester.Client, file));

        Assert.Single(sent, answer => answer.Status == HttpStatusCode.Created);
        Assert.Equal(
            (HttpStatusCode.BadRequest, "validation.failed"),
            Assert.Single(sent, answer => answer.Status != HttpStatusCode.Created).Refusal);
        Assert.Single(ItemsOf(await Requester.Client.ReadAsync("requests/mine")));
    }

    [Fact]
    public async Task TheOldestUnusedPhotoGivesWay()
    {
        var sent = new List<Guid>();
        for (var number = 0; number <= MostUnused; number++)
        {
            var file = await UploadAsync(Requester.Client);
            Assert.Equal(HttpStatusCode.Created, file.Status);
            sent.Add(file.Id);
        }

        Assert.Equal(10L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.files WHERE tenant_id = $1 AND purpose = 'Answer'", Organization.Id));
        Assert.Equal((0L, 1L), (await CountAsync(sent[0]), await RemovalsAsync(sent[0])));
        Assert.Equal((1L, 0L), (await CountAsync(sent[1]), await RemovalsAsync(sent[1])));
        Assert.Equal(1L, await CountAsync(sent[^1]));
    }

    [Fact]
    public async Task APhotoThatARequestTakesAtThisMomentStays()
    {
        var file = (await UploadAsync(Requester.Client)).Id;
        var request = (await SendAsync(Requester.Client, (await UploadAsync(Requester.Client)).Id)).Id;
        await using var held = await HeldOrganization.HoldRecordAsync(
            Database, Organization, "UPDATE org.files SET purpose = 'Request', work_order_id = $2 WHERE id = $1", file, request);

        var deleting = Requester.Client.DeleteAsync($"files/{file}");
        await held.CommitWhenBlockedAsync();

        Assert.Equal(NotFound, (await deleting).Refusal);
        Assert.Equal((1L, 0L), (await CountAsync(file), await RemovalsAsync(file)));
        Assert.Equal(0L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE action = 'request.answer_file_deleted' AND subject_id = $1", file));
    }

    [Fact]
    public async Task AnUploadTakesItsKeyBeforeTheLockOfThePerson()
    {
        await using var blocker = await DatabaseFixture.OpenAsync(Database.SuperuserConnection);
        await using var transaction = await blocker.BeginTransactionAsync(Token);
        await using var hold = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended('answer-files:' || $1 || ':' || u.id, 0)) "
            + "FROM identity.users u WHERE u.email = $2", blocker);
        hold.Parameters.AddWithValue(Organization.Id.ToString());
        hold.Parameters.AddWithValue(Requester.Email);
        await hold.ExecuteNonQueryAsync(Token);

        var uploading = UploadAsync(Requester.Client, "one-photo");
        Assert.Equal(1L, await LocksOfWaitingAsync(blocker));
        await transaction.CommitAsync(Token);

        Assert.Equal(HttpStatusCode.Created, (await uploading).Status);
        Assert.Equal((HttpStatusCode.Conflict, "idempotency.replayed"), (await UploadAsync(Requester.Client, "one-photo")).Refusal);
    }

    [Fact]
    public async Task TheSupportCategoryDoesNotOpenADocumentOfASensitiveOne()
    {
        var handler = await SignInAsync("handler", Role.Planner);
        var support = await SignInAsync("support", Role.Planner);
        var personal = await AddCategoryAsync("Personal");
        Assert.Equal(
            HttpStatusCode.OK, (await MakeSensitiveAsync(personal, await CreateTeamAsync(handler.Member))).Status);
        var closed = await VersionOfAsync(await AddServiceAsync("Certificate", PhotoForm("Document"), personal));
        var open = (await UploadAsync(Requester.Client)).Id;
        var secret = (await UploadAsync(Requester.Client)).Id;
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(Requester.Client, open)).Status);
        var sent = await SendAsync(Requester.Client, secret, closed, personal);
        Assert.Equal(HttpStatusCode.Created, sent.Status);
        await Organization.PassFilesAsync();

        Assert.Equal(HttpStatusCode.OK, await StatusOfAsync(support.Email, open));
        Assert.Equal(HttpStatusCode.NotFound, await StatusOfAsync(support.Email, secret));
        Assert.Equal(HttpStatusCode.NotFound, await StatusOfAsync(Organization.AdminEmail, secret));
        Assert.Equal(HttpStatusCode.OK, await StatusOfAsync(handler.Email, secret));
        Assert.Equal(HttpStatusCode.OK, await StatusOfAsync(Requester.Email, secret));
        Assert.Equal(NotFound, (await support.Client.GetAsync($"work-orders/{sent.Id}/files")).Refusal);
    }

    private object PhotoForm(string label) => FormOf(new
    {
        type = "photo",
        id = photo,
        phase = "Start",
        label,
        isRequired = true,
        contentTypes = ContentTypes,
        largestBytes = 5_000_000,
    });

    private static Task<Answer> UploadAsync(OrganizationClient person, string? key = null) => person.PostAsync(
        "request-catalog/files?name=photo",
        new ByteArrayContent(TestImages.Photo()) { Headers = { ContentType = new MediaTypeHeaderValue("image/jpeg") } }, key);

    /// <summary>Waits until a request needs the lock of this connection.</summary>
    /// <returns>The advisory locks that the request already has.</returns>
    private static async Task<long> LocksOfWaitingAsync(NpgsqlConnection blocker)
    {
        await using var command = new NpgsqlCommand(
            """
            SELECT count(own.pid) FROM pg_locks waiting
            LEFT JOIN pg_locks own ON own.pid = waiting.pid AND own.locktype = 'advisory' AND own.granted
            WHERE waiting.locktype = 'advisory' AND NOT waiting.granted
                AND pg_backend_pid() = ANY(pg_blocking_pids(waiting.pid))
            GROUP BY waiting.pid
            """, blocker);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        while (true)
        {
            if (await command.ExecuteScalarAsync(limit.Token) is long count)
            {
                return count;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), limit.Token);
        }
    }

    private Task<object?> CountAsync(Guid file) =>
        Organization.ExecuteAsync("SELECT count(*) FROM org.files WHERE id = $1", file);

    /// <summary>How often the worker is told to delete the content.</summary>
    private Task<object?> RemovalsAsync(Guid file) => Organization.ExecuteAsync(
        "SELECT count(*) FROM platform.outbox WHERE type = 'file.deleted' AND deduplication_key = $1", $"{file}");

    private Task<Answer> SendAsync(OrganizationClient person, Guid file, Guid? form = null, Guid? category = null) =>
        AskAsync(person, form ?? version, [new { fieldId = photo, fileId = file }], category);

    private async Task<HttpStatusCode> StatusOfAsync(string email, Guid file)
    {
        using var browser = await Api.SignInAsync(Organization, email);
        using var response = await browser.GetAsync($"/api/v1/orgs/{Organization.Id}/files/{file}/content");
        return response.StatusCode;
    }
}
