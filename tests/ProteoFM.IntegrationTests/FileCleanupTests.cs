using System.Net;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Files;

namespace ProteoFM.IntegrationTests;

[Collection(nameof(RunsAlone))]
public sealed class FileCleanupTests(DatabaseFixture database, StorageFixture storage)
    : FileUpkeepTestBase(database, storage), IClassFixture<StorageFixture>
{
    private const string Written = "SELECT count(*) FROM org.file_deletions WHERE file_id = $1";
    private static readonly TimeSpan LongestPause = TimeSpan.FromHours(2);

    [Fact]
    public async Task AfterTheQuarantineTheFileAndItsContentAreGone()
    {
        var file = await UploadAsync(Harmful);
        await ScanAsync();

        Api.Clock.Advance(TimeSpan.FromDays(29));
        await CleanUpAsync();
        Assert.Equal([KeyOf(file)], await Storage.ListAsync(Organization.Id));

        Api.Clock.Advance(TimeSpan.FromDays(2));
        await CleanUpAsync();

        Assert.Empty(await Storage.ListAsync(Organization.Id));
        Assert.Equal(0L, await ReadAsync("SELECT count(*) FROM org.files WHERE id = $1", file));
        Assert.Equal(0L, await ReadAsync(Written, file));
        Assert.Equal(1L, await CountAsync("file.quarantine_ended", file));
        await SignInAsync();
        Assert.Equal((HttpStatusCode.NotFound, "not_found"), (await Admin.GetAsync($"files/{file}/content")).Refusal);
    }

    [Fact]
    public async Task ARefusedFileThatAPersonDeletesStaysForTheWholeQuarantine()
    {
        var file = await UploadAsync(Harmful);
        await ScanAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await Admin.DeleteAsync($"files/{file}")).Status);
        await DeliverAsync();

        Api.Clock.Advance(TimeSpan.FromDays(29));
        await CleanUpAsync();
        Assert.Equal([KeyOf(file)], await Storage.ListAsync(Organization.Id));

        Api.Clock.Advance(TimeSpan.FromDays(2));
        await CleanUpAsync();
        Assert.Empty(await Storage.ListAsync(Organization.Id));
    }

    [Fact]
    public async Task ADeletionThatIsInterruptedIsRepeated()
    {
        var file = await UploadAsync();
        await Admin.DeleteAsync($"files/{file}");
        await DeliverAsync();

        await CleanUpAsync(StorageFixture.Unreachable);
        Assert.Equal([KeyOf(file)], await Storage.ListAsync(Organization.Id));
        Assert.Equal(1L, await ReadAsync(Written, file));

        // The object is deleted, but the process ends before it can write that down.
        Api.Clock.Advance(LongestPause);
        await using var worker = CreateWorker();
        var objects = worker.GetRequiredService<IObjectStorage>();
        await using (var crashing = CreateWorker(change: services =>
            services.AddSingleton<IObjectStorage>(new CrashingStorage(objects, KeyOf(file)))))
        {
            await Assert.ThrowsAsync<IOException>(() => crashing.GetRequiredService<FileCleanup>().RunAsync(Token));
        }

        Assert.Empty(await Storage.ListAsync(Organization.Id));
        Assert.Equal(1L, await ReadAsync(Written, file));

        Api.Clock.Advance(LongestPause);
        await CleanUpAsync();
        Assert.Equal(0L, await ReadAsync(Written, file));
    }

    [Fact]
    public async Task TwoWorkersDeleteAFileOnceAndNothingElse()
    {
        var kept = await UploadAsync();
        var files = new List<Guid>();
        for (var count = 0; count < 5; count++)
        {
            files.Add(await UploadAsync(Harmful));
        }

        while (await ScanAsync() > 0)
        {
        }

        Api.Clock.Advance(TimeSpan.FromDays(31));
        await Task.WhenAll(CleanUpAsync(), CleanUpAsync(), CleanUpAsync());
        await CleanUpAsync();

        Assert.Equal([KeyOf(kept)], await Storage.ListAsync(Organization.Id));
        foreach (var file in files)
        {
            Assert.Equal(1L, await CountAsync("file.quarantine_ended", file));
            Assert.Equal(0L, await ReadAsync(Written, file));
        }
    }

    [Fact]
    public async Task TheContentOfAFileInUseIsNeverDeleted()
    {
        var file = await UploadAsync();
        await ReadAsync(
            "INSERT INTO org.file_deletions (tenant_id, file_id, due_at, attempts, created_at) "
            + "VALUES ($1, $2, '2020-01-01Z', 0, '2020-01-01Z')", Organization.Id, file);

        await CleanUpAsync();

        Assert.Equal([KeyOf(file)], await Storage.ListAsync(Organization.Id));
        Assert.Equal(0L, await ReadAsync(Written, file));
        await ScanAsync();
        Assert.Equal(HttpStatusCode.OK, await OpenAsync(file));
    }

    [Fact]
    public async Task AnObjectWithoutARecordIsWrittenDownFirstAndDeletedAWeekLater()
    {
        var used = await UploadAsync();
        var leftover = Guid.CreateVersion7();
        var strange = $"{Organization.Id}/something-else";
        await using var worker = CreateWorker();
        var objects = worker.GetRequiredService<IObjectStorage>();
        var cleanup = worker.GetRequiredService<FileCleanup>();
        foreach (var key in new[] { KeyOf(leftover), $"{KeyOf(leftover)}-thumbnail", strange })
        {
            await objects.PutAsync(key, "left"u8.ToArray(), "application/pdf", Token);
        }

        // An upload could still be on its way to its record. The store sets the times, so the test clock follows it.
        await using var today = CreateWorker(change: services => services.AddSingleton(TimeProvider.System));
        await today.GetRequiredService<FileCleanup>().FindLeftoversAsync(Token);
        Assert.Equal(0L, await ReadAsync(Written, leftover));

        var gap = DateTimeOffset.UtcNow - Api.Clock.GetUtcNow();
        Api.Clock.Advance((gap > TimeSpan.Zero ? gap : TimeSpan.Zero) + TimeSpan.FromHours(25));
        await Task.WhenAll(cleanup.FindLeftoversAsync(Token), cleanup.FindLeftoversAsync(Token));
        Assert.Equal(1L, await ReadAsync(Written, leftover));
        Assert.Equal(0L, await ReadAsync(Written, used));

        await CleanUpAsync();
        Assert.Contains(KeyOf(leftover), await Storage.ListAsync(Organization.Id));

        Api.Clock.Advance(TimeSpan.FromDays(8));
        await CleanUpAsync();
        Assert.Equal(
            new[] { KeyOf(used), strange }.Order(StringComparer.Ordinal),
            (await Storage.ListAsync(Organization.Id)).Order(StringComparer.Ordinal));
    }

    /// <summary>Breaks off right after it has deleted one object.</summary>
    private sealed class CrashingStorage(IObjectStorage inner, string last) : IObjectStorage
    {
        public Task PutAsync(string key, byte[] content, string contentType, CancellationToken cancellationToken) =>
            inner.PutAsync(key, content, contentType, cancellationToken);

        public Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken) =>
            inner.OpenAsync(key, cancellationToken);

        public async Task DeleteAsync(string key, CancellationToken cancellationToken)
        {
            await inner.DeleteAsync(key, cancellationToken);
            if (key == last)
            {
                throw new IOException("The process ends here.");
            }
        }

        public Task<StoredObjectPage> ListAsync(string? position, CancellationToken cancellationToken) =>
            inner.ListAsync(position, cancellationToken);
    }
}
