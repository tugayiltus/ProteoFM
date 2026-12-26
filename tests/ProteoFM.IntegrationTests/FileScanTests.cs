using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Files;

namespace ProteoFM.IntegrationTests;

[Collection(nameof(RunsAlone))]
public sealed class FileScanTests(DatabaseFixture database, StorageFixture storage)
    : FileUpkeepTestBase(database, storage), IClassFixture<StorageFixture>
{
    private const int BatchSize = 20;
    private static readonly TimeSpan AfterTheLease = TimeSpan.FromMinutes(11);
    private static readonly (HttpStatusCode, string?) Waiting = (HttpStatusCode.Conflict, "file.scan_waiting");
    private static readonly (HttpStatusCode, string?) Refused = (HttpStatusCode.Conflict, "file.scan_refused");
    private static readonly (HttpStatusCode, string?) Uncheckable = (HttpStatusCode.Conflict, "file.scan_uncheckable");
    private static readonly (HttpStatusCode, string?) Failed = (HttpStatusCode.ServiceUnavailable, "file.scan_failed");

    [Fact]
    public async Task ACleanFileOpensAfterTheScan()
    {
        var file = await UploadAsync();
        Assert.Equal(Waiting, (await Admin.GetAsync($"files/{file}/content")).Refusal);

        await ScanAsync();

        Assert.Equal(HttpStatusCode.OK, await OpenAsync(file));
        Assert.Equal(("Clean", 1), await StateAsync(file));
        Assert.Contains(Scanner.Received, content => Encoding.ASCII.GetString(content) == Harmless);
        Assert.Equal(0L, await CountAsync("file.refused", file));
    }

    [Fact]
    public async Task ALargeFileReachesTheScannerWhole()
    {
        var content = Harmless + new string('x', 300_000);
        await UploadAsync(content);

        await ScanAsync();

        Assert.Contains(Scanner.Received, received => Encoding.ASCII.GetString(received) == content);
    }

    [Fact]
    public async Task ARefusedFileIsClosedToEverybodyAndItsUploaderIsTold()
    {
        var file = await UploadAsync(Harmful);
        await ScanAsync();
        await DeliverAsync();

        Assert.Equal(Refused, (await Admin.GetAsync($"files/{file}/content")).Refusal);
        Assert.Equal(("Refused", 1), await StateAsync(file));
        Assert.Equal(1L, await CountAsync("file.refused", file));
        Assert.Equal(
            FakeScanner.ThreatName,
            await ReadAsync("SELECT details->>'finding' FROM platform.audit_events WHERE subject_id = $1 "
                + "AND action = 'file.refused'", file));
        var told = Assert.Single((await Admin.ReadAsync("notifications")).GetProperty("items").EnumerateArray());
        Assert.Equal("FileRefused", told.GetProperty("kind").GetString());
        Assert.Equal("a.pdf", told.GetProperty("title").GetString());

        // A second look changes nothing, and nobody is told twice.
        await ScanAsync();
        await DeliverAsync();
        Assert.Equal(1L, await CountAsync("file.refused", file));
        Assert.Equal(1, (await Admin.ReadAsync("notifications")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task WithoutTheScannerAFileStaysClosedAndIsTriedAgain()
    {
        var file = await UploadAsync();

        await ScanAsync(FakeScanner.Unreachable);
        Assert.Equal(Failed, (await Admin.GetAsync($"files/{file}/content")).Refusal);
        Assert.Equal(("Failed", 1), await StateAsync(file));

        // Not again at once.
        await ScanAsync(FakeScanner.Unreachable);
        Assert.Equal(("Failed", 1), await StateAsync(file));

        var first = await PauseAsync(file);
        Api.Clock.Advance(first + TimeSpan.FromSeconds(1));
        await ScanAsync(FakeScanner.Unreachable);
        Assert.Equal(("Failed", 2), await StateAsync(file));
        var second = await PauseAsync(file);
        Assert.True(second > first, $"{second} is not longer than {first}.");

        Api.Clock.Advance(second + TimeSpan.FromSeconds(1));
        await ScanAsync();
        Assert.Equal(HttpStatusCode.OK, await OpenAsync(file));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("stream: OK ")]
    [InlineData("stream: O")]
    [InlineData("stream: FOUND")]
    [InlineData("INSTREAM size limit exceeded. ERROR")]
    [InlineData("stream: Can't allocate memory ERROR")]
    public async Task AnAnswerThatIsNoResultPassesNothing(string? answer)
    {
        var file = await UploadAsync();
        Scanner.Answer = _ => Task.FromResult(answer);

        await ScanAsync();

        Assert.Equal(Failed, (await Admin.GetAsync($"files/{file}/content")).Refusal);
    }

    [Theory]
    [InlineData(FakeScanner.BeyondALimit)]
    [InlineData(FakeScanner.Encrypted)]
    [InlineData("stream: Heuristics.Encrypted.PDF FOUND")]
    [InlineData("stream: Heuristics.Limits.Exceeded.MaxScanTime FOUND")]
    public async Task AFileTheScannerCannotSeeIntoStaysClosedWithoutMoreTries(string answer)
    {
        var file = await UploadAsync();
        Scanner.Answer = _ => Task.FromResult<string?>(answer);

        await ScanAsync();
        await DeliverAsync();

        Assert.Equal(Uncheckable, (await Admin.GetAsync($"files/{file}/content")).Refusal);
        Assert.Equal(0L, await CountAsync("file.refused", file));
        Assert.Equal(1L, await CountAsync("file.uncheckable", file));
        var told = Assert.Single((await Admin.ReadAsync("notifications")).GetProperty("items").EnumerateArray());
        Assert.Equal("FileUncheckable", told.GetProperty("kind").GetString());

        // Nothing harmful is known about it, so it is neither tried again nor deleted.
        Api.Clock.Advance(TimeSpan.FromDays(100));
        Scanner.Answer = _ => Task.FromResult<string?>(FakeScanner.Clean);
        await ScanAsync();
        await CleanUpAsync();
        Assert.Equal(("Uncheckable", 1), await StateAsync(file));
        Assert.Contains(KeyOf(file), await Storage.ListAsync(Organization.Id));
    }

    [Theory]
    [InlineData(FakeScanner.BeyondALimit)]
    [InlineData(FakeScanner.Encrypted)]
    [InlineData("stream: Eicar-Signature FOUND")]
    public async Task AScannerThatPassesASampleOpensNothingUntilItIsRepaired(string silenced)
    {
        var file = await UploadAsync();
        Scanner.AnswerToSample = sample =>
            FakeScanner.AnswerLikeClamd(sample) is var answer && answer == silenced ? FakeScanner.Clean : answer;

        await ScanAsync();

        Assert.Equal(Failed, (await Admin.GetAsync($"files/{file}/content")).Refusal);
        Assert.Empty(Scanner.Received);
        await using var worker = CreateWorker();
        var reader = worker.GetRequiredService<FileStatusReader>();
        Assert.False((await reader.ReadAsync(Token)).IsScannerTrusted);

        Scanner.AnswerToSample = FakeScanner.AnswerLikeClamd;
        Assert.True((await reader.ReadAsync(Token)).IsScannerTrusted);
        Api.Clock.Advance(AfterTheLease);
        await ScanAsync();
        Assert.Equal(HttpStatusCode.OK, await OpenAsync(file));
    }

    [Fact]
    public async Task TheScannerIsProvenAgainAfterAFailure()
    {
        // The newest file comes first.
        var later = await UploadAsync(Harmless + " later");
        Api.Clock.Advance(TimeSpan.FromSeconds(1));
        await UploadAsync(Harmless + " broken");
        Scanner.Answer = _ =>
        {
            // It comes back with other settings.
            Scanner.AnswerToSample = _ => FakeScanner.Clean;
            Scanner.Answer = _ => Task.FromResult<string?>(FakeScanner.Clean);
            return Task.FromResult<string?>(null);
        };

        await ScanAsync();

        Assert.Single(Scanner.Received);
        Assert.Equal(("Failed", 1), await StateAsync(later));
    }

    [Fact]
    public async Task TheScannerIsProvenAgainDuringALongRun()
    {
        var later = await UploadAsync(Harmless + " later");
        Api.Clock.Advance(TimeSpan.FromSeconds(1));
        await UploadAsync(Harmless + " slow");
        Scanner.Answer = _ =>
        {
            // It is started anew with other settings while nobody talks to it.
            Api.Clock.Advance(TimeSpan.FromMinutes(2));
            Scanner.AnswerToSample = _ => FakeScanner.Clean;
            return Task.FromResult<string?>(FakeScanner.Clean);
        };

        await ScanAsync();

        Assert.Single(Scanner.Received);
        Assert.Equal(("Failed", 1), await StateAsync(later));
    }

    [Fact]
    public async Task OneFileThatCannotBeCheckedDoesNotHoldUpTheOthers()
    {
        var good = await UploadAsync();
        var broken = await UploadAsync(Harmless + " broken");
        Scanner.Answer = content => Task.FromResult<string?>(
            Encoding.ASCII.GetString(content).EndsWith("broken", StringComparison.Ordinal) ? null : FakeScanner.Clean);

        await ScanAsync();

        Assert.Equal(("Failed", 1), await StateAsync(broken));
        Assert.Equal(("Clean", 1), await StateAsync(good));
    }

    [Fact]
    public async Task AnInterruptedScanLeavesTheFileClosedUntilTheNextWorkerTakesIt()
    {
        var file = await UploadAsync();
        var started = new TaskCompletionSource();
        Scanner.Answer = async _ =>
        {
            started.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, Token);
            return null;
        };
        await using var worker = CreateWorker();
        using var crash = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var run = worker.GetRequiredService<FileScanSweep>().RunAsync(crash.Token);
        await started.Task.WaitAsync(Token);
        await crash.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);

        Assert.Equal(Waiting, (await Admin.GetAsync($"files/{file}/content")).Refusal);
        Scanner.Answer = _ => Task.FromResult<string?>(FakeScanner.Clean);
        await ScanAsync();
        Assert.Equal(("Waiting", 1), await StateAsync(file));

        Api.Clock.Advance(AfterTheLease);
        await ScanAsync();
        Assert.Equal(("Clean", 2), await StateAsync(file));
        Assert.Equal(HttpStatusCode.OK, await OpenAsync(file));
    }

    [Fact]
    public async Task TwoWorkersScanAFileOnce()
    {
        var content = $"{Harmful} {Guid.NewGuid()}";
        var file = await UploadAsync(content);

        await Task.WhenAll(ScanAsync(), ScanAsync(), ScanAsync());

        Assert.Single(Scanner.Received, received => Encoding.ASCII.GetString(received) == content);
        Assert.Equal(("Refused", 1), await StateAsync(file));
        Assert.Equal(1L, await CountAsync("file.refused", file));
    }

    [Fact]
    public async Task AResultThatComesTooLateDoesNotCount()
    {
        var file = await UploadAsync();
        var started = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        Scanner.Answer = async _ =>
        {
            started.SetResult();
            await release.Task;
            return FakeScanner.Clean;
        };
        var slow = ScanAsync();
        await started.Task.WaitAsync(Token);

        Api.Clock.Advance(AfterTheLease);
        Scanner.Answer = _ => Task.FromResult<string?>($"stream: {FakeScanner.ThreatName} FOUND");
        await ScanAsync();
        release.SetResult();
        await slow;

        Assert.Equal(("Refused", 2), await StateAsync(file));
        Assert.Equal(Refused, (await Admin.GetAsync($"files/{file}/content")).Refusal);
    }

    [Fact]
    public async Task AFileThatIsDeletedDuringTheScanLeavesNoTrace()
    {
        var file = await UploadAsync(Harmful);
        Scanner.Answer = async _ =>
        {
            await Admin.DeleteAsync($"files/{file}");
            return $"stream: {FakeScanner.ThreatName} FOUND";
        };

        await ScanAsync();

        Assert.Equal(0L, await ReadAsync("SELECT count(*) FROM org.files WHERE id = $1", file));
        Assert.Equal(0L, await CountAsync("file.refused", file));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ContentThatIsNotCompleteDoesNotPass(bool isMissing)
    {
        var file = await UploadAsync();
        await using var worker = CreateWorker();
        var objects = worker.GetRequiredService<IObjectStorage>();
        await (isMissing
            ? objects.DeleteAsync(KeyOf(file), Token)
            : objects.PutAsync(KeyOf(file), "%PDF"u8.ToArray(), "application/pdf", Token));

        await ScanAsync();

        Assert.Equal(("Failed", 1), await StateAsync(file));
    }

    [Fact]
    public async Task AnImageOpensAfterItsPreviewWasScannedToo()
    {
        var file = await UploadPhotoAsync();

        await ScanAsync();

        await using var worker = CreateWorker();
        await using var stored = await worker.GetRequiredService<IObjectStorage>().OpenAsync(PreviewKeyOf(file), Token);
        using var preview = new MemoryStream();
        await stored!.CopyToAsync(preview, Token);
        Assert.Equal(("Clean", 1), await StateAsync(file));
        Assert.Equal(preview.Length, await ReadAsync("SELECT preview_size FROM org.files WHERE id = $1", file));
        Assert.Contains(Scanner.Received, content => content.AsSpan().SequenceEqual(preview.ToArray()));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AHarmfulPreviewRefusesTheImage(bool isFromBefore)
    {
        var file = await UploadPhotoAsync();
        await PutPreviewAsync(file, Encoding.ASCII.GetBytes(Harmful));
        await ReadAsync(
            "UPDATE org.files SET preview_size = $2 WHERE id = $1", file, (long)Encoding.ASCII.GetByteCount(Harmful));
        if (isFromBefore)
        {
            await ReadAsync("UPDATE org.files SET preview_size = NULL WHERE id = $1", file);
        }

        await ScanAsync();

        Assert.Equal(("Refused", 1), await StateAsync(file));
        Assert.Equal(HttpStatusCode.Conflict, await OpenAsync(file));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task APreviewThatIsMissingOrChangedIsNeverClean(bool isFromBefore, bool isMissing)
    {
        var file = await UploadPhotoAsync();
        if (isFromBefore)
        {
            await ReadAsync("UPDATE org.files SET preview_size = NULL WHERE id = $1", file);
        }

        await PutPreviewAsync(file, isMissing ? null : Encoding.ASCII.GetBytes(Harmless));

        await ScanAsync();

        Assert.Equal(("Failed", 1), await StateAsync(file));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, await OpenAsync(file));
    }

    [Fact]
    public async Task AnImageFromBeforeOpensAfterItsPreviewWasScanned()
    {
        var file = await UploadPhotoAsync();
        await ReadAsync("UPDATE org.files SET preview_size = NULL WHERE id = $1", file);

        await ScanAsync();

        Assert.Equal(("Clean", 1), await StateAsync(file));
        Assert.Equal(HttpStatusCode.OK, await OpenAsync(file));
    }

    [Fact]
    public async Task FilesFromBeforeAreCheckedStepByStepAndStayClosedMeanwhile()
    {
        var model = await UploadAsync();
        await using var worker = CreateWorker();
        var objects = worker.GetRequiredService<IObjectStorage>();
        for (var count = 1; count <= BatchSize; count++)
        {
            var id = Guid.CreateVersion7();
            await objects.PutAsync(KeyOf(id), Encoding.ASCII.GetBytes(Harmless), "application/pdf", Token);

            // The columns of the version before. The database fills in the rest, as the migration did.
            await ReadAsync(
                "INSERT INTO org.files (tenant_id, id, purpose, asset_id, name, content_type, size, created_by, "
                + "created_at) SELECT tenant_id, $2, purpose, asset_id, 'old.pdf', content_type, size, created_by, "
                + "created_at FROM org.files WHERE id = $1", model, id);
        }

        const string Clean = "SELECT count(*) FROM org.files WHERE tenant_id = $1 AND scan_state = 'Clean'";
        Api.Clock.Advance(TimeSpan.FromMinutes(1));
        await ScanAsync();
        Assert.InRange((long)(await ReadAsync(Clean, Organization.Id))!, 1L, BatchSize);
        while (await ScanAsync() > 0)
        {
        }

        Assert.Equal(BatchSize + 1L, await ReadAsync(Clean, Organization.Id));
    }

    [Fact]
    public async Task TheOperatorSeesWhatWaitsAndHowOldTheSignaturesAre()
    {
        await UploadAsync();
        await using var worker = CreateWorker();
        var reader = worker.GetRequiredService<FileStatusReader>();
        var before = await reader.ReadAsync(Token);
        Scanner.Version = "ClamAV 1.5.1";
        await using var away = CreateWorker(FakeScanner.Unreachable);
        var withoutScanner = await away.GetRequiredService<FileStatusReader>().ReadAsync(Token);

        Assert.True(before.Waiting > 0);
        Assert.Equal(new DateTimeOffset(2026, 10, 1, 8, 0, 0, TimeSpan.Zero), Api.Clock.GetUtcNow() - before.SignatureAge);
        Assert.Null(withoutScanner.SignatureAge);
        Assert.Null((await reader.ReadAsync(Token)).SignatureAge);
    }

    private async Task<TimeSpan> PauseAsync(Guid file)
    {
        var due = (DateTime)(await ReadAsync("SELECT action_due_at FROM org.files WHERE id = $1", file))!;
        return due - Api.Clock.GetUtcNow().UtcDateTime;
    }

    private async Task PutPreviewAsync(Guid file, byte[]? content)
    {
        await using var worker = CreateWorker();
        var objects = worker.GetRequiredService<IObjectStorage>();
        await (content is null
            ? objects.DeleteAsync(PreviewKeyOf(file), Token)
            : objects.PutAsync(PreviewKeyOf(file), content, "image/webp", Token));
    }
}
