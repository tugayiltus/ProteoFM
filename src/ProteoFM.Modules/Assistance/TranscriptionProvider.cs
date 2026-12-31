using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Assistance;

/// <param name="Address">The base address of the server.</param>
/// <param name="Key">Its access key, when it asks for one.</param>
/// <param name="Language">The language that the person said the recording is in.</param>
/// <param name="ContentType">The checked type of the sound.</param>
/// <param name="Sound">The whole recording.</param>
public sealed record TranscriptionCall(
    Uri Address, string? Key, string Language, string ContentType, ReadOnlyMemory<byte> Sound);

/// <summary>A server that writes out speech. Only the worker calls it.</summary>
public interface ITranscriptionProvider
{
    /// <returns>The words that were spoken.</returns>
    /// <exception cref="HttpRequestException">The server gave no answer that can be used.</exception>
    Task<string> TranscribeAsync(TranscriptionCall order, CancellationToken cancellationToken);
}

/// <summary>
/// Speaks the contract of ADR-0080: <c>POST /transcribe</c> with the sound as the body. Its client checks the address
/// against the approved hosts and follows no redirect.
/// </summary>
public sealed class HttpTranscriptionProvider(IHttpClientFactory clients) : ITranscriptionProvider
{
    public const string HttpClientName = "assistance";

    /// <summary>Longer than for other servers, because a recording takes a while. The outbox waits two minutes.</summary>
    internal static readonly TimeSpan LongestCall = TimeSpan.FromSeconds(30);

    public async Task<string> TranscribeAsync(TranscriptionCall order, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);
        using var client = clients.CreateClient(HttpClientName);
        client.Timeout = LongestCall;
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            new Uri($"{order.Address.AbsoluteUri.TrimEnd('/')}/transcribe?language={Uri.EscapeDataString(order.Language)}"));
        request.Content = new ReadOnlyMemoryContent(order.Sound);
        request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(order.ContentType);
        if (order.Key is { } key)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        }

        using var response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        try
        {
            var text = (await response.Content.ReadFromJsonAsync<Answer>(cancellationToken))?.Text?.Trim();
            return !string.IsNullOrEmpty(text) && text.Length <= Lengths.Description && FieldChecks.CanBeStored(text)
                ? text
                : throw new HttpRequestException("The answer has no text that a request can hold.");
        }
        catch (JsonException exception)
        {
            throw new HttpRequestException("The answer is not the JSON of the contract.", exception);
        }
    }

    private sealed record Answer(string? Text);
}
