using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>A mail server that nobody should send to: it takes no recipient, and nobody knows its certificate.</summary>
public sealed class FakeMailServer : IAsyncDisposable
{
    private readonly ConcurrentQueue<string> commands = new();
    private readonly KeyCertificate key = new();
    private readonly X509Certificate2 certificate;
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly bool offersEncryption;
    private readonly Task running;

    public FakeMailServer(bool offersEncryption)
    {
        this.offersEncryption = offersEncryption;
        certificate = X509Certificate2.CreateFromPemFile(key.Path);
        listener.Start();
        running = AnswerAsync();
    }

    public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

    /// <summary>The first word of everything that clients asked for, without encryption and with it.</summary>
    public IReadOnlyCollection<string> Commands => commands;

    public async ValueTask DisposeAsync()
    {
        listener.Stop();
        await running;
        certificate.Dispose();
        key.Dispose();
    }

    private async Task AnswerAsync()
    {
        while (true)
        {
            try
            {
                using var client = await listener.AcceptTcpClientAsync();
                await TalkAsync(client.GetStream());
            }
            catch (Exception error) when (error is IOException or AuthenticationException)
            {
                // The client has left the conversation, which is what the tests expect. The next one is welcome.
                commands.Enqueue(error.GetType().Name);
            }
            catch (Exception error) when (error is SocketException or InvalidOperationException)
            {
                // The listener was stopped, while it waited or while a conversation went on.
                return;
            }
        }
    }

    private async Task TalkAsync(Stream stream)
    {
        await WriteAsync(stream, "220 ready");
        while (await ReadAsync(stream) is { } line)
        {
            var command = line.Split(' ')[0].ToUpperInvariant();
            commands.Enqueue(command);
            switch (command)
            {
                case "EHLO":
                    await WriteAsync(stream, offersEncryption ? "250-ready\r\n250 STARTTLS" : "250 ready");
                    break;
                case "STARTTLS" when offersEncryption:
                    await WriteAsync(stream, "220 go ahead");
                    var encrypted = new SslStream(stream);
                    await encrypted.AuthenticateAsServerAsync(certificate);
                    stream = encrypted;
                    break;
                case "RCPT":
                    // Real servers repeat the address in their answer.
                    await WriteAsync(stream, $"550 {line} is unknown");
                    break;
                case "QUIT":
                    await WriteAsync(stream, "221 bye");
                    return;
                default:
                    await WriteAsync(stream, "250 ok");
                    break;
            }
        }
    }

    private static async Task WriteAsync(Stream stream, string line)
    {
        await stream.WriteAsync(Encoding.ASCII.GetBytes($"{line}\r\n"));
        await stream.FlushAsync();
    }

    // Byte by byte: a reader with a buffer would swallow the start of the encryption.
    private static async Task<string?> ReadAsync(Stream stream)
    {
        var line = new StringBuilder();
        var letter = new byte[1];
        while (await stream.ReadAsync(letter) > 0)
        {
            if (letter[0] == '\n')
            {
                return line.ToString().TrimEnd('\r');
            }

            line.Append((char)letter[0]);
        }

        return null;
    }
}
