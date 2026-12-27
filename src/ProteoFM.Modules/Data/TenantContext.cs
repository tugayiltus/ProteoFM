namespace ProteoFM.Modules.Data;

/// <summary>A record that belongs to exactly one tenant.</summary>
public interface ITenantOwned
{
    Guid TenantId { get; }
}

/// <summary>The tenant and person a unit of work acts for.</summary>
/// <param name="VendorId">The vendor of a person from outside. The database then opens the rows of that vendor only (ADR-0063).</param>
public sealed record TenantScope(Guid TenantId, Guid? UserId, Guid? VendorId = null);

/// <summary>Holds the scope of the running unit of work. Empty means no access.</summary>
public sealed class TenantContext
{
    public TenantScope? Current { get; internal set; }

    /// <summary>The samples that new records belong to. Null marks nothing.</summary>
    internal Guid? SampleSetId { get; set; }

    /// <summary>True while a rule changes work. What it does starts no other rule (ADR-0065).</summary>
    internal bool IsRuleActing { get; set; }
}
