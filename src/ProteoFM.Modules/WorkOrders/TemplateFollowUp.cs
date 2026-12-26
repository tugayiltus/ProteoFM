using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>When this field of the procedure fails, work from another template opens.</summary>
public sealed class TemplateFollowUp : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid TemplateId { get; init; }

    /// <summary>A field of the procedure of the template. It has the same id in all versions.</summary>
    public required Guid FieldId { get; init; }

    public required Guid OpensTemplateId { get; set; }
}
