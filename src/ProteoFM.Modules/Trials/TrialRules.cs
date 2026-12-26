namespace ProteoFM.Modules.Trials;

/// <summary>The state of a trial follows from its dates, so no job has to end it.</summary>
public static class TrialRules
{
    public static TrialState StateOf(TrialOptions options, TrialPeriod? period, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(options);
        return (options.Enabled, period) switch
        {
            (false, _) => TrialState.NotOffered,
            (true, null) => TrialState.Available,
            (true, { ContinuedAt: not null }) => TrialState.Continued,
            _ => now < period!.EndsAt ? TrialState.Running : TrialState.Ended,
        };
    }

    public static bool CanWrite(TrialOptions options, TrialState state)
    {
        ArgumentNullException.ThrowIfNull(options);
        return state is not TrialState.Ended || options.AtEnd is not TrialEnd.ReadOnly;
    }
}
