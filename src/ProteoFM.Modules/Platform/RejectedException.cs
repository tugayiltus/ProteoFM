namespace ProteoFM.Modules.Platform;

public enum RejectionKind
{
    Invalid,
    Conflict,
    Mismatch,
    Forbidden,
    NotFound,
}

/// <summary>Refuses a request and rolls its transaction back. The code is part of the API contract.</summary>
public sealed class RejectedException(RejectionKind kind, string code) : Exception(code)
{
    public RejectionKind Kind { get; } = kind;

    public string Code => Message;

    /// <summary>Error codes by field name.</summary>
    public IReadOnlyDictionary<string, string[]>? Errors { get; init; }

    /// <summary>Where the result of the first request is.</summary>
    public string? Location { get; init; }
}
