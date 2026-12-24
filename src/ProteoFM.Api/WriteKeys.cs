using System.Security.Cryptography;
using System.Text.Json;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api;

/// <summary>Reads the optional <c>Idempotency-Key</c> header of a write.</summary>
internal static class WriteKeys
{
    private const string Header = "Idempotency-Key";
    private const int LongestKey = 200;

    /// <param name="request">The write.</param>
    /// <param name="operation">The operation, including the identifiers from the path.</param>
    /// <param name="body">The bound body. Its hash ignores formatting and unknown fields.</param>
    public static WriteKey? Read<T>(HttpRequest request, string operation, T body)
    {
        if (!request.Headers.TryGetValue(Header, out var values))
        {
            return null;
        }

        var key = values.ToString();
        return string.IsNullOrWhiteSpace(key) || key.Length > LongestKey
            ? throw new RejectedException(RejectionKind.Invalid, "idempotency.key_invalid")
            : new WriteKey(operation, key, SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(body)));
    }
}
