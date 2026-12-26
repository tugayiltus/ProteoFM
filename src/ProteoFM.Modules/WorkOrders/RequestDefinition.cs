using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>
/// One service that people can ask for in the portal, with its one draft. What the portal shows is in
/// <see cref="RequestDefinitionVersion"/>.
/// </summary>
public sealed class RequestDefinition : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid CategoryId { get; set; }

    /// <summary>Goes into the next version. The portal shows the title of the version.</summary>
    public required string Title { get; set; }

    /// <summary>Goes into the next version. Can be empty.</summary>
    public required string Description { get; set; }

    /// <summary>The name of a symbol that the client knows.</summary>
    public string? Icon { get; set; }

    /// <summary>The order among the services of one category.</summary>
    public int Position { get; set; }

    /// <summary>Where the service is open. Empty: in every facility.</summary>
    public required List<Guid> FacilityIds { get; set; }

    /// <summary>For whose members the service is open. Empty: for everybody.</summary>
    public required List<Guid> DepartmentIds { get; set; }

    /// <summary>The fields as <see cref="Procedures.ProcedureJson"/> writes them. They can have faults.</summary>
    public required string Draft { get; set; }

    /// <summary>False for an archived service. Nobody can ask for it, and its requests stay readable.</summary>
    public bool IsActive { get; set; } = true;

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}

/// <summary>What was published. Nobody can change or delete it, because requests are read with it.</summary>
public sealed class RequestDefinitionVersion : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid DefinitionId { get; init; }

    /// <summary>1, 2, 3 and so on for one service.</summary>
    public required int Number { get; init; }

    public required string Title { get; init; }

    public required string Description { get; init; }

    /// <summary>The fields as <see cref="Procedures.ProcedureJson"/> writes them, without faults.</summary>
    public required string Definition { get; init; }

    public required DateTimeOffset PublishedAt { get; init; }
}

/// <summary>What a person entered in the form of one request. The labels are in the version.</summary>
public sealed class RequestAnswerSet : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid WorkOrderId { get; init; }

    public required Guid DefinitionVersionId { get; init; }

    /// <summary>A list of <see cref="RequestAnswer"/>, only for fields that the person saw.</summary>
    public required string Answers { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
