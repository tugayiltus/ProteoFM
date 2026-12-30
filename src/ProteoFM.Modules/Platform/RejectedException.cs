namespace ProteoFM.Modules.Platform;

public enum RejectionKind
{
    Invalid,
    Conflict,
    Mismatch,
    Forbidden,
    NotFound,
    TooLarge,

    /// <summary>Something that the server needs is out of order. The same request can succeed later.</summary>
    Unavailable,

    /// <summary>The caller is a program, and its key opens nothing.</summary>
    UnknownCaller,

    /// <summary>The caller asks too often.</summary>
    TooFast,
}

/// <summary>Refuses a request and rolls its transaction back. The code is part of the API contract.</summary>
public sealed class RejectedException(RejectionKind kind, string code) : Exception(code)
{
    public RejectionKind Kind { get; } = kind;

    public string Code => Message;

    /// <summary>Error codes by field name.</summary>
    public IReadOnlyDictionary<string, string[]>? Errors { get; init; }

    /// <summary>Refuses the input when at least one field has an error.</summary>
    public static void ThrowIfAny(IReadOnlyDictionary<string, string[]> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (errors.Count > 0)
        {
            throw new RejectedException(RejectionKind.Invalid, "validation.failed") { Errors = errors };
        }
    }

    /// <summary>Where the result of the first request is.</summary>
    public string? Location { get; init; }

    /// <summary>How long the caller waits before the same request makes sense again.</summary>
    public TimeSpan? RetryAfter { get; init; }
}
