using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Organizations;

/// <summary>A part of the organization. Departments form a tree that does not depend on the sites.</summary>
public sealed class Department : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public Guid? ParentId { get; set; }

    public Guid? ManagerMembershipId { get; set; }

    public required string Code { get; set; }

    public required string Name { get; set; }

    public bool IsActive { get; set; } = true;

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}

public sealed class DepartmentMember : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid DepartmentId { get; init; }

    public required Guid MembershipId { get; init; }
}
