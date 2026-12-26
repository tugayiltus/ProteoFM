using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.FieldService;

/// <summary>How a call reached the organization.</summary>
public enum CallChannel
{
    Phone,
    Email,
    InPerson,

    /// <summary>Another department of the organization asked for it.</summary>
    Department,
}

/// <summary>A call that somebody took. Its work order holds the site, the state and the person (ADR-0056).</summary>
public sealed class ServiceCall : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid WorkOrderId { get; init; }

    public required CallChannel Channel { get; init; }

    /// <summary>The number of the document that came with the call, such as an order of the customer.</summary>
    public string? DocumentNumber { get; init; }

    public required string CallerName { get; init; }

    /// <summary>In international form. Personal data: only the planners of the site read it.</summary>
    public string? CallerPhone { get; init; }

    /// <summary>The department that asks. Set for this channel at least.</summary>
    public Guid? DepartmentId { get; init; }

    /// <summary>Where the fault is, in the words of the caller.</summary>
    public string? PlaceNote { get; init; }

    /// <summary>The point of the fault. It never comes from the device of a technician.</summary>
    public double? Latitude { get; init; }

    public double? Longitude { get; init; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
