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
/// <param name="Answer">The new images, in the form of <see cref="ImageProtocol"/>. What the child wrote, unchecked.</param>
public sealed record DecodingResult(DecodingState State, ReadOnlyMemory<byte> Answer = default);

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
            var result = await DecodeAsync(task, image, cancellationToken);

            // The image is to blame for a crash only when another one can be decoded.
            return result.State == DecodingState.Failed && await DecodesSampleAsync(cancellationToken)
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
        try
        {
            // The waiting ends with the limit even when something still holds the pipes open.
            var sending = SendAsync(image, child, limit.Token);
            var answer = await ReadAsync(child.StandardOutput.BaseStream, limit.Token).WaitAsync(limit.Token);
            if (answer is not null)
            {
                await sending.WaitAsync(limit.Token);
                await child.WaitForExitAsync(limit.Token);
                switch ((DecodingState)child.ExitCode)
                {
                    case DecodingState.Done when answer.Length > 0:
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

    /// <summary>Returns nothing when the child writes more than any answer can hold.</summary>
    private static async Task<byte[]?> ReadAsync(Stream output, CancellationToken cancellationToken)
    {
        using var answer = new MemoryStream();
        var part = new byte[PartSize];
        int count;
        while ((count = await output.ReadAsync(part, cancellationToken)) > 0)
        {
            if (answer.Length + count > ImageProtocol.LargestAnswer)
            {
                return null;
            }

            answer.Write(part, 0, count);
        }

        return answer.ToArray();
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
            // The next image does not wait for it. The limits of the container hold whatever is left.
            LogStuck(logger, child.Id);
        }
    }

    [LoggerMessage(LogLevel.Warning, "The decoder ended with code {ExitCode} instead of a result.")]
    private static partial void LogCrash(ILogger logger, int exitCode);

    [LoggerMessage(LogLevel.Warning, "The decoder wrote more than an answer can hold and was ended.")]
    private static partial void LogFlood(ILogger logger);

    [LoggerMessage(LogLevel.Warning, "The decoder was ended after {Limit}.")]
    private static partial void LogTooSlow(ILogger logger, TimeSpan limit);

    [LoggerMessage(LogLevel.Error, "The decoder with the process id {ProcessId} does not end.")]
    private static partial void LogStuck(ILogger logger, int processId);
}
