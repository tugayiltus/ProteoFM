using ProteoFM.Modules.Measurements;

namespace ProteoFM.UnitTests;

public sealed class MeasurementLimitTests
{
    [Theory]
    [InlineData(LimitOperator.Above, 250, false)]
    [InlineData(LimitOperator.Above, 251, true)]
    [InlineData(LimitOperator.AtOrAbove, 249, false)]
    [InlineData(LimitOperator.AtOrAbove, 250, true)]
    [InlineData(LimitOperator.Below, 210, false)]
    [InlineData(LimitOperator.Below, 209, true)]
    [InlineData(LimitOperator.AtOrBelow, 211, false)]
    [InlineData(LimitOperator.AtOrBelow, 210, true)]
    [InlineData(LimitOperator.Outside, 210, false)]
    [InlineData(LimitOperator.Outside, 250, false)]
    [InlineData(LimitOperator.Outside, 209, true)]
    [InlineData(LimitOperator.Outside, 251, true)]
    public void OnlyThePassedLimitIsBroken(LimitOperator way, int value, bool isBroken)
    {
        var limit = new MeasurementLimit
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            MeterId = Guid.NewGuid(),
            Number = 1,
            ValidFrom = DateTimeOffset.UnixEpoch,
            Operator = way,
            Lower = way is LimitOperator.Above or LimitOperator.AtOrAbove ? null : 210,
            Upper = way is LimitOperator.Below or LimitOperator.AtOrBelow ? null : 250,
            MakesWork = false,
            CreatedBy = Guid.NewGuid(),
            CreatedAt = DateTimeOffset.UnixEpoch,
        };

        Assert.Equal(isBroken, limit.IsBrokenBy(value));
    }
}
