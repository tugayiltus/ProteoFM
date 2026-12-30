using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Parts;

/// <summary>
/// One numbered piece that work took out of a store. The line stays as the history of the piece. Until the piece comes
/// back, no other work can take the same number.
/// </summary>
public sealed class SerialUse : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    public required Guid PartId { get; init; }

    /// <summary>In the form that comparisons use, so that a scan and a typed number are the same piece.</summary>
    public required string Serial { get; init; }

    /// <summary>The line of the ledger that took it out. It names the work and the time.</summary>
    public required Guid IssueId { get; init; }

    /// <summary>The line of the ledger that brought it back. Null while the work has it.</summary>
    public Guid? ReturnId { get; set; }
}

/// <summary>What people scan or type in front of a shelf, compared with what the ledger is about to say.</summary>
internal static class ScannedParts
{
    public const string SerialInUse = "stock.serial_in_use";

    private const string Field = "serials";

    /// <summary>Refuses the code of another part. Without a code there is nothing to compare.</summary>
    public static void RequireCode(this Part part, string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return;
        }

        var scanned = code.Trim();
        if (part.Barcode != scanned && part.NormalizedSku != PartService.Normalize(scanned))
        {
            throw new RejectedException(RejectionKind.Conflict, "stock.wrong_code");
        }
    }

    /// <summary>
    /// Notes which pieces this issue takes. The caller has checked the right to issue at the site, the sight of the work and
    /// the place of the store, so nobody else learns whether a number is in use. The refusal never says where it is in use.
    /// The caller saves with <see cref="SerialInUse"/>, so the rule of the database gives the same answer.
    /// </summary>
    /// <param name="needsSerial">Whether the work asks for the number of each piece.</param>
    public static async Task TakeSerialsAsync(
        this ProteoDbContext context, StockMovement issue, IReadOnlyList<string>? serials, bool needsSerial,
        CancellationToken cancellationToken)
    {
        var taken = Read(serials, -issue.Quantity, needsSerial);
        if (await context.SerialUses.AnyAsync(
            row => row.PartId == issue.PartId && row.ReturnId == null && taken.Contains(row.Serial), cancellationToken))
        {
            throw new RejectedException(RejectionKind.Conflict, SerialInUse);
        }

        context.AddRange(taken.Select(serial => new SerialUse
        {
            Id = Guid.CreateVersion7(),
            TenantId = issue.TenantId,
            FacilityId = issue.FacilityId,
            PartId = issue.PartId,
            Serial = serial,
            IssueId = issue.Id,
        }));
    }

    /// <summary>Notes which pieces came back. Only pieces that this issue took and that are still out can.</summary>
    public static async Task ReturnSerialsAsync(
        this ProteoDbContext context, StockMovement issue, StockMovement movement, IReadOnlyList<string>? serials,
        CancellationToken cancellationToken)
    {
        var uses = await context.SerialUses.Where(row => row.IssueId == issue.Id).ToListAsync(cancellationToken);
        var returned = Read(serials, movement.Quantity, uses.Count > 0);
        foreach (var serial in returned)
        {
            var use = uses.Find(row => row.Serial == serial && row.ReturnId is null)
                ?? throw new RejectedException(RejectionKind.Conflict, "stock.serial_not_issued");
            use.ReturnId = movement.Id;
        }
    }

    private static List<string> Read(IReadOnlyList<string>? serials, decimal quantity, bool isNeeded)
    {
        if (serials is not { Count: > 0 })
        {
            RejectedException.ThrowIfAny(
                isNeeded ? new Dictionary<string, string[]> { [Field] = ["required"] } : []);
            return [];
        }

        var read = serials.Where(serial => !string.IsNullOrWhiteSpace(serial)).Select(PartService.Normalize)
            .Distinct(StringComparer.Ordinal).ToList();
        return read.Count == serials.Count && read.Count == quantity && read.TrueForAll(
            serial => serial.Length <= Lengths.Name && FieldChecks.CanBeStored(serial))
            ? read
            : throw FieldChecks.NotSupported(Field);
    }
}
