using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.Federation;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Assistance;

/// <param name="IsOn">Off means that nothing goes to this server.</param>
/// <param name="Address">Its base address. The operator has to approve the host.</param>
/// <param name="HasKey">Whether an access key is stored. The key itself never comes back.</param>
public sealed record AssistanceServerItem(bool IsOn, string? Address, bool HasKey);

/// <summary>What servers outside the installation may do for the organization.</summary>
/// <param name="Transcription">Writes out recordings.</param>
/// <param name="Drafting">Drafts work from a source.</param>
/// <param name="SendsSensitive">Whether they may see what is sensitive or has no category yet.</param>
/// <param name="Version">Has to come back with a change. 0 before the first.</param>
/// <param name="Explains">Whether the drafting server also gets counted facts and names possible explanations.</param>
/// <param name="SuggestsSteps">Whether the server for drafts may read manuals and suggest steps from them.</param>
public sealed record AssistanceSettingsItem(
    AssistanceServerItem Transcription, AssistanceServerItem Drafting, bool SendsSensitive, int Version,
    bool Explains, bool SuggestsSteps);

/// <param name="Key">Null keeps the stored key while the address stays the same. An empty text removes it.</param>
public sealed record AssistanceServerChange([property: JsonRequired] bool IsOn, string? Address, string? Key);

/// <summary>Replaces the settings.</summary>
/// <param name="Explains">Left out: it stays as it is. It uses the address and the key of the drafting server.</param>
/// <param name="SuggestsSteps">Needs the address of the server for drafts. Left out, it stays as it is.</param>
public sealed record AssistanceSettingsChange(
    [property: JsonRequired] AssistanceServerChange Transcription, [property: JsonRequired] AssistanceServerChange Drafting,
    [property: JsonRequired] bool SendsSensitive, [property: JsonRequired] int Version, bool? Explains = null,
    bool? SuggestsSteps = null);

/// <summary>Keeps the decision of the organization about its assistants (ADR-0080).</summary>
public sealed class AssistanceSettingsService(
    ProteoDbContext context, OrganizationAccess access, ApprovedDestinations destinations, AssistanceSecrets secrets,
    IdempotencyGuard idempotency, EventRecorder events)
{
    internal const int LongestAddress = 500;
    internal const int LongestKey = 500;
    private const string Subject = "organization";
    private const string VersionConflict = "version.conflict";

    public Task<AssistanceSettingsItem> ReadAsync(ActiveSession active, CancellationToken cancellationToken) =>
        access.ExecuteAsync(
            active, Permission.ManageOrgSettings,
            async token => Describe(await context.AssistanceSettings.AsNoTracking().SingleOrDefaultAsync(token)),
            cancellationToken);

    public Task<AssistanceSettingsItem> UpdateAsync(
        ActiveSession active, AssistanceSettingsChange change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        var errors = new Dictionary<string, string[]>();
        var transcription = Check(errors, "transcription", change.Transcription);
        var drafting = Check(errors, "drafting", change.Drafting);
        RejectedException.ThrowIfAny(errors);
        return access.ExecuteAsync(active, Permission.ManageOrgSettings, async token =>
        {
            await idempotency.EnterAsync(key, token);
            await access.LockAsync(active, Permission.ManageOrgSettings, token);
            var row = await context.AssistanceSettings.SingleOrDefaultAsync(token);
            if (change.Version != (row?.Version ?? 0))
            {
                throw new RejectedException(RejectionKind.Conflict, VersionConflict);
            }

            if (row is null)
            {
                row = new AssistanceSettings { TenantId = active.TenantId };
                context.Add(row);
            }
            else
            {
                row.Version++;
            }

            var explains = change.Explains ?? row.Explains;
            var suggestsSteps = change.SuggestsSteps ?? row.SuggestsSteps;
            if ((explains || suggestsSteps) && drafting is null)
            {
                RejectedException.ThrowIfAny(new Dictionary<string, string[]> { ["drafting.address"] = ["required"] });
            }

            row.TranscriptionKey = KeyOf(
                AssistanceService.Transcription, change.Transcription, transcription, row.TranscriptionAddress,
                row.TranscriptionKey);
            row.DraftingKey = KeyOf(
                AssistanceService.Drafting, change.Drafting, drafting, row.DraftingAddress, row.DraftingKey);
            row.Transcribes = change.Transcription.IsOn;
            row.TranscriptionAddress = transcription;
            row.Drafts = change.Drafting.IsOn;
            row.Explains = explains;
            row.DraftingAddress = drafting;
            row.SuggestsSteps = suggestsSteps;
            row.SendsSensitive = change.SendsSensitive;
            events.Audit(
                "assistance.settings_changed", Subject, active.TenantId, active.UserId,
                new { row.Transcribes, row.Drafts, row.Explains, row.SuggestsSteps, row.SendsSensitive });
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync(VersionConflict, token);
            return Describe(row);
        }, cancellationToken);

        // A key must never reach a server that it was not entered for.
        byte[]? KeyOf(
            AssistanceService service, AssistanceServerChange server, string? address, string? oldAddress, byte[]? stored) =>
            server.Key is null && address == oldAddress
                ? stored
                : address is null || string.IsNullOrEmpty(server.Key)
                    ? null
                    : secrets.Protect(active.TenantId, service, address, server.Key);
    }

    private static AssistanceSettingsItem Describe(AssistanceSettings? row) => row is null
        ? new AssistanceSettingsItem(
            new AssistanceServerItem(false, null, false), new AssistanceServerItem(false, null, false), false, 0, false,
            false)
        : new AssistanceSettingsItem(
            new AssistanceServerItem(row.Transcribes, row.TranscriptionAddress, row.TranscriptionKey is not null),
            new AssistanceServerItem(row.Drafts, row.DraftingAddress, row.DraftingKey is not null),
            row.SendsSensitive, row.Version, row.Explains, row.SuggestsSteps);

    /// <returns>The address as it is stored.</returns>
    private string? Check(Dictionary<string, string[]> errors, string server, AssistanceServerChange? change)
    {
        if (change is null)
        {
            errors[server] = ["required"];
            return null;
        }

        var field = $"{server}.address";
        errors.CheckOptionalText($"{server}.key", change.Key, LongestKey);
        errors.CheckOptionalText(field, change.Address, LongestAddress);
        var address = string.IsNullOrWhiteSpace(change.Address) ? null : change.Address.Trim();
        if (address is null)
        {
            if (change.IsOn)
            {
                errors[field] = ["required"];
            }
        }
        else if (!errors.ContainsKey(field))
        {
            if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || !ApprovedDestinations.IsWebAddress(uri)
                || uri.Query.Length > 0 || uri.Fragment.Length > 0)
            {
                errors[field] = ["invalid"];
            }
            else if (!destinations.Allows(uri))
            {
                errors[field] = ["destination_not_approved"];
            }
        }

        return address;
    }
}
