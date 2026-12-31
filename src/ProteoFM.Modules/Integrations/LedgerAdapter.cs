using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace ProteoFM.Modules.Integrations;

/// <summary>What the ledger gets. It names no person, and labour is only its minutes and its amount.</summary>
/// <param name="LineId">The key of the line. It is the same in every attempt.</param>
/// <param name="BookedOn">The day of the cost at its site. A correction has the day of the line that it corrects.</param>
/// <param name="CostCentre">The code of the department that pays, or empty.</param>
/// <param name="CorrectsNumber">For a correction, the number that the ledger gave the first line.</param>
public sealed record LedgerPosting(
    [property: JsonRequired] Guid LineId, [property: JsonRequired] string SourceSystem,
    [property: JsonRequired] string WorkOrderNumber, [property: JsonRequired] LedgerLineKind Kind,
    [property: JsonRequired] DateOnly BookedOn, [property: JsonRequired] decimal Quantity,
    [property: JsonRequired] LedgerUnit Unit, [property: JsonRequired] decimal Amount,
    [property: JsonRequired] string Currency, string? CostCentre, string? CorrectsNumber);

/// <summary>Either the number of the line in the ledger or the reason why the ledger does not take it.</summary>
public sealed record LedgerAnswer
{
    private LedgerAnswer(string? number, LedgerProblem? refusal) => (Number, Refusal) = (number, refusal);

    public string? Number { get; }

    public LedgerProblem? Refusal { get; }

    public static LedgerAnswer Accepted(string number) => new(number, null);

    public static LedgerAnswer Refused(LedgerProblem reason) => new(null, reason);
}

/// <summary>
/// Books lines in the ledger of an outside system. Each real system needs an adapter and an approval of its own. An adapter
/// books a <see cref="LedgerPosting.LineId"/> once: when the line is there, it answers with the number from the first time. When
/// it does not know what happened, it throws.
/// </summary>
public interface ILedgerAdapter
{
    /// <summary>False when no system is set, so nothing can be sent.</summary>
    bool IsReady { get; }

    Task<LedgerAnswer> BookAsync(LedgerPosting posting, CancellationToken cancellationToken);
}

/// <summary>Keeps a made up ledger in a file of the operator, one JSON object in each line. It reaches no other computer.</summary>
public sealed class FakeLedgerAdapter(IOptions<IntegrationOptions> options) : ILedgerAdapter
{
    internal static readonly JsonSerializerOptions Format =
        new(JsonSerializerOptions.Web) { Converters = { new JsonStringEnumConverter() } };

    public bool IsReady => options.Value.FakeLedgerFile is not null;

    public async Task<LedgerAnswer> BookAsync(LedgerPosting posting, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(posting);

        // Nobody else can open the file meanwhile. A second worker gets an error and tries again later.
        await using var file = new FileStream(
            options.Value.FakeLedgerFile!, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var booked = await ReadAsync(file, cancellationToken);
        if (booked.Find(row => row.Posting.LineId == posting.LineId) is { } known)
        {
            return LedgerAnswer.Accepted(known.Number);
        }

        if (RefusalOf(posting, booked) is { } reason)
        {
            return LedgerAnswer.Refused(reason);
        }

        var entry = new FakeLedgerEntry(string.Create(CultureInfo.InvariantCulture, $"L-{booked.Count + 1:D6}"), posting);
        await using var writer = new StreamWriter(file);
        await writer.WriteLineAsync(JsonSerializer.Serialize(entry, Format).AsMemory(), cancellationToken);
        return LedgerAnswer.Accepted(entry.Number);
    }

    private LedgerProblem? RefusalOf(LedgerPosting posting, List<FakeLedgerEntry> booked)
    {
        if (posting.Kind == LedgerLineKind.Correction)
        {
            // The first line stands in the closed period and stays as it is. The correction only names it.
            return booked.Exists(row => row.Number == posting.CorrectsNumber) ? null : LedgerProblem.Rejected;
        }

        return posting.BookedOn <= options.Value.FakeLedgerClosedUntil ? LedgerProblem.PeriodClosed
            : posting.CostCentre is null ? LedgerProblem.CostCentreUnknown
            : null;
    }

    private static async Task<List<FakeLedgerEntry>> ReadAsync(FileStream file, CancellationToken cancellationToken)
    {
        var entries = new List<FakeLedgerEntry>();
        using var reader = new StreamReader(file, leaveOpen: true);
        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            entries.Add(JsonSerializer.Deserialize<FakeLedgerEntry>(line, Format)
                ?? throw new JsonException("A line of the file holds no entry."));
        }

        return entries;
    }
}

/// <param name="Number">The number that the made up ledger gave the line.</param>
public sealed record FakeLedgerEntry([property: JsonRequired] string Number, [property: JsonRequired] LedgerPosting Posting);
