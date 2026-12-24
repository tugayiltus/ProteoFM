namespace ProteoFM.Modules.Platform;

/// <summary>One page of a list. Total counts all rows that match.</summary>
public sealed record Page<T>(IReadOnlyList<T> Items, int Total);

/// <summary>The part of a list that a client asks for. Pages start at 1.</summary>
public sealed record PageRequest
{
    public const int DefaultSize = 25;
    private const int LargestSize = 100;
    private const int LastNumber = int.MaxValue / LargestSize;

    public PageRequest(int? number, int? size)
    {
        Number = number ?? 1;
        Size = size ?? DefaultSize;
        var errors = new Dictionary<string, string[]>();
        if (Number is < 1 or > LastNumber)
        {
            errors["page"] = ["not_supported"];
        }

        if (Size is < 1 or > LargestSize)
        {
            errors["pageSize"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    public int Number { get; }

    public int Size { get; }

    public int Offset => (Number - 1) * Size;
}
