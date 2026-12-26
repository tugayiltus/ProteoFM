using ProteoFM.Modules.Data;
using ProteoFM.Modules.Organizations;

namespace ProteoFM.Modules.Procedures;

/// <summary>
/// One procedure of the library with its draft. What a person searches by belongs to the procedure and counts at once; the
/// fields count only after they are published.
/// </summary>
public sealed class Procedure : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    /// <summary>Unique in the organization. Tells two procedures with the same title apart.</summary>
    public required string Code { get; set; }

    public required string Title { get; set; }

    public required string Description { get; set; }

    public BusinessSector? Sector { get; set; }

    public string? SubSector { get; set; }

    /// <summary>The kind of equipment that it is made for.</summary>
    public Guid? AssetCategoryId { get; set; }

    public Guid? WorkTypeId { get; set; }

    /// <summary>The form of <see cref="ProcedureJson"/>. It can have faults, which stand in the way of publishing only.</summary>
    public required string Draft { get; set; }

    /// <summary>The ready form that it was copied from. Empty for every other procedure, and never changed.</summary>
    public string? GalleryCode { get; init; }

    /// <summary>The version of the ready form at the moment of the copy.</summary>
    public int? GalleryVersion { get; init; }

    /// <summary>An archived procedure stays as it is until somebody brings it back.</summary>
    public bool IsActive { get; set; } = true;

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>One number for the procedure and its draft.</summary>
    public int Version { get; set; } = 1;
}
