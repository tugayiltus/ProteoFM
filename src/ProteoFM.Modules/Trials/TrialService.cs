using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Trials;

public enum TrialState
{
    /// <summary>This installation has no trials, so there is no limit.</summary>
    NotOffered,

    /// <summary>The administrator can start the trial. Until then there is no limit.</summary>
    Available,

    Running,

    Ended,

    /// <summary>The operator lets the organization go on without the limits of a trial.</summary>
    Continued,
}

/// <summary>What the organization can do now, and until when.</summary>
/// <param name="DataKeptUntil">Until when the data stays after the end. Null without a trial or without a limit.</param>
/// <param name="CanWrite">False when the end of the trial leaves only reading.</param>
/// <param name="Administration">Only for an administrator.</param>
public sealed record Entitlement(
    TrialState State, DateTimeOffset? StartedAt, DateTimeOffset? EndsAt, DateTimeOffset? DataKeptUntil, bool CanWrite,
    TrialAdministration? Administration);

/// <summary>What an administrator can do about the trial and its samples.</summary>
/// <param name="TrialDays">How long a trial lasts that starts now.</param>
/// <param name="KeepDataDays">How long the data then stays after the end. Null without a limit.</param>
/// <param name="ContactUrl">Where to ask how to go on, when the operator names an address.</param>
/// <param name="Samples">Null while there are none.</param>
public sealed record TrialAdministration(
    bool CanStart, int TrialDays, int? KeepDataDays, string? ContactUrl, bool CanAddSamples, SampleSummary? Samples);

/// <summary>Starts the trial of an organization and tells what is possible.</summary>
public sealed class TrialService(
    ProteoDbContext context, OrganizationAccess access, SampleSetService samples, TrialGate gate, EventRecorder events,
    IOptions<TrialOptions> options, TimeProvider clock)
{
    public const string AuditSubject = "trial_period";

    public Task<Entitlement> ReadAsync(ActiveSession active, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, DescribeAsync, cancellationToken);
    }

    /// <summary>Starts the trial. When there is one already, its dates stay and come back.</summary>
    public Task<Entitlement> StartAsync(ActiveSession active, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.ManageOrgSettings, async token =>
        {
            await access.LockAsync(active, Permission.ManageOrgSettings, token);
            if (!options.Value.Enabled)
            {
                throw new RejectedException(RejectionKind.Unavailable, "trial.unavailable");
            }

            if (!await context.TrialPeriods.AnyAsync(token))
            {
                var now = clock.GetUtcNow();
                var end = now.AddDays(options.Value.Days);
                var period = new TrialPeriod
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = active.TenantId,
                    StartedAt = now,
                    EndsAt = end,
                    DataKeptUntil = options.Value.KeepDataDays is { } days ? end.AddDays(days) : null,
                    StartedBy = active.UserId,
                };
                context.Add(period);
                events.Audit("trial.started", AuditSubject, period.Id, active.UserId);
                await context.SaveChangesAsync(token);
            }

            return await DescribeAsync(await context.ReadGrantsAsync(active.UserId, token), token);
        }, cancellationToken);
    }

    /// <summary>False when the trial is over and the operator chose that people then only read.</summary>
    public async Task<bool> MayWriteAsync(ActiveSession active, CancellationToken cancellationToken) =>
        options.Value is not { Enabled: true, AtEnd: TrialEnd.ReadOnly }
        || await (active.VendorId is null
            ? access.ExecuteForMemberAsync(active, (_, token) => gate.MayWriteAsync(token), cancellationToken)
            : access.ExecuteForVendorAsync(active, (_, token) => gate.MayWriteAsync(token), cancellationToken));

    private async Task<Entitlement> DescribeAsync(
        IReadOnlyCollection<AccessGrant> grants, CancellationToken cancellationToken)
    {
        var period = await FindAsync(cancellationToken);
        var state = StateOf(period);
        var shown = state is TrialState.NotOffered ? null : period;
        var isAdministrator = AccessRules.ScopeOf(grants, Permission.ManageOrgSettings) is { IsWholeOrganization: true };
        return new Entitlement(
            state, shown?.StartedAt, shown?.EndsAt, shown?.DataKeptUntil, CanWrite(state),
            isAdministrator ? await DescribeAdministrationAsync(state, cancellationToken) : null);
    }

    private async Task<TrialAdministration> DescribeAdministrationAsync(
        TrialState state, CancellationToken cancellationToken)
    {
        var present = await samples.FindAsync(cancellationToken);
        return new TrialAdministration(
            state is TrialState.Available, options.Value.Days, options.Value.KeepDataDays,
            state is TrialState.NotOffered ? null : options.Value.ContactUrl,
            state is TrialState.Running && present is null, present);
    }

    private Task<TrialPeriod?> FindAsync(CancellationToken cancellationToken) =>
        context.TrialPeriods.AsNoTracking().SingleOrDefaultAsync(cancellationToken);

    private TrialState StateOf(TrialPeriod? period) => TrialRules.StateOf(options.Value, period, clock.GetUtcNow());

    private bool CanWrite(TrialState state) => TrialRules.CanWrite(options.Value, state);
}
