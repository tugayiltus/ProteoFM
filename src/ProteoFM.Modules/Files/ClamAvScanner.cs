using System.Buffers.Binary;
using System.Globalization;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Options;

namespace ProteoFM.Modules.Files;

/// <summary>
/// Speaks the protocol of clamd over TCP. The content is sent, so the scanner needs neither a shared folder nor access
/// to the object store.
/// </summary>
public sealed class ClamAvScanner(IOptions<ScannerOptions> options) : IFileScanner
{
    /// <summary>One file, from the connection to the answer.</summary>
    public static readonly TimeSpan ScanTimeout = TimeSpan.FromMinutes(2);

    private const string CleanAnswer = "stream: OK";
    private const string FoundStart = "stream: ";
    private const string FoundEnd = " FOUND";
    private const string DateFormat = "ddd MMM d HH:mm:ss yyyy";
    private const int ChunkSize = 64 * 1024;
    private const int LongestAnswer = 4096;
    private const int VersionParts = 3;
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan VersionTimeout = TimeSpan.FromSeconds(10);

    // The scanner did not see everything: the content has a password, or it unfolds to more than the limits allow.
    private static readonly string[] UnseenContent = ["Heuristics.Limits.Exceeded", "Heuristics.Encrypted"];

    public Task<ScanResult> ScanAsync(Stream content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        return AskAsync("zINSTREAM\0", async (connection, token) =>
        {
            // Each part follows its length. A length of zero is the end.
            var part = new byte[sizeof(int) + ChunkSize];
            int count;
            while ((count = await content.ReadAsync(part.AsMemory(sizeof(int)), token)) > 0)
            {
                BinaryPrimitives.WriteInt32BigEndian(part, count);
                await connection.WriteAsync(part.AsMemory(0, sizeof(int) + count), token);
            }

            await connection.WriteAsync(new byte[sizeof(int)], token);
        }, ReadResult, ScanTimeout, cancellationToken);
    }

    public Task<DateTimeOffset> GetSignatureDateAsync(CancellationToken cancellationToken) =>
        AskAsync("zVERSION\0", (_, _) => Task.CompletedTask, ReadDate, VersionTimeout, cancellationToken);

    /// <summary>Only the exact answer of a complete scan counts. A cut or unknown one is no result.</summary>
    private static ScanResult ReadResult(string answer)
    {
        if (answer == CleanAnswer)
        {
            return new ScanResult(FileScanState.Clean, Finding: null);
        }

        var finding = answer.StartsWith(FoundStart, StringComparison.Ordinal) && answer.EndsWith(FoundEnd, StringComparison.Ordinal)
            && answer.Length > FoundStart.Length + FoundEnd.Length
            ? answer[FoundStart.Length..^FoundEnd.Length]
            : throw new ScanFailedException("The scanner reported an error instead of a result.");
        return new ScanResult(
            UnseenContent.Any(start => finding.StartsWith(start, StringComparison.Ordinal))
                ? FileScanState.Uncheckable
                : FileScanState.Refused,
            finding);
    }

    /// <summary>Reads, for example, <c>ClamAV 1.5.1/27800/Thu Oct  9 08:00:00 2026</c>.</summary>
    private static DateTimeOffset ReadDate(string answer)
    {
        var parts = answer.Split('/');
        return parts.Length == VersionParts && DateTimeOffset.TryParseExact(
            parts[^1], DateFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeUniversal, out var date)
            ? date
            : throw new ScanFailedException("The scanner has no signatures.");
    }

    private static async Task<string> ReadAnswerAsync(NetworkStream connection, CancellationToken cancellationToken)
    {
        var buffer = new byte[LongestAnswer];
        var length = 0;
        while (length < buffer.Length)
        {
            var count = await connection.ReadAsync(buffer.AsMemory(length), cancellationToken);
            if (count == 0)
            {
                throw new ScanFailedException("The scanner closed the connection before the end of its answer.");
            }

            length += count;
            if (buffer[length - 1] == 0)
            {
                return Encoding.UTF8.GetString(buffer, 0, length - 1);
            }
        }

        throw new ScanFailedException("The answer of the scanner is too long.");
    }

    private async Task<T> AskAsync<T>(
        string command, Func<NetworkStream, CancellationToken, Task> send, Func<string, T> read, TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        try
        {
            using var client = new TcpClient();
            using (var connecting = CancellationTokenSource.CreateLinkedTokenSource(limit.Token))
            {
                connecting.CancelAfter(ConnectTimeout);
                await client.ConnectAsync(options.Value.Host, options.Value.Port, connecting.Token);
            }

            await using var connection = client.GetStream();
            await connection.WriteAsync(Encoding.ASCII.GetBytes(command), limit.Token);
            await send(connection, limit.Token);
            return read(await ReadAnswerAsync(connection, limit.Token));
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested
            && error is SocketException or IOException or OperationCanceledException)
        {
            throw new ScanFailedException("The scanner could not be reached, or did not answer in time.", error);
        }
    }
}
