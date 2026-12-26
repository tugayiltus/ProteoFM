using System.Diagnostics;

namespace ProteoFM.Images;

/// <summary>How the decoding of an image ended. The numbers up to <see cref="TooLarge"/> are exit codes of the child.</summary>
public enum DecodingState
{
    Done = 0,
    WrongType = 10,
    TooManyPixels = 11,
    TooLarge = 12,

    /// <summary>The turn did not come in time, or the image took too long.</summary>
    Busy,

    /// <summary>Not even a good image can be decoded.</summary>
    Failed,
}

/// <param name="State">Only <see cref="DecodingState.Done"/> has an answer.</param>
/// <param name="Answer">
/// The new images, in the form of <see cref="ImageProtocol"/>. What the child wrote, unchecked. Whoever sends it clears it.
/// </param>
public sealed record DecodingResult(DecodingState State, Memory<byte> Answer = default);

/// <summary>
/// Decodes each image in a process of its own. The decoder is native code that reads untrusted bytes: when it crashes,
/// hangs or uses up the memory, only that process ends, and the next image starts with a new one. An image takes up to
/// 400 MB, so there is one at a time.
/// </summary>
public sealed partial class ImageDecoder(DecoderSettings settings, ILogger<ImageDecoder> logger) : IDisposable
{
    internal const string ChildArgument = "decode";
    private const int PartSize = 81920;
    private static readonly TimeSpan EndTimeout = TimeSpan.FromSeconds(5);

    // One white pixel. It shows whether decoding works at all.
    private static readonly byte[] Sample = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAAAAAA6fptVAAAACklEQVR42mP4DwABAQEAHLCMmQAAAABJRU5ErkJggg==");

    private readonly SemaphoreSlim turn = new(1);

    // Something of an earlier image is still running and could disturb or read the next one.
    private volatile bool isClosed;

    /// <summary>Reads the image only when its turn has come, so that waiting images take no memory here.</summary>
    public async Task<DecodingResult> RunAsync(string task, Stream image, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(image);
        if (!await turn.WaitAsync(settings.LongestWait, cancellationToken))
        {
            return new DecodingResult(DecodingState.Busy);
        }

        try
        {
            if (isClosed)
            {
                return new DecodingResult(DecodingState.Failed);
            }

            var result = await DecodeAloneAsync(task, image, cancellationToken);

            // The image is to blame for a crash only when another one can be decoded.
            return result.State == DecodingState.Failed && !isClosed && await DecodesSampleAsync(cancellationToken)
                ? new DecodingResult(DecodingState.WrongType)
                : result;
        }
        finally
        {
            turn.Release();
        }
    }

    /// <summary>Decodes a sample. While an image has its turn the answer is yes, because that ends in any case.</summary>
    public async Task<bool> IsWorkingAsync(CancellationToken cancellationToken)
    {
        if (isClosed)
        {
            return false;
        }

        if (!await turn.WaitAsync(TimeSpan.Zero, cancellationToken))
        {
            return true;
        }

        try
        {
            return await DecodesSampleAsync(cancellationToken);
        }
        finally
        {
            turn.Release();
        }
    }

    public void Dispose() => turn.Dispose();

    /// <summary>
    /// A decoder that was taken over can leave processes behind, also when it ended well itself. So the turn goes on
    /// only when nothing but this process is left.
    /// </summary>
    private async Task<DecodingResult> DecodeAloneAsync(
        string task, Stream image, CancellationToken cancellationToken)
    {
        try
        {
            return await DecodeAsync(task, image, cancellationToken);
        }
        finally
        {
            if (!await settings.EndOthersAsync())
            {
                isClosed = true;
                LogLeftover(logger);
            }
        }
    }

    // The sample is no danger, so nothing has to be ended after it. That would also end the health check that asks.
    private async Task<bool> DecodesSampleAsync(CancellationToken cancellationToken)
    {
        using var sample = new MemoryStream(Sample);
        return (await DecodeAsync(ImageProtocol.Tasks["image/png"], sample, cancellationToken)).State
            == DecodingState.Done;
    }

    private async Task<DecodingResult> DecodeAsync(string task, Stream image, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(settings.LongestRun);
        using var child = StartChild(task);
        Memory<byte> unused = default;
        try
        {
            // The waiting ends with the limit even when something still holds the pipes open.
            var sending = SendAsync(image, child, limit.Token);
            if (await ReadAsync(child.StandardOutput.BaseStream, limit.Token).WaitAsync(limit.Token) is { } answer)
            {
                unused = answer;
                await sending.WaitAsync(limit.Token);
                await child.WaitForExitAsync(limit.Token);
                switch ((DecodingState)child.ExitCode)
                {
                    case DecodingState.Done when answer.Length > 0:
                        unused = default;
                        return new DecodingResult(DecodingState.Done, answer);
                    case var refusal and (DecodingState.WrongType or DecodingState.TooManyPixels or DecodingState.TooLarge):
                        return new DecodingResult(refusal);
                    default:
                        LogCrash(logger, child.ExitCode);
                        break;
                }
            }
            else
            {
                LogFlood(logger);
            }

            return new DecodingResult(DecodingState.Failed);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            LogTooSlow(logger, settings.LongestRun);
            return new DecodingResult(DecodingState.Busy);
        }
        finally
        {
            unused.Span.Clear();
            await limit.CancelAsync();
            await EndAsync(child);
        }
    }

    private Process StartChild(string task)
    {
        var start = new ProcessStartInfo(settings.Program, [.. settings.Arguments, task])
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
        };

        // Nothing of this process goes on to the child. The runtime needs no language data and opens no diagnostic port.
        start.Environment.Clear();
        start.Environment["DOTNET_SYSTEM_GLOBALIZATION_INVARIANT"] = "1";
        start.Environment["DOTNET_EnableDiagnostics"] = "0";
        return Process.Start(start) ?? throw new InvalidOperationException("The decoder did not start.");
    }

    private static async Task SendAsync(Stream image, Process child, CancellationToken cancellationToken)
    {
        await using var input = child.StandardInput.BaseStream;
        var part = new byte[PartSize];
        try
        {
            int count;
            while ((count = await image.ReadAsync(part, cancellationToken)) > 0)
            {
                try
                {
                    await input.WriteAsync(part.AsMemory(0, count), cancellationToken);
                }
                catch (IOException)
                {
                    // The child has ended before it read everything. Its exit code says why.
                    return;
                }
            }
        }
        finally
        {
            part.AsSpan().Clear();
        }
    }

    /// <summary>
    /// Returns nothing when the child writes more than any answer can hold. No copy of an image stays behind.
    /// </summary>
    private static async Task<Memory<byte>?> ReadAsync(Stream output, CancellationToken cancellationToken)
    {
        var answer = new byte[PartSize];
        var length = 0;
        var isRead = false;
        try
        {
            int count;
            while ((count = await output.ReadAsync(answer.AsMemory(length), cancellationToken)) > 0)
            {
                length += count;
                if (length > ImageProtocol.LargestAnswer)
                {
                    return null;
                }

                if (length == answer.Length)
                {
                    var larger = new byte[Math.Min(2 * answer.Length, ImageProtocol.LargestAnswer + 1)];
                    answer.CopyTo(larger, 0);
                    answer.AsSpan().Clear();
                    answer = larger;
                }
            }

            isRead = true;
            return answer.AsMemory(0, length);
        }
        finally
        {
            if (!isRead)
            {
                answer.AsSpan().Clear();
            }
        }
    }

    private async Task EndAsync(Process child)
    {
        if (child.HasExited)
        {
            return;
        }

        child.Kill(entireProcessTree: true);
        try
        {
            using var patience = new CancellationTokenSource(EndTimeout);
            await child.WaitForExitAsync(patience.Token);
        }
        catch (OperationCanceledException)
        {
            // Whether something is left is decided after this, for all processes at once.
            LogStuck(logger, child.Id);
        }
    }

    [LoggerMessage(LogLevel.Warning, "The decoder ended with code {ExitCode} instead of a result.")]
    private static partial void LogCrash(ILogger logger, int exitCode);

    [LoggerMessage(LogLevel.Warning, "The decoder wrote more than an answer can hold and was ended.")]
    private static partial void LogFlood(ILogger logger);

    [LoggerMessage(LogLevel.Warning, "The decoder was ended after {Limit}.")]
    private static partial void LogTooSlow(ILogger logger, TimeSpan limit);

    [LoggerMessage(LogLevel.Critical, "Something of an image still runs. No other image is decoded.")]
    private static partial void LogLeftover(ILogger logger);

    [LoggerMessage(LogLevel.Error, "The decoder with the process id {ProcessId} does not end.")]
    private static partial void LogStuck(ILogger logger, int processId);
}
