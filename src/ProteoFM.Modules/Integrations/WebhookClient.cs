using System.Net.Http.Headers;
using System.Text;

namespace ProteoFM.Modules.Integrations;

/// <param name="Status">The status of the answer.</param>
/// <param name="Text">The start of the answer.</param>
internal sealed record WebhookAnswer(int Status, string Text)
{
    public bool IsGood => Status is >= 200 and < 300;
}

/// <summary>Sends one message. The handlers of its client refuse internal addresses and follow no redirect.</summary>
public sealed class WebhookClient(IHttpClientFactory clients)
{
    public const string HttpClientName = "webhooks";
    public const string SignatureHeader = "X-ProteoFM-Signature";
    private const string DeliveryHeader = "X-ProteoFM-Delivery";
    private const string EventHeader = "X-ProteoFM-Event";
    private static readonly TimeSpan MostTime = TimeSpan.FromSeconds(10);

    internal async Task<WebhookAnswer> SendAsync(
        Uri address, Delivery delivery, string signature, CancellationToken cancellationToken)
    {
        // The limit covers the whole answer. The one of the client ends with its headers.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(MostTime);
        using var client = clients.CreateClient(HttpClientName);
        using var request = new HttpRequestMessage(HttpMethod.Post, address);
        request.Content = new StringContent(delivery.Payload, Encoding.UTF8, new MediaTypeHeaderValue("application/json"));
        request.Headers.Add(SignatureHeader, signature);
        request.Headers.Add(DeliveryHeader, delivery.Id.ToString());
        request.Headers.Add(EventHeader, delivery.EventType.ToString());
        using var answer = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
        await using var body = await answer.Content.ReadAsStreamAsync(limit.Token);
        var start = new byte[Delivery.MostAnswer];
        var length = await body.ReadAtLeastAsync(start, start.Length, throwOnEndOfStream: false, limit.Token);
        return new WebhookAnswer((int)answer.StatusCode, Clean(start.AsSpan(0, length)));
    }

    /// <summary>The database keeps no zero sign, and nobody needs the other control signs.</summary>
    private static string Clean(ReadOnlySpan<byte> bytes) =>
        string.Concat(Encoding.UTF8.GetString(bytes).Where(sign => !char.IsControl(sign)));
}
