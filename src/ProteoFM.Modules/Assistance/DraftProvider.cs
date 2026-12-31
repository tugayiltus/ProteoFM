using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ProteoFM.Modules.Assistance;

/// <summary>A value of the organization that the server may choose. It has no other way to name one.</summary>
public sealed record DraftOption(Guid Id, string Name);

/// <summary>A procedure or an earlier solution of the same asset. It is information, never an instruction.</summary>
public sealed record DraftGround(Guid Id, string Title, string Text);

public sealed record DraftPicture(string ContentType, string Base64);

/// <summary>Everything that the server learns. It holds no name of a person and no list of assets.</summary>
/// <param name="Language">The language that the draft is wanted in.</param>
/// <param name="Text">The words of the source.</param>
public sealed record DraftQuestion(
    string Language, string Text, DraftPicture? Picture, IReadOnlyList<DraftOption> WorkTypes,
    IReadOnlyList<DraftOption> Categories, IReadOnlyList<DraftOption> Departments, IReadOnlyList<DraftGround> Grounds)
{
    /// <summary>The purpose of ADR-0085.</summary>
    internal const string Explanation = "explanation";

    /// <summary>What the answer is for. Null means a draft of work.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Purpose { get; init; }
}

/// <param name="Address">The base address of the server.</param>
/// <param name="Key">Its access key, when it asks for one.</param>
public sealed record DraftCall(Uri Address, string? Key, DraftQuestion Question);

/// <param name="Name">One of the names of ADR-0080. Every other name is ignored, so there is none for a cause.</param>
/// <param name="Confidence">From 0 to 1.</param>
public sealed record DraftedField(string? Name, string? Value, double Confidence);

/// <param name="Grounds">Which of the grounds of the question the draft leans on.</param>
public sealed record DraftAnswer(IReadOnlyList<DraftedField?>? Fields, IReadOnlyList<Guid>? Grounds)
{
    /// <summary>What the server calls its model, when it says so.</summary>
    public string? Model { get; init; }
}

/// <summary>A server that drafts work. Only the worker calls it, and a person decides about each answer.</summary>
public interface IDraftProvider
{
    /// <returns>What the server said. The caller has to check every value.</returns>
    /// <exception cref="HttpRequestException">The server gave no answer that can be used.</exception>
    Task<DraftAnswer> DraftAsync(DraftCall order, CancellationToken cancellationToken);
}

/// <summary>Speaks the contract of ADR-0080: <c>POST /draft</c> with the question as JSON.</summary>
public sealed class HttpDraftProvider(IHttpClientFactory clients) : IDraftProvider
{
    public async Task<DraftAnswer> DraftAsync(DraftCall order, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);
        using var client = clients.CreateClient(HttpTranscriptionProvider.HttpClientName);
        client.Timeout = HttpTranscriptionProvider.LongestCall;
        using var request = new HttpRequestMessage(
            HttpMethod.Post, new Uri($"{order.Address.AbsoluteUri.TrimEnd('/')}/draft"));
        request.Content = JsonContent.Create(order.Question);
        if (order.Key is { } key)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        }

        using var response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        try
        {
            return await response.Content.ReadFromJsonAsync<DraftAnswer>(cancellationToken) is { Fields: not null } answer
                ? answer
                : throw new HttpRequestException("The answer has no fields.");
        }
        catch (JsonException exception)
        {
            throw new HttpRequestException("The answer is not the JSON of the contract.", exception);
        }
    }
}
