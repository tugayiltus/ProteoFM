using ProteoFM.Modules.Assets;

namespace ProteoFM.UnitTests;

public sealed class AttributeValueTests
{
    [Theory]
    [InlineData(AttributeType.Text, "Steel", null, null)]
    [InlineData(AttributeType.Number, "12.5", "kW", null)]
    [InlineData(AttributeType.Number, "-3", "kW", null)]
    [InlineData(AttributeType.Number, "12.5", "W", "attribute.unit")]
    [InlineData(AttributeType.Number, "12.5", null, "attribute.unit")]
    [InlineData(AttributeType.Number, "12,5", "kW", "not_supported")]
    [InlineData(AttributeType.Number, "1e3", "kW", "not_supported")]
    [InlineData(AttributeType.Number, "many", "kW", "not_supported")]
    [InlineData(AttributeType.Boolean, "true", null, null)]
    [InlineData(AttributeType.Boolean, "yes", null, "not_supported")]
    [InlineData(AttributeType.Date, "2024-02-29", null, null)]
    [InlineData(AttributeType.Date, "2023-02-29", null, "not_supported")]
    [InlineData(AttributeType.Date, "29.02.2024", null, "not_supported")]
    [InlineData(AttributeType.Choice, "Round", null, null)]
    [InlineData(AttributeType.Choice, "round", null, "not_supported")]
    [InlineData(AttributeType.Text, "Steel", "kW", "attribute.unit")]
    [InlineData(AttributeType.Text, "Ste\0el", null, "not_supported")]
    public void AValueHasToFitItsType(AttributeType type, string value, string? unit, string? error)
    {
        var definition = Define(type);

        var errors = AttributeValues.Validate([definition], [new AttributeValue(definition.Id, value, unit)]);

        Assert.Equal(error is null ? [] : [new AttributeError(definition.Id, error)], errors);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void ARequiredAttributeNeedsAValue(string? value)
    {
        var required = Define(AttributeType.Text, isRequired: true);
        var optional = Define(AttributeType.Number);

        var absent = AttributeValues.Validate([required, optional], []);
        var empty = AttributeValues.Validate(
            [required, optional], [new AttributeValue(required.Id, value), new AttributeValue(optional.Id, value)]);

        Assert.Equal([new AttributeError(required.Id, "required")], absent);
        Assert.Equal([new AttributeError(required.Id, "required")], empty);
    }

    [Fact]
    public void AValueNeedsAnAttributeAndComesOnce()
    {
        var known = Define(AttributeType.Text);
        var unknown = Guid.NewGuid();

        var errors = AttributeValues.Validate(
            [known], [new AttributeValue(known.Id, "a"), new AttributeValue(known.Id, "b"), new AttributeValue(unknown, "c")]);

        Assert.Equal([new AttributeError(known.Id, "not_supported"), new AttributeError(unknown, "not_supported")], errors);
    }

    [Fact]
    public void ATextHasALimit()
    {
        var text = Define(AttributeType.Text);

        Assert.Empty(AttributeValues.Validate([text], [new AttributeValue(text.Id, new string('x', 2000))]));
        Assert.Equal(
            [new AttributeError(text.Id, "too_long")],
            AttributeValues.Validate([text], [new AttributeValue(text.Id, new string('x', 2001))]));
    }

    private static AttributeDefinition Define(AttributeType type, bool isRequired = false) => new()
    {
        Id = Guid.NewGuid(),
        TenantId = Guid.NewGuid(),
        CategoryId = Guid.NewGuid(),
        Key = "key",
        Label = "Label",
        Type = type,
        Unit = type == AttributeType.Number ? "kW" : null,
        Options = type == AttributeType.Choice ? ["Round", "Square"] : [],
        IsRequired = isRequired,
    };
}
