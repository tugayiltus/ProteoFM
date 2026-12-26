using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>
/// Listens like clamd and speaks its protocol. It refuses content that holds <see cref="Threat"/>, so no test needs
/// something that a virus scanner on a developer's computer would remove.
/// </summary>
public sealed class FakeScanner : IAsyncDisposable
{
    public const string Threat = "harmful-content";
    public const string ThreatName = "Test.Threat-1";
    public const string Clean = "stream: OK";
    public const string BeyondALimit = "stream: Heuristics.Limits.Exceeded.MaxRecursion FOUND";
    public const string Encrypted = "stream: Heuristics.Encrypted.Zip FOUND";

    /// <summary>For processes that need no scanner. Nothing listens there.</summary>
    public static IReadOnlyDictionary<string, string?> Unreachable { get; } = new Dictionary<string, string?>
    {
        ["Scanner:Host"] = "127.0.0.1",
        ["Scanner:Port"] = "9",
    };

    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stop = new();
    private readonly Task work;

    public FakeScanner()
    {
        listener.Start();
        work = ListenAsync();
    }

    /// <summary>The settings of a worker that uses this scanner.</summary>
    public Dictionary<string, string?> Settings => new()
    {
        ["Scanner:Host"] = "127.0.0.1",
        ["Scanner:Port"] = Port.ToString(CultureInfo.InvariantCulture),
    };

    public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

    /// <summary>What is sent back for a content. Null closes the connection without an answer.</summary>
    public Func<byte[], Task<string?>> Answer { get; set; } = content => Task.FromResult<string?>(
        Encoding.Latin1.GetString(content).Contains(Threat, StringComparison.Ordinal)
            ? $"stream: {ThreatName} FOUND"
            : Clean);

    /// <summary>
    /// What is sent back for the samples of <c>ScannerProof</c>. They are ZIP files and the EICAR text, which no upload is.
    /// </summary>
    public Func<byte[], string?> AnswerToSample { get; set; } = AnswerLikeClamd;

    public string? Version { get; set; } = "ClamAV 1.5.1/27800/Thu Oct  1 08:00:00 2026";

    /// <summary>Everything but the samples that was sent for a scan, in the order of its end.</summary>
    public ConcurrentQueue<byte[]> Received { get; } = new();

    public async ValueTask DisposeAsync()
    {
        await stop.CancelAsync();
        listener.Stop();
        await work;
        listener.Dispose();
        stop.Dispose();
    }

    /// <summary>The nested sample is the only large one.</summary>
    public static string? AnswerLikeClamd(byte[] sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        const int SmallSample = 1000;
        return !IsArchive(sample) ? "stream: Eicar-Signature FOUND"
            : sample.Length > SmallSample ? BeyondALimit
            : Encrypted;
    }

    private static bool IsArchive(byte[] content) => content.AsSpan().StartsWith("PK"u8);

    private static bool IsSample(byte[] content) => IsArchive(content) || content.AsSpan().IndexOf("EICAR"u8) >= 0;

    private static async Task<string> ReadCommandAsync(NetworkStream connection, CancellationToken token)
    {
        var command = new StringBuilder();
        var letter = new byte[1];
        while (await connection.ReadAsync(letter, token) == 1 && letter[0] != 0)
        {
            command.Append((char)letter[0]);
        }

        return command.ToString();
    }

    private static async Task<byte[]> ReadContentAsync(NetworkStream connection, CancellationToken token)
    {
        using var content = new MemoryStream();
        var size = new byte[sizeof(int)];
        while (true)
        {
            await connection.ReadExactlyAsync(size, token);
            var length = BinaryPrimitives.ReadInt32BigEndian(size);
            if (length == 0)
            {
                return content.ToArray();
            }

            var part = new byte[length];
            await connection.ReadExactlyAsync(part, token);
            content.Write(part);
        }
    }

    private async Task ListenAsync()
    {
        var connections = new List<Task>();
        try
        {
            while (true)
            {
                connections.Add(ServeAsync(await listener.AcceptTcpClientAsync(stop.Token)));
            }
        }
        catch (OperationCanceledException)
        {
            // The test is over.
            await Task.WhenAll(connections);
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                await using var connection = client.GetStream();
                string? answer;
                if (await ReadCommandAsync(connection, stop.Token) == "zINSTREAM")
                {
                    var content = await ReadContentAsync(connection, stop.Token);
                    if (IsSample(content))
                    {
                        answer = AnswerToSample(content);
                    }
                    else
                    {
                        answer = await Answer(content).WaitAsync(stop.Token);
                        Received.Enqueue(content);
                    }
                }
                else
                {
                    answer = Version;
                }

                if (answer is not null)
                {
                    await connection.WriteAsync(Encoding.UTF8.GetBytes(answer + "\0"), stop.Token);
                }
            }
            catch (Exception error) when (error is IOException or OperationCanceledException)
            {
                // The worker under test has given up, or the test is over.
            }
        }
    }
}
