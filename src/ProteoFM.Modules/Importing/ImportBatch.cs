using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Importing;

public enum ImportKind
{
    People,
    Locations,
    Assets,

    /// <summary>The price list of a vendor.</summary>
    Offers,
}

public enum ImportStatus
{
    /// <summary>Every row can be used. Somebody has to confirm.</summary>
    Ready,

    /// <summary>At least one row is faulty, so nothing of the file can be used.</summary>
    Blocked,

    Applied,

    /// <summary>Nobody confirmed in time. The rows are gone, the counts stay.</summary>
    Expired,
}

public enum ImportRowStatus
{
    New,

    /// <summary>The record exists already and stays as it is.</summary>
    Skipped,

    Invalid,
}

/// <summary>One checked file. The file itself is never kept.</summary>
public sealed class ImportBatch : ITenantOwned
{
    public const string Subject = "import";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    public required Guid CreatedByMembershipId { get; init; }

    public required ImportKind Kind { get; init; }

    public required byte[] FileHash { get; init; }

    public required byte[] MappingHash { get; init; }

    /// <summary>What the check found and depended on. Another value later means that the preview is out of date.</summary>
    public required byte[] SourceHash { get; init; }

    public required ImportStatus Status { get; set; }

    public required int RowCount { get; init; }

    public required int ValidCount { get; init; }

    public required int InvalidCount { get; init; }

    public required int SkippedCount { get; init; }

    /// <summary>A row can have more than one error.</summary>
    public required int ErrorCount { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset? AppliedAt { get; set; }

    public int Version { get; set; } = 1;
}

/// <param name="Column">The field, or null when the error is about the whole row.</param>
/// <param name="Code">The reason. It never holds a value of the file.</param>
public sealed record RowIssue(string? Column, string Code);

/// <summary>One row of the file until it is used.</summary>
public sealed class ImportRow : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid BatchId { get; init; }

    /// <summary>The number of the row in the file. The first one below the headers is 1.</summary>
    public required int Position { get; init; }

    public required ImportRowStatus Status { get; init; }

    /// <summary>
    /// Only while the batch waits for its confirmation, else empty. It has no name of a person, and a skipped row has
    /// only the field that names its record.
    /// </summary>
    public List<ImportCell> Data { get; set; } = [];

    public required List<RowIssue> Issues { get; init; }

    /// <summary>The record that the row became.</summary>
    public Guid? CreatedId { get; set; }
}

/// <summary>One value of a row, without the spaces around it. An empty one is left out.</summary>
public sealed record ImportCell(string Field, string Value);
