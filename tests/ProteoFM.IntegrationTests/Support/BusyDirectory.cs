using System.Formats.Asn1;
using System.Net;
using System.Net.Sockets;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>
/// Answers like OpenLDAP when StartTLS arrives before the server has closed the search in front of it: the first
/// request gets "operations error". The next one is accepted, and then the connection ends without encryption.
/// </summary>
public sealed class BusyDirectory : IDisposable
{
    private const int SearchRequest = 3;
    private const int SearchEntry = 4;
    private const int SearchDone = 5;
    private const int ExtendedRequest = 23;
    private const int ExtendedResponse = 24;
    private const int Success = 0;
    private const int OperationsError = 1;
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private int refusals = 1;

    public BusyDirectory()
    {
        listener.Start();
        _ = AcceptAsync();
    }

    public string Address => $"localhost:{((IPEndPoint)listener.LocalEndpoint).Port}";

    public void Dispose() => listener.Dispose();

    private static byte[] Message(int id, int operation, Action<AsnWriter> writeBody)
    {
        var writer = new AsnWriter(AsnEncodingRules.BER);
        using (writer.PushSequence())
        {
            writer.WriteInteger(id);
            using (writer.PushSequence(new Asn1Tag(TagClass.Application, operation, isConstructed: true)))
            {
                writeBody(writer);
            }
        }

        return writer.Encode();
    }

    private static byte[] Result(int id, int operation, int code) => Message(id, operation, writer =>
    {
        writer.WriteEncodedValue([0x0A, 0x01, (byte)code]);
        writer.WriteOctetString([]);
        writer.WriteOctetString([]);
    });

    private static byte[] EmptyEntry(int id) => Message(id, SearchEntry, writer =>
    {
        writer.WriteOctetString([]);
        using (writer.PushSequence())
        {
        }
    });

    private async Task AcceptAsync()
    {
        try
        {
            while (true)
            {
                using var client = await listener.AcceptTcpClientAsync();
                await AnswerAsync(client.GetStream());
            }
        }
        catch (Exception problem) when (problem is SocketException or ObjectDisposedException)
        {
            // The test has ended.
        }
    }

    private async Task AnswerAsync(NetworkStream stream)
    {
        // The client waits for each answer, and its requests are far smaller than this.
        var buffer = new byte[4096];
        while (await stream.ReadAsync(buffer) is var length and > 0)
        {
            var message = new AsnReader(buffer.AsMemory(0, length), AsnEncodingRules.BER).ReadSequence();
            var id = (int)message.ReadInteger();
            switch (message.PeekTag().TagValue)
            {
                case SearchRequest:
                    await stream.WriteAsync(EmptyEntry(id));
                    await stream.WriteAsync(Result(id, SearchDone, Success));
                    break;
                case ExtendedRequest when refusals-- > 0:
                    await stream.WriteAsync(Result(id, ExtendedResponse, OperationsError));
                    break;
                case ExtendedRequest:
                    await stream.WriteAsync(Result(id, ExtendedResponse, Success));
                    return;
                default:
                    return;
            }
        }
    }
}
