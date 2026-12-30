using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>A part that work made with a template needs.</summary>
public sealed class TemplatePart : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid TemplateId { get; init; }

    public required Guid PartId { get; init; }

    public required decimal Quantity { get; set; }

    /// <summary>What the person takes along as well, in case something breaks.</summary>
    public required decimal SpareQuantity { get; set; }

    /// <summary>Whether each piece is named by its serial number when it is handed out.</summary>
    public required bool NeedsSerial { get; set; }
}

/// <summary>
/// What a template brought into work besides its parts. The cost is what somebody expected; it never becomes a cost entry.
/// </summary>
public sealed class WorkMaterials : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid WorkOrderId { get; init; }

    public decimal? ExpectedCost { get; set; }

    public string? Currency { get; set; }

    /// <summary>The published version that has the document. A later version changes nothing for this work.</summary>
    public Guid? ProcedureVersionId { get; set; }

    public Guid? DocumentId { get; set; }

    /// <summary>The company that usually does this. Nobody is asked or ordered by it.</summary>
    public Guid? VendorId { get; set; }

    /// <summary>Whether the work starts only when its parts are there.</summary>
    public bool RequiresParts { get; set; }
}
