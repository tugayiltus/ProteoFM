namespace ProteoFM.Modules.Procedures;

/// <summary>What a number and a score have in common: the values that can be entered and those that are expected.</summary>
internal sealed record NumberScale(decimal Minimum, decimal Maximum, int Precision, ExpectedRange? Expected)
{
    public bool HasSoundPrecision => Precision is >= 0 and <= ProcedureLimits.FinestPrecision;

    /// <summary>Both limits can be entered themselves. Ask for the precision first.</summary>
    public bool HasSoundLimits => Minimum <= Maximum && FitsPrecision(Minimum) && FitsPrecision(Maximum);

    /// <summary>Ask for the precision first.</summary>
    public bool HasSoundExpectation => Expected is null
        || (Minimum <= Expected.Minimum
            && Expected.Minimum <= Expected.Maximum
            && Expected.Maximum <= Maximum
            && FitsPrecision(Expected.Minimum)
            && FitsPrecision(Expected.Maximum));

    /// <returns>Nothing for a field that takes no number.</returns>
    public static NumberScale? Of(ProcedureField field) => field switch
    {
        NumberField number => new NumberScale(number.Minimum, number.Maximum, number.Precision, number.Expected),
        ScoreField score => new NumberScale(score.Minimum, score.Maximum, Precision: 0, score.Expected),
        _ => null,
    };

    /// <summary>Zeros at the end do not count: 1.50 fits one digit.</summary>
    public bool FitsPrecision(decimal value) => decimal.Round(value, Precision) == value;

    public bool IsWithinLimits(decimal value) => value >= Minimum && value <= Maximum;

    public bool IsOutsideExpected(decimal value) =>
        Expected is not null && (value < Expected.Minimum || value > Expected.Maximum);

    /// <summary>
    /// Whether an allowed value can fulfil the comparison. Both limits can be entered, so for everything but "equal" it is
    /// enough to try the limit that is nearest.
    /// </summary>
    public bool CanHold(FieldCondition condition) => condition switch
    {
        OutsideExpectedCondition => IsOutsideExpected(Minimum) || IsOutsideExpected(Maximum),
        NumberCondition number => number.Comparison switch
        {
            NumberComparison.Equal => IsWithinLimits(number.Value) && FitsPrecision(number.Value),
            NumberComparison.Less => Minimum < number.Value,
            NumberComparison.LessOrEqual => Minimum <= number.Value,
            NumberComparison.Greater => Maximum > number.Value,
            NumberComparison.GreaterOrEqual => Maximum >= number.Value,
            _ => true,
        },
        _ => true,
    };
}
