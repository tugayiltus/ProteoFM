using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Http;
using ProteoFM.IntegrationTests.Support;
using SkiaSharp;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// An upload goes through the real client. Here the service at the other end is away, slow or lies. The tests of files
/// use the real service, which <see cref="StorageFixture"/> starts.
/// </summary>
/// <remarks>A worker of another class would try to scan these files, so they do not run at the same time.</remarks>
[Collection(nameof(SendsMail))]
public sealed class ImageServiceTests(DatabaseFixture database, StorageFixture storage)
    : IClassFixture<StorageFixture>, IAsyncLifetime
{
    private const int MostPhotos = 10;
    private const int MostWorkFiles = 100;
    private static readonly (HttpStatusCode, string?) Away = (HttpStatusCode.ServiceUnavailable, "images.unavailable");
    private static readonly (HttpStatusCode, string?) Busy = (HttpStatusCode.ServiceUnavailable, "file.busy");
    private static readonly (HttpStatusCode, string?) TooManyPhotos = (HttpStatusCode.Conflict, "request.too_many_photos");

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private FakeImageService service = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => service = await FakeImageService.StartAsync();

    public async ValueTask DisposeAsync()
    {
        await service.DisposeAsync();
        Directory.Delete(keys, recursive: true);
    }

    [Fact]
    public async Task WithoutTheServiceNoImageIsStoredAndDocumentsGoOn()
    {
        await using var api = CreateApi(new() { [ImageServer.UrlSetting] = "http://127.0.0.1:9" });
        var (organization, admin) = await SignInAsync(api);
        var asset = await CreateAssetAsync(admin, organization);

        Assert.Equal(Away, (await UploadAsync(admin, asset)).Refusal);
        await AssertNothingIsStoredAsync(organization);

        var document = await admin.PostAsync($"assets/{asset}/files?name=a.pdf", ContentOf("application/pdf", TestImages.Pdf));
        Assert.Equal(HttpStatusCode.Created, document.Status);
        Assert.Single(await storage.ListAsync(organization.Id));
    }

    [Fact]
    public async Task TheUploadWorksAgainAsSoonAsTheServiceDoes()
    {
        await using var api = CreateApi(service.Settings);
        var (organization, admin) = await SignInAsync(api);
        var asset = await CreateAssetAsync(admin, organization);
        var working = service.Answer;
        service.Answer = context =>
        {
            context.Abort();
            return Task.CompletedTask;
        };

        Assert.Equal(Away, (await UploadAsync(admin, asset)).Refusal);
        await AssertNothingIsStoredAsync(organization);

        service.Answer = working;
        Assert.Equal(HttpStatusCode.Created, (await UploadAsync(admin, asset)).Status);
        Assert.Equal(2, (await storage.ListAsync(organization.Id)).Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASlowAnswerIsNotWaitedFor(bool hasStarted)
    {
        var settings = service.Settings;
        settings["Images:TimeoutSeconds"] = "1";
        await using var api = CreateApi(settings);
        var (organization, admin) = await SignInAsync(api);
        var asset = await CreateAssetAsync(admin, organization);
        service.Answer = async context =>
        {
            if (hasStarted)
            {
                await context.Response.Body.WriteAsync(new byte[1], context.RequestAborted);
                await context.Response.Body.FlushAsync(context.RequestAborted);
            }

            await Task.Delay(Timeout.Infinite, context.RequestAborted);
        };

        Assert.Equal(Away, (await UploadAsync(admin, asset)).Refusal);
        await AssertNothingIsStoredAsync(organization);
    }

    [Fact]
    public async Task AWrongAnswerIsRefused()
    {
        await using var api = CreateApi(service.Settings);
        var (organization, admin) = await SignInAsync(api);
        var asset = await CreateAssetAsync(admin, organization);
        var jpeg = TestImages.Create(20, 10, SKEncodedImageFormat.Jpeg);
        var preview = TestImages.Create(20, 10, SKEncodedImageFormat.Webp);
        foreach (var answer in new byte[][]
            {
                [], [0, 0, 0], [0, 0, 0, 0], FakeImageService.Join([], preview), FakeImageService.Join(jpeg, []),
                FakeImageService.Join(jpeg, preview, -1), FakeImageService.Join(jpeg, preview, int.MaxValue),
                FakeImageService.Join("<script>"u8.ToArray(), preview), FakeImageService.Join(jpeg, jpeg),
                FakeImageService.Join(TestImages.Create(20, 10, SKEncodedImageFormat.Png), preview),
                FakeImageService.Join(jpeg, TestImages.Create(481, 10, SKEncodedImageFormat.Webp)),
                new byte[30 * 1024 * 1024],
                FakeImageService.Join([.. jpeg, 0], preview), FakeImageService.Join(jpeg, [.. preview, 0]),
                FakeImageService.Join(jpeg, [.. preview, .. "PK"u8]), FakeImageService.Join(jpeg[..^2], preview),
                FakeImageService.Join([.. jpeg, .. jpeg], preview),
            })
        {
            service.Answer = context => FakeImageService.SendAsync(context, answer);
            Assert.Equal(Away, (await UploadAsync(admin, asset)).Refusal);
        }

        foreach (var (type, format) in new[]
            {
                ("image/png", SKEncodedImageFormat.Png), ("image/webp", SKEncodedImageFormat.Webp),
            })
        {
            var image = TestImages.Create(20, 10, format);
            service.Answer = context => FakeImageService.SendAsync(context, FakeImageService.Join([.. image, 0], preview));
            Assert.Equal(Away, (await admin.PostAsync($"assets/{asset}/files?name=a", ContentOf(type, image))).Refusal);
        }

        await AssertNothingIsStoredAsync(organization);
    }

    [Fact]
    public async Task OnlyTheKnownRefusalsReachThePerson()
    {
        await using var api = CreateApi(service.Settings);
        var (organization, admin) = await SignInAsync(api);
        var asset = await CreateAssetAsync(admin, organization);
        foreach (var (status, reason, expected) in new[]
            {
                (422, "type", (HttpStatusCode.BadRequest, "file.type")),
                (422, "dimensions", (HttpStatusCode.BadRequest, "file.dimensions")),
                (422, "size", (HttpStatusCode.RequestEntityTooLarge, "file.too_large")),
                (503, "busy", Busy),
                (422, "something else", Away),
                (500, "failed", Away),
                (302, "", Away),
            })
        {
            service.Answer = context =>
            {
                context.Response.StatusCode = status;
                context.Response.Headers.Location = "/elsewhere";
                return context.Response.WriteAsync(reason);
            };
            Assert.Equal(expected, (await UploadAsync(admin, asset)).Refusal);
        }

        await AssertNothingIsStoredAsync(organization);
    }

    [Fact]
    public async Task AnOrganizationWaitsForOneImageAndOthersKeepTheirTurn()
    {
        await using var api = CreateApi(service.Settings);
        var (first, one) = await SignInAsync(api);
        var (second, other) = await SignInAsync(api);
        var asset = await CreateAssetAsync(one, first);
        var otherAsset = await CreateAssetAsync(other, second);
        var release = new TaskCompletionSource();
        var working = service.Answer;
        service.Answer = async context =>
        {
            await release.Task.WaitAsync(context.RequestAborted);
            await working(context);
        };

        var held = UploadAsync(one, asset);
        await WaitForCallsAsync(1);
        Assert.Equal(Busy, (await UploadAsync(one, asset)).Refusal);
        Assert.Equal(1, service.Calls);
        var next = UploadAsync(other, otherAsset);
        await WaitForCallsAsync(2);
        release.SetResult();

        Assert.Equal(HttpStatusCode.Created, (await held).Status);
        Assert.Equal(HttpStatusCode.Created, (await next).Status);
        Assert.Equal(HttpStatusCode.Created, (await UploadAsync(one, asset)).Status);
    }

    [Fact]
    public async Task WhereNoFileIsAllowedAnyMoreNothingIsDecoded()
    {
        await using var api = CreateApi(service.Settings);
        var core = await CoreScenario.CreateAsync(database, api, $"{Guid.NewGuid():N}@example.test");
        var request = $"requests/mine/{core.Request}/files?name=a.jpg";
        var work = $"work-orders/{core.Work}/files?name=a.jpg";
        for (var count = 0; count < MostPhotos; count++)
        {
            Assert.Equal(HttpStatusCode.Created, (await core.Requester.PostAsync(request, Photo())).Status);
        }

        Assert.Equal(HttpStatusCode.Created, (await core.Admin.PostAsync(work, Photo())).Status);
        await core.Organization.ExecuteAsync(
            "INSERT INTO org.files (tenant_id, id, purpose, work_order_id, name, content_type, size, created_by, "
            + "created_at, scan_state, action_due_at) SELECT tenant_id, gen_random_uuid(), purpose, work_order_id, name, "
            + "content_type, size, created_by, created_at, 'Clean', NULL FROM org.files, generate_series(2, $2) "
            + "WHERE work_order_id = $1 AND purpose = 'Work'",
            core.Work, MostWorkFiles);
        var calls = service.Calls;

        Assert.Equal(TooManyPhotos, (await core.Requester.PostAsync(request, Photo())).Refusal);
        Assert.Equal(
            (HttpStatusCode.Conflict, "work_order.too_many_files"), (await core.Admin.PostAsync(work, Photo())).Refusal);
        Assert.Equal(calls, service.Calls);
    }

    private static ByteArrayContent Photo() => ContentOf("image/jpeg", TestImages.Photo());

    private static ByteArrayContent ContentOf(string type, byte[] content) =>
        new(content) { Headers = { ContentType = new MediaTypeHeaderValue(type) } };

    private static Task<Answer> UploadAsync(OrganizationClient client, Guid asset) =>
        client.PostAsync($"assets/{asset}/files?name=a.jpg", Photo());

    private static async Task<Guid> CreateAssetAsync(OrganizationClient client, TestOrganization organization)
    {
        var category = await client.PostAsync("asset-categories", new { code = "P", name = "Pump" });
        var asset = await client.PostAsync("assets", new
        {
            code = "P-1",
            name = "Pump",
            categoryId = category.Id,
            facilityId = organization.FacilityId,
            criticality = "Low",
        });
        Assert.Equal(HttpStatusCode.Created, asset.Status);
        return asset.Id;
    }

    private async Task<(TestOrganization Organization, OrganizationClient Admin)> SignInAsync(ApiHost api)
    {
        var organization = await TestOrganization.CreateAsync(database);
        return (organization, new OrganizationClient(await api.SignInAsync(organization), organization));
    }

    private ApiHost CreateApi(Dictionary<string, string?> images)
    {
        var settings = storage.Settings;
        foreach (var (key, value) in images)
        {
            settings[key] = value;
        }

        return new ApiHost(database, keys) { Settings = settings };
    }

    private async Task AssertNothingIsStoredAsync(TestOrganization organization)
    {
        Assert.Empty(await storage.ListAsync(organization.Id));
        Assert.Equal(
            0L, await organization.ExecuteAsync("SELECT count(*) FROM org.files WHERE tenant_id = $1", organization.Id));
    }

    private async Task WaitForCallsAsync(int count)
    {
        while (service.Calls < count)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), Token);
        }
    }
}
