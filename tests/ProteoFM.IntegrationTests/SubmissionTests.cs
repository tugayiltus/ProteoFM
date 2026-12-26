using System.Net;
using System.Net.Http.Headers;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class SubmissionTests(DatabaseFixture database, StorageFixture storage)
    : IClassFixture<StorageFixture>, IAsyncLifetime
{
    private static readonly (HttpStatusCode, string) NotFound = (HttpStatusCode.NotFound, "not_found");
    private static readonly (HttpStatusCode, string) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");
    private static readonly (HttpStatusCode, string) WrongStatus = (HttpStatusCode.Conflict, "work_order.wrong_status");

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private ApiHost api = null!;
    private TestOrganization organization = null!;
    private OrganizationClient admin = null!;
    private OrganizationClient technician = null!;
    private Guid member;
    private Guid workType;

    public async ValueTask InitializeAsync()
    {
        api = new ApiHost(database, keys) { Settings = storage.Settings };
        organization = await TestOrganization.CreateAsync(database);
        admin = new OrganizationClient(await api.SignInAsync(organization), organization);
        workType = (Guid)(await organization.ExecuteAsync(
            "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = 'corrective'", organization.Id))!;
        technician = await SignInAsync("tech", Role.Technician);
        member = await admin.MemberAsync($"tech@{organization.Slug}.test");
    }

    public async ValueTask DisposeAsync()
    {
        await api.DisposeAsync();
        Directory.Delete(keys, recursive: true);
    }

    [Fact]
    public async Task WorkWithoutACategoryNeedsOnlyTheSolution()
    {
        var id = await StartedAsync(category: null);

        var empty = await SubmitAsync(id, solution: " ");
        var done = await SubmitAsync(id, solution: " Seal replaced. ");

        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), empty.Refusal);
        Assert.Equal(HttpStatusCode.OK, done.Status);
        Assert.Equal("PendingReview", done.Body.GetProperty("status").GetString());
        Assert.Equal("Seal replaced.", done.Body.GetProperty("solution").GetString());
        Assert.Equal(0, await CountAsync("org.time_entries", "work_order_id = $1 AND ended_at IS NULL", id));
        Assert.Equal(WrongStatus, (await SubmitAsync(id)).Refusal);
    }

    [Fact]
    public async Task EachMissingRequirementIsNamed()
    {
        var category = await CategoryAsync(requiresPhoto: true, requiresClosureCode: true, leastMinutes: 10);
        var id = await StartedAsync(category);
        var code = await CodeAsync("Repaired");

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "work_order.photo_required"), (await SubmitAsync(id)).Refusal);
        Assert.Equal(HttpStatusCode.Created, (await UploadAsync(technician, id)).Status);
        Assert.Equal(
            (HttpStatusCode.UnprocessableEntity, "work_order.closure_code_required"), (await SubmitAsync(id)).Refusal);
        Assert.Equal(
            (HttpStatusCode.UnprocessableEntity, "work_order.time_required"), (await SubmitAsync(id, code)).Refusal);

        // A refused submission leaves the timer running.
        api.Clock.Advance(TimeSpan.FromMinutes(10));
        var done = await SubmitAsync(id, code);
        Assert.Equal(HttpStatusCode.OK, done.Status);
        Assert.Equal("Repaired", done.Body.GetProperty("closureCode").GetProperty("name").GetString());
    }

    [Fact]
    public async Task OnlyPhotosOfTheAssigneeInTheCurrentRoundCount()
    {
        var category = await CategoryAsync(requiresPhoto: true);
        var id = await CreateAsync(category);
        await UploadAsync(technician, id);
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        await ActAsync(id, "start");
        await UploadAsync(admin, id);
        await UploadAsync(technician, id, "application/pdf", TestImages.Pdf);
        Assert.Equal(HttpStatusCode.Created, (await UploadAsync(technician, id, "audio/ogg", TestImages.Sound)).Status);

        Assert.Equal("work_order.photo_required", (await SubmitAsync(id)).Refusal.Item2);

        await UploadAsync(technician, id);
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        await organization.ExecuteAsync(
            "UPDATE org.work_orders SET round_started_at = $2 WHERE id = $1", id, api.Clock.GetUtcNow());
        Assert.Equal("work_order.photo_required", (await SubmitAsync(id)).Refusal.Item2);

        await UploadAsync(technician, id);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(id)).Status);
    }

    [Fact]
    public async Task AnInactiveOrUnknownClosureCodeIsRefused()
    {
        var id = await StartedAsync(category: null);
        var code = await CodeAsync("Old");
        await admin.PostAsync($"closure-codes/{code}/deactivate", new { version = 1 });

        foreach (var wrong in new[] { code, Guid.NewGuid() })
        {
            Assert.Equal(
                (HttpStatusCode.UnprocessableEntity, "work_order.wrong_target"), (await SubmitAsync(id, wrong)).Refusal);
        }
    }

    [Fact]
    public async Task TheSameKeyDeliversOnce()
    {
        var id = await StartedAsync(category: null);
        var body = new { version = await VersionAsync(id), solution = "Done." };

        var first = await technician.PostAsync($"work-orders/{id}/submit", body, "key-1");
        var second = await technician.PostAsync($"work-orders/{id}/submit", body, "key-1");

        Assert.Equal(HttpStatusCode.OK, first.Status);
        Assert.NotEqual(WrongStatus, second.Refusal);
        Assert.Equal(1, await CountAsync(
            "platform.audit_events", "subject_id = $1 AND action = 'work_order.submitted'", id));
    }

    [Fact]
    public async Task AFileThatArrivesAfterTheDeliveryIsRefused()
    {
        var id = await StartedAsync(category: null);
        Answer? delivered = null;

        // The upload passes the first check, and the work is delivered before its content is complete.
        var late = await technician.PostAsync(
            $"work-orders/{id}/files?name=evidence", new SlowPdf(async () => delivered = await SubmitAsync(id)));

        Assert.Equal(HttpStatusCode.OK, delivered?.Status);
        Assert.Equal(WrongStatus, late.Refusal);
        Assert.Equal(0, await CountAsync("org.files", "work_order_id = $1", id));
    }

    [Fact]
    public async Task OnlyTheAssigneeSubmits()
    {
        var id = await StartedAsync(category: null);

        Assert.Equal(Forbidden, (await admin.PostAsync(
            $"work-orders/{id}/submit", new { version = await VersionAsync(id), solution = "Done." })).Refusal);
    }

    [Fact]
    public async Task WorkFilesAreOnlyForThoseWhoSeeTheWork()
    {
        var requester = await SignInAsync("asks", Role.Requester);
        var other = await SignInAsync("other", Role.Technician);
        var category = await CategoryAsync();
        var asked = await requester.PostAsync("requests", new
        {
            facilityId = organization.FacilityId,
            categoryId = category,
            title = "Leak",
            description = "Water.",
        });
        Assert.Equal(HttpStatusCode.Created, asked.Status);
        await admin.PostAsync($"work-orders/{asked.Id}/approve", new
        {
            version = 1,
            workTypeId = workType,
            priority = "Low",
            assignment = new { assigneeId = member },
        });
        var file = await UploadAsync(technician, asked.Id);
        Assert.Equal(HttpStatusCode.Created, file.Status);

        foreach (var stranger in new[] { requester, other })
        {
            AssertRefused(await stranger.GetAsync($"work-orders/{asked.Id}/files"));
            Assert.Equal(NotFound, (await stranger.GetAsync($"files/{file.Id}/content")).Refusal);
            AssertRefused(await UploadAsync(stranger, asked.Id));
        }

        Assert.Empty((await requester.ReadAsync($"requests/mine/{asked.Id}")).GetProperty("files").EnumerateArray());
        Assert.Equal(1, (await admin.ReadAsync($"work-orders/{asked.Id}/files")).GetProperty("total").GetInt32());
        Assert.Equal(NotFound, (await admin.DeleteAsync($"files/{file.Id}")).Refusal);
    }

    [Fact]
    public async Task AWorkerOfTheTeamSeesQueuedWorkButAddsNoFileBeforeTakingIt()
    {
        var team = await admin.PostAsync("teams", new { facilityId = organization.FacilityId, name = "Water" });
        await admin.PutAsync($"teams/{team.Id}/members", new { version = team.Version, memberIds = new[] { member } });
        var id = await CreateAsync(category: null, new { teamId = team.Id });

        await technician.ReadAsync($"work-orders/{id}/files");
        Assert.Equal(Forbidden, (await UploadAsync(technician, id)).Refusal);
    }

    [Fact]
    public async Task DeliveredWorkTakesNoMoreFiles()
    {
        var id = await StartedAsync(category: null);
        await SubmitAsync(id);

        Assert.Equal(WrongStatus, (await UploadAsync(technician, id)).Refusal);
    }

    [Fact]
    public async Task ClosureCodesAreManagedLikeCategories()
    {
        var created = await admin.PostAsync("closure-codes", new { name = " Repaired " });
        var twice = await admin.PostAsync("closure-codes", new { name = "Repaired" });
        var changed = await admin.PutAsync($"closure-codes/{created.Id}", new { version = 1, name = "Replaced" });
        var stale = await admin.PutAsync($"closure-codes/{created.Id}", new { version = 1, name = "X" });
        var stopped = await admin.PostAsync($"closure-codes/{created.Id}/deactivate", new { version = 2 });
        var active = await technician.ReadAsync("closure-codes?active=true");
        var again = await admin.PostAsync($"closure-codes/{created.Id}/activate", new { version = 3 });

        Assert.Equal("Repaired", created.Body.GetProperty("name").GetString());
        Assert.Equal((HttpStatusCode.Conflict, "closure_code.name_taken"), twice.Refusal);
        Assert.Equal("Replaced", changed.Body.GetProperty("name").GetString());
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), stale.Refusal);
        Assert.False(stopped.Body.GetProperty("isActive").GetBoolean());
        Assert.Equal(0, active.GetProperty("total").GetInt32());
        Assert.True(again.Body.GetProperty("isActive").GetBoolean());
        Assert.Equal(Forbidden, (await technician.PostAsync("closure-codes", new { name = "Mine" })).Refusal);
        Assert.Equal(Forbidden, (await (await SignInAsync("asks", Role.Requester)).GetAsync("closure-codes")).Refusal);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(10080, true)]
    [InlineData(10081, false)]
    public async Task TheLeastTimeOfACategoryHasLimits(int minutes, bool isAccepted)
    {
        var created = await admin.PostAsync(
            "request-categories", new { name = "Water", priority = "Low", leastMinutes = minutes });

        Assert.Equal(isAccepted ? HttpStatusCode.Created : HttpStatusCode.BadRequest, created.Status);
    }

    [Fact]
    public async Task ASoundIsKeptByWhatItIsAndNotByWhatTheSenderSays()
    {
        var id = await StartedAsync(category: null);
        var wrongType = (HttpStatusCode.BadRequest, "file.type");
        using var browser = await api.SignInAsync(organization, $"tech@{organization.Slug}.test");

        var sound = await UploadAsync(technician, id, "audio/x-wav", TestImages.Sound);
        var closed = await technician.GetAsync($"files/{sound.Id}/content");
        await organization.PassFilesAsync();
        using var opened = await browser.GetAsync($"/api/v1/orgs/{organization.Id}/files/{sound.Id}/content");

        Assert.Equal("audio/ogg", sound.Body.GetProperty("contentType").GetString());
        Assert.Equal("evidence.ogg", sound.Body.GetProperty("name").GetString());
        Assert.False(sound.Body.GetProperty("hasThumbnail").GetBoolean());
        Assert.Equal((HttpStatusCode.Conflict, "file.scan_waiting"), closed.Refusal);
        Assert.Equal(TestImages.Sound, await opened.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
        Assert.Equal("audio/ogg", opened.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", opened.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal(["nosniff"], opened.Headers.GetValues("X-Content-Type-Options"));
        Assert.True(opened.Headers.CacheControl?.NoStore);
        Assert.Equal(NotFound, (await technician.GetAsync($"files/{sound.Id}/thumbnail")).Refusal);
        var named = await UploadAsync(technician, id, "application/ogg", TestImages.Sound);
        Assert.Equal((HttpStatusCode.Created, "audio/ogg"), (named.Status, named.Body.GetProperty("contentType").GetString()));
        Assert.Equal(wrongType, (await UploadAsync(technician, id, "application/ogg", "<html>"u8.ToArray())).Refusal);
        Assert.Equal(wrongType, (await UploadAsync(technician, id, "audio/ogg", "<html>"u8.ToArray())).Refusal);
        Assert.Equal(wrongType, (await UploadAsync(technician, id, "video/ogg", TestImages.Sound)).Refusal);
        Assert.Equal(wrongType, (await UploadAsync(technician, id, "application/pdf", TestImages.Sound)).Refusal);
        Assert.Equal(
            (HttpStatusCode.RequestEntityTooLarge, "file.too_large"),
            (await UploadAsync(technician, id, "audio/ogg", new byte[FileService.LargestSize + 1])).Refusal);
    }

    private static void AssertRefused(Answer answer) =>
        Assert.True(answer.Refusal == NotFound || answer.Refusal == Forbidden, $"{answer.Refusal}");

    private static Task<Answer> UploadAsync(
        OrganizationClient person, Guid id, string type = "image/jpeg", byte[]? content = null) =>
        person.PostAsync($"work-orders/{id}/files?name=evidence", new ByteArrayContent(content ?? TestImages.Photo())
        {
            Headers = { ContentType = new MediaTypeHeaderValue(type) },
        });

    private async Task<Answer> SubmitAsync(Guid id, Guid? closureCodeId = null, string solution = "Done.") =>
        await technician.PostAsync(
            $"work-orders/{id}/submit", new { version = await VersionAsync(id), solution, closureCodeId });

    private async Task<Answer> ActAsync(Guid id, string action) =>
        await technician.PostAsync($"work-orders/{id}/{action}", new { version = await VersionAsync(id) });

    private async Task<Guid> StartedAsync(Guid? category)
    {
        var id = await CreateAsync(category);
        Assert.Equal(HttpStatusCode.OK, (await ActAsync(id, "start")).Status);
        return id;
    }

    private async Task<Guid> CreateAsync(Guid? category, object? assignment = null)
    {
        var created = await admin.PostAsync("work-orders", new
        {
            facilityId = organization.FacilityId,
            workTypeId = workType,
            categoryId = category,
            priority = "Medium",
            title = "Pump",
            description = "What has to be done.",
            assignment = assignment ?? new { assigneeId = member },
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    private async Task<Guid> CategoryAsync(
        bool requiresPhoto = false, bool requiresClosureCode = false, int? leastMinutes = null)
    {
        var created = await admin.PostAsync("request-categories", new
        {
            name = "Water",
            priority = "Low",
            requiresPhoto,
            requiresClosureCode,
            leastMinutes,
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    private async Task<Guid> CodeAsync(string name)
    {
        var created = await admin.PostAsync("closure-codes", new { name });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    private async Task<int> VersionAsync(Guid id) => (int)(await organization.ExecuteAsync(
        "SELECT version FROM org.work_orders WHERE id = $1", id))!;

    private async Task<int> CountAsync(string table, string condition, Guid id) => (int)(await organization.ExecuteAsync(
        $"SELECT count(*)::int FROM {table} WHERE {condition}", id))!;

    private async Task<OrganizationClient> SignInAsync(string name, Role role)
    {
        var email = $"{name}@{organization.Slug}.test";
        await organization.AddMemberAsync(email, role);
        return new OrganizationClient(await api.SignInAsync(organization, email), organization);
    }

    /// <summary>A PDF that lets something happen after the server has read a part of it.</summary>
    private sealed class SlowPdf : HttpContent
    {
        // More than the test server keeps unread, so that the first part is only sent once the server reads.
        private static readonly byte[] Padding = new byte[1024 * 1024];
        private readonly Func<Task> meanwhile;

        public SlowPdf(Func<Task> meanwhile)
        {
            this.meanwhile = meanwhile;
            Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        }

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            await stream.WriteAsync(TestImages.Pdf);
            await stream.WriteAsync(Padding);
            await stream.FlushAsync();
            await meanwhile();
            await stream.WriteAsync(Padding);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}
