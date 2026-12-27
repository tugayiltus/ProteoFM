using System.Net.Http.Json;
using System.Text.Json;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Translations;

/// <param name="Address">The base address of the server.</param>
/// <param name="Key">Its access key, when it asks for one.</param>
/// <param name="Source">The language of the texts.</param>
/// <param name="Target">The language of the answer.</param>
/// <param name="Texts">Texts in which everything that must not change is replaced by a mark.</param>
public sealed record TranslationCall(
    Uri Address, string? Key, string Source, string Target, IReadOnlyList<string> Texts);

/// <summary>A server that translates. Every one of them is called by the worker only.</summary>
public interface ITranslationProvider
{
    TranslationProviderKind Kind { get; }

    /// <returns>One text for each text of the call, in the same order.</returns>
    /// <exception cref="HttpRequestException">The server gave no answer that can be used.</exception>
    Task<IReadOnlyList<string>> TranslateAsync(TranslationCall order, CancellationToken cancellationToken);
}

/// <summary>
/// Speaks <c>POST /translate</c> of LibreTranslate. Its client checks the address against the approved hosts and follows
/// no redirect.
/// </summary>
public sealed class LibreTranslateProvider(IHttpClientFactory clients) : ITranslationProvider
{
    public const string HttpClientName = "translation";

    public TranslationProviderKind Kind => TranslationProviderKind.LibreTranslate;

    public async Task<IReadOnlyList<string>> TranslateAsync(TranslationCall order, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);
        using var client = clients.CreateClient(HttpClientName);
        var body = new Dictionary<string, object>
        {
            ["q"] = order.Texts,
            ["source"] = order.Source,
            ["target"] = order.Target,
            ["format"] = "text",
        };
        if (order.Key is { } key)
        {
            body["api_key"] = key;
        }

        using var response = await client.PostAsJsonAsync(
            new Uri($"{order.Address.AbsoluteUri.TrimEnd('/')}/translate"), body, cancellationToken);
        response.EnsureSuccessStatusCode();
        try
        {
            var answer = await response.Content.ReadFromJsonAsync<Answer>(cancellationToken);
            return answer?.TranslatedText is { } texts && texts.Count == order.Texts.Count
                && texts.All(text => FieldChecks.CanBeStored(text) && !string.IsNullOrWhiteSpace(text))
                ? texts
                : throw new HttpRequestException("The answer has not one text for each text of the call.");
        }
        catch (JsonException exception)
        {
            throw new HttpRequestException("The answer is not the JSON of the contract.", exception);
        }
    }

    private sealed record Answer(IReadOnlyList<string>? TranslatedText);
}
