using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>Fills the form of new work. Work that was made with it keeps its own values.</summary>
public sealed class WorkOrderTemplate : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required string Name { get; set; }

    public required string Title { get; set; }

    public required string Description { get; set; }

    public required Guid WorkTypeId { get; set; }

    public required WorkPriority Priority { get; set; }

    public int? EstimateMinutes { get; set; }

    /// <summary>The department whose queue gets the work.</summary>
    public Guid? DepartmentId { get; set; }

    /// <summary>The procedure that new work follows, in the version that is the newest at that moment.</summary>
    public Guid? ProcedureId { get; set; }

    /// <summary>What the work usually costs. It is copied into the work and never counted as a cost.</summary>
    public decimal? ExpectedCost { get; set; }

    public string? Currency { get; set; }

    /// <summary>A file of the procedure.</summary>
    public Guid? DocumentId { get; set; }

    /// <summary>The company that usually does the work.</summary>
    public Guid? VendorId { get; set; }

    /// <summary>Whether the work starts only when its parts are there.</summary>
    public bool RequiresParts { get; set; }

    public bool IsActive { get; set; } = true;

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}
