using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Vendors;

public enum VendorKind
{
    /// <summary>Comes to a site and works there.</summary>
    Service,

    /// <summary>Delivers parts and material.</summary>
    Supplier,
    ServiceAndSupplier,
}

/// <summary>A company from outside that works for the organization or delivers to it.</summary>
public sealed class Vendor : ITenantOwned
{
    public const string Subject = "vendor";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required VendorKind Kind { get; set; }

    public required string Name { get; set; }

    /// <summary>What another system, for example the accounting, calls the vendor.</summary>
    public string? ExternalCode { get; set; }

    /// <summary>In words where the vendor comes to, for example a city. The sites say where it may work.</summary>
    public string? ServiceArea { get; set; }

    public string? Website { get; set; }

    public string? Address { get; set; }

    public string? ContactName { get; set; }

    public string? ContactEmail { get; set; }

    public string? ContactPhone { get; set; }

    /// <summary>A vendor out of use gets no new work, and its people reach nothing any more.</summary>
    public bool IsActive { get; set; } = true;

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}

/// <summary>A site that the vendor may work at.</summary>
public sealed class VendorSite : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid VendorId { get; init; }

    public required Guid FacilityId { get; init; }
}

/// <summary>A service that the vendor offers. A vendor without any takes work of every category.</summary>
public sealed class VendorCategory : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid VendorId { get; init; }

    public required Guid CategoryId { get; init; }
}

/// <summary>A part that the vendor delivers.</summary>
public sealed class VendorPart : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid VendorId { get; init; }

    public required Guid PartId { get; init; }
}

/// <summary>An asset that the vendor looks after. The asset can move to another site, so the link names none.</summary>
public sealed class VendorAsset : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid VendorId { get; init; }

    public required Guid AssetId { get; init; }
}
