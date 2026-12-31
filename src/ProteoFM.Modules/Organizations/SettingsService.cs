using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Organizations;

/// <param name="Name">What people see.</param>
/// <param name="Slug">What people type to sign in. It cannot change.</param>
/// <param name="DefaultLocale">The language of people who have not chosen one.</param>
/// <param name="TimeZone">An IANA name, for people who have not chosen one.</param>
/// <param name="LogoId">Changes with the logo. Null means that there is none to show.</param>
/// <param name="LogoState">What is known about the logo that was chosen last. Null without one.</param>
/// <param name="Version">Has to be sent back with a change.</param>
/// <param name="PersonalDataNote">What the organization says about keeping and deleting personal data, if anything.</param>
/// <param name="RepeatDays">The days in which a second fault of the same kind at the same asset counts as a repeated one.</param>
public sealed record OrganizationSettings(
    string Name, string Slug, string DefaultLocale, string TimeZone, Guid? LogoId, FileScanState? LogoState,
    int Version, string? PersonalDataNote = null, int RepeatDays = Tenant.DefaultRepeatDays);

/// <param name="PersonalDataNote">Without it the text stays, because older clients do not know it. An empty one removes it.</param>
/// <param name="RepeatDays">Without it the number stays, for the same reason.</param>
public sealed record OrganizationSettingsChange(
    string? Name, string? DefaultLocale, string? TimeZone, int Version, string? PersonalDataNote = null,
    int? RepeatDays = null);

public enum SetupStep
{
    Logo,
    Locations,
    Members,
    Categories,
    Assets,
}

public sealed record SetupStepItem(SetupStep Step, bool IsDone);

/// <summary>The settings of an organization, and what is left to do in a new one.</summary>
public sealed class SettingsService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events)
{
    /// <summary>Every member may read them: the pages show the name and the logo.</summary>
    public Task<OrganizationSettings> ReadAsync(ActiveSession active, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(
            active,
            async (_, token) => await DescribeAsync(
                await context.Tenants.AsNoTracking().SingleAsync(row => row.Id == active.TenantId, token), token),
            cancellationToken);
    }

    public Task<OrganizationSettings> UpdateAsync(
        ActiveSession active, OrganizationSettingsChange change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        Validate(change);
        return access.ExecuteAsync(active, Permission.ManageOrgSettings, async token =>
        {
            await idempotency.EnterAsync(key, token);
            await access.LockAsync(active, Permission.ManageOrgSettings, token);
            var tenant = await context.Tenants.SingleAsync(row => row.Id == active.TenantId, token);
            if (tenant.Version != change.Version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            tenant.Name = change.Name!.Trim();
            tenant.DefaultLocale = change.DefaultLocale!;
            tenant.TimeZone = change.TimeZone!;
            if (change.PersonalDataNote is { } note)
            {
                tenant.PersonalDataNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
            }

            tenant.RepeatDays = change.RepeatDays ?? tenant.RepeatDays;
            tenant.Version++;
            events.Audit(
                "organization.settings_changed", "organization", tenant.Id, active.UserId, new { tenant.Version });
            idempotency.Complete(key, location);
            await context.SaveChangesAsync(token);
            return await DescribeAsync(tenant, token);
        }, cancellationToken);
    }

    /// <summary>Computed from the data, so a step is done no matter how or when somebody did it.</summary>
    public Task<IReadOnlyList<SetupStepItem>> ReadSetupStepsAsync(
        ActiveSession active, CancellationToken cancellationToken) =>
        access.ExecuteAsync<IReadOnlyList<SetupStepItem>>(active, Permission.ManageOrgSettings, async token =>
        [
            new(SetupStep.Logo, await context.Files.AnyAsync(
                row => row.Purpose == FilePurpose.Logo && row.ScanState != FileScanState.Refused
                    && row.ScanState != FileScanState.Uncheckable, token)),
            new(SetupStep.Locations, await context.Locations.AnyAsync(row => row.IsActive, token)),
            new(SetupStep.Members, await context.Memberships.CountAsync(
                row => row.IsActive && row.VendorId == null, token) > 1),
            new(SetupStep.Categories, await context.AssetCategories.AnyAsync(row => row.IsActive, token)),
            new(SetupStep.Assets, await context.Assets.AnyAsync(row => row.IsActive, token)),
        ], cancellationToken);

    private static void Validate(OrganizationSettingsChange change)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", change.Name, Lengths.Name);
        errors.CheckOptionalText("personalDataNote", change.PersonalDataNote, Lengths.Comment);
        if (change.DefaultLocale is null || !Languages.IsSupported(change.DefaultLocale))
        {
            errors["defaultLocale"] = ["not_supported"];
        }

        if (change.TimeZone is null || !TimeZoneNames.IsSupported(change.TimeZone))
        {
            errors["timeZone"] = ["not_supported"];
        }

        if (change.RepeatDays is < 1 or > Tenant.MostRepeatDays)
        {
            errors["repeatDays"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    private async Task<OrganizationSettings> DescribeAsync(Tenant tenant, CancellationToken cancellationToken)
    {
        var logo = await context.Files.Where(row => row.Purpose == FilePurpose.Logo)
            .Select(row => new { row.Id, row.ScanState }).SingleOrDefaultAsync(cancellationToken);
        return new OrganizationSettings(
            tenant.Name, tenant.Slug, tenant.DefaultLocale, tenant.TimeZone,
            logo?.ScanState == FileScanState.Clean ? logo.Id : null, logo?.ScanState, tenant.Version,
            tenant.PersonalDataNote, tenant.RepeatDays);
    }
}
