using ProteoFM.Modules.Reliability;
using Xunit;

namespace ProteoFM.UnitTests;

public sealed class RiskMethodTests
{
    private const double Usual = 20;

    private static readonly DateTimeOffset Now = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly Guid Sensor = Guid.CreateVersion7();

    [Fact]
    public void ASensorFarFromItsOwnPastIsASignWithItsFactors()
    {
        var result = Assess(RiskKind.ChannelAnomaly, Hours(recent: 30));

        Assert.True(result.IsSign);
        Assert.Equal(RiskConfidence.High, result.Confidence);
        Assert.Equal(new RiskSource(RiskSourceKind.Channel, Sensor), Assert.Single(result.Sources));
        var mean = Assert.Single(result.Factors);
        Assert.Equal((RiskFactorKind.MeanOfSensor, 30m, 20m), (mean.Kind, mean.Value, mean.Usual));
    }

    [Fact]
    public void ASensorAsUsualIsNoSign()
    {
        var result = Assess(RiskKind.ChannelAnomaly, Hours(recent: Usual));

        Assert.False(result.IsSign);
        Assert.Equal(RiskConfidence.High, result.Confidence);
    }

    [Fact]
    public void AGapIsUnknownAndNeverNormal()
    {
        var silent = Hours(Usual).Where(row => row.HourAt < Now.AddHours(-RiskMethod.RecentHours)).ToList();

        var result = Assess(RiskKind.ChannelAnomaly, silent);

        Assert.False(result.IsSign);
        Assert.Equal((RiskConfidence.Insufficient, RiskReason.SensorGap), (result.Confidence, result.Reason));
        var gap = Assert.Single(result.Factors);
        Assert.Equal((RiskFactorKind.HoursWithoutValues, 24m), (gap.Kind, gap.Value));
    }

    [Fact]
    public void AShortGapIsToldAndLowersTheConfidence()
    {
        var broken = Hours(recent: 30).Where(row => row.HourAt < Now.AddHours(-8)).ToList();

        var result = Assess(RiskKind.ChannelAnomaly, broken);

        Assert.True(result.IsSign);
        Assert.Equal(RiskConfidence.Low, result.Confidence);
        Assert.Equal(8, Assert.Single(result.Factors, row => row.Kind is RiskFactorKind.HoursWithoutValues).Value);
    }

    [Fact]
    public void ANewSensorHasNoPastToCompareWith()
    {
        var young = Hours(recent: 30).Where(row => row.HourAt >= Now.AddDays(-10)).ToList();

        Assert.Equal(RiskConfidence.Insufficient, Assess(RiskKind.ChannelAnomaly, young).Confidence);
    }

    [Fact]
    public void MoreFailuresThanBeforeAreASign()
    {
        var result = Assess(RiskKind.FailureTrend, failures: [-300, -50, -30, -10]);

        Assert.True(result.IsSign);
        Assert.Equal((RiskConfidence.Low, RiskReason.SmallSample), (result.Confidence, result.Reason));
        Assert.Equal(4, result.Sources.Count);
        Assert.False(result.CountsWork);
    }

    [Fact]
    public void AsManyFailuresAsBeforeAreNoSign() =>
        Assert.False(Assess(
            RiskKind.FailureTrend, failures: [-340, -310, -280, -250, -220, -190, -160, -130, -100, -60, -40, -10]).IsSign);

    [Theory]
    [InlineData(RiskReason.FewFailures, -300, -10)]
    [InlineData(RiskReason.ShortHistory, -80, -30, -20, -10)]
    [InlineData(RiskReason.ShortHistory)]
    public void TooFewRecordsGiveNoResult(RiskReason reason, params int[] days)
    {
        var result = Assess(RiskKind.FailureTrend, failures: days);

        Assert.False(result.IsSign);
        Assert.Equal((RiskConfidence.Insufficient, reason), (result.Confidence, result.Reason));
        Assert.Empty(result.Factors);
    }

    [Fact]
    public void AnOpenObservationStaysOpenWhileTheSensorIsSilent()
    {
        var risk = RiskOf(Assess(RiskKind.ChannelAnomaly, Hours(recent: 30)));
        var silent = Hours(Usual).Where(row => row.HourAt < Now.AddHours(-RiskMethod.RecentHours)).ToList();

        RiskSweep.Update(risk, Assess(RiskKind.ChannelAnomaly, silent), Now);

        Assert.Null(risk.EndedAt);
        Assert.Equal((RiskConfidence.Low, RiskReason.SensorGap), (risk.Confidence, risk.Reason));
        Assert.Contains(risk.Factors, row => row.Kind is RiskFactorKind.MeanOfSensor);
        Assert.Contains(risk.Factors, row => row.Kind is RiskFactorKind.HoursWithoutValues);

        RiskSweep.Update(risk, Assess(RiskKind.ChannelAnomaly, Hours(Usual)), Now);

        Assert.Equal(Now, risk.EndedAt);
    }

    [Fact]
    public void ASilentSensorMakesTheHealthUnknownAlsoWhenNothingElseIsWrong()
    {
        var silent = Assess(RiskKind.ChannelAnomaly, []);
        var calm = Assess(RiskKind.FailureTrend, failures: [-340, -300, -260, -220, -180, -140, -100, -20]);

        Assert.Equal(AssetHealthState.Unknown, RiskReader.StateOf([silent, calm], []));
        Assert.Equal(
            AssetHealthState.Good, RiskReader.StateOf([Assess(RiskKind.ChannelAnomaly, Hours(Usual)), calm], []));
        Assert.Equal(
            AssetHealthState.Unknown,
            RiskReader.StateOf([Without(RiskKind.ChannelAnomaly), Without(RiskKind.FailureTrend)], []));
    }

    [Fact]
    public void ARecordIsUsedOnlyFromTheMomentItWasKnown()
    {
        var corrected = new RiskRecords.Downtime(
            Guid.CreateVersion7(), IsPlanned: false, Now.AddDays(-20), Now.AddDays(-20), null,
            [new(Now.AddDays(-5), IsPlanned: true, Now.AddDays(-20))]);
        var late = new RiskRecords.Downtime(
            Guid.CreateVersion7(), IsPlanned: false, Now.AddDays(-30), Now.AddDays(-3), null, []);
        var cancelled = new RiskRecords.Repair(Guid.CreateVersion7(), Now.AddDays(-15), Now.AddDays(-4));
        var records = new RiskRecords([], [corrected, late], [cancelled]);

        Assert.Equal(cancelled.Id, Assert.Single(records.KnownAt(Now.AddDays(-10)).Failures).Source.Id);
        Assert.Equal([late.Id, corrected.Id], records.KnownAt(Now).Failures.Select(row => row.Source.Id));
    }

    [Fact]
    public void ARepairOfADowntimeIsTheSameFailure()
    {
        var work = Guid.CreateVersion7();
        var stop = new RiskRecords.Downtime(
            Guid.CreateVersion7(), IsPlanned: false, Now.AddDays(-2), Now.AddDays(-2), work, []);
        var records = new RiskRecords([], [stop], [new(work, Now.AddDays(-2), null)]);

        Assert.Equal(RiskSourceKind.Downtime, Assert.Single(records.KnownAt(Now).Failures).Source.Kind);
    }

    [Fact]
    public void TheCheckAgainstThePastCountsHitsFalseAlarmsAndMissedFailures()
    {
        var sign = Without(RiskKind.ChannelAnomaly) with { IsSign = true, Confidence = RiskConfidence.High };
        var calm = sign with { IsSign = false };
        var from = Now.AddDays(-70);

        var result = RiskReviewService.Count(
            RiskKind.ChannelAnomaly,
            [
                (Now.AddDays(-70), sign), (Now.AddDays(-60), sign), (Now.AddDays(-40), calm),
                (Now.AddDays(-20), Without(RiskKind.ChannelAnomaly)), (Now.AddDays(-2), sign),
            ],
            [Now.AddDays(-68), Now.AddDays(-38), Now.AddDays(-18)], from, Now, Now);

        Assert.Equal((5, 1, 1), (result.Checks, result.ChecksWithoutData, result.Undecided));
        Assert.Equal((1, 1), (result.Hits, result.FalseAlarms));
        Assert.Equal(
            (3, 1, 1, 1),
            (result.Failures, result.FoundFailures, result.MissedFailures, result.FailuresWithoutData));
        Assert.False(result.IsSampleSufficient);
    }

    private static RiskAssessment Without(RiskKind kind) =>
        new(kind, IsSign: false, RiskConfidence.Insufficient, RiskReason.NoSensor, [], []);

    private static RiskAssessment Assess(
        RiskKind kind, IReadOnlyList<HourMean>? hours = null, IReadOnlyList<int>? failures = null)
    {
        var rows = (failures ?? []).Select(day => new Failure(
            Now.AddDays(day), new(RiskSourceKind.Downtime, Guid.CreateVersion7()))).ToList();
        return RiskMethod.Assess(
            kind, new(hours is null ? [] : [new(Sensor, "°C", hours)], rows, rows.Count == 0 ? null : rows[0].At), Now);
    }

    private static List<HourMean> Hours(double recent)
    {
        var from = Now.AddHours(-RiskMethod.RecentHours);
        var first = from.AddDays(-RiskMethod.UsualDays);
        return [.. Enumerable.Range(0, (int)(Now - first).TotalHours).Select(hour => first.AddHours(hour))
            .Select(at => new HourMean(at, at >= from ? recent : Usual + (at.Hour % 2 == 0 ? 1 : -1)))];
    }

    private static AssetRisk RiskOf(RiskAssessment result) => new()
    {
        Id = Guid.CreateVersion7(),
        TenantId = Guid.CreateVersion7(),
        AssetId = Guid.CreateVersion7(),
        Kind = result.Kind,
        Method = RiskMethod.Name,
        MethodVersion = RiskMethod.Version,
        Confidence = result.Confidence,
        Reason = result.Reason,
        HorizonDays = RiskMethod.HorizonDaysOf(result.Kind),
        Action = result.Action,
        Factors = result.Factors,
        Sources = result.Sources,
        CountsWork = result.CountsWork,
        ObservedAt = Now.AddDays(-1),
        CheckedAt = Now.AddDays(-1),
    };
}
