using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Assets;

public enum AttributeGroup
{
    Physical,
    Functional,
}

public enum AttributeType
{
    Text,
    Number,
    Boolean,
    Date,
    Choice,
}

/// <summary>One attribute of a category. It becomes inactive instead of disappearing while assets have a value.</summary>
public sealed class AttributeDefinition : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid CategoryId { get; init; }

    /// <summary>Names the attribute for good. The label can change.</summary>
    public required string Key { get; init; }

    public AttributeGroup Group { get; set; }

    public string Label { get; set; } = string.Empty;

    public AttributeType Type { get; set; }

    /// <summary>Only for numbers.</summary>
    public string? Unit { get; set; }

    /// <summary>Only for choices.</summary>
    public IReadOnlyList<string> Options { get; set; } = [];

    public bool IsRequired { get; set; }

    public int Position { get; set; }

    public bool IsActive { get; set; } = true;
}

/// <summary>The value of one attribute of one asset, in the form that <see cref="AttributeValues"/> accepts.</summary>
public sealed class AssetAttributeValue : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid AssetId { get; init; }

    public required Guid DefinitionId { get; init; }

    public required string Value { get; set; }
}
