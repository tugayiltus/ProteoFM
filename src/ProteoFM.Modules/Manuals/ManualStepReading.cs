using ProteoFM.Modules.Assistance;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.Modules.Manuals;

/// <summary>
/// Takes from the answer of the server what can be a step. Whatever the manual or the server says besides these four fields
/// is not looked at, so an order in a manual can change nothing.
/// </summary>
internal static class ManualStepReading
{
    public const int MostSteps = 100;
    public const int LongestQuote = Lengths.Reason;

    /// <param name="answer">What the server said.</param>
    /// <param name="pageCount">How many pages the file has, when somebody counted them.</param>
    public static List<SuggestedStep> Read(DraftAnswer answer, int? pageCount) =>
    [
        .. (answer.Steps ?? []).Select(step => Read(step, pageCount ?? ManualService.MostPages)).OfType<SuggestedStep>()
            .Take(MostSteps),
    ];

    /// <summary>A step without a page and a quote is dropped, because nobody could look it up.</summary>
    private static SuggestedStep? Read(DraftedStep? step, int lastPage)
    {
        if (step?.Page is not { } page || page < 1 || page > lastPage
            || !IsUsable(step.Label, ProcedureLimits.LongestLabel) || !IsUsable(step.Quote, LongestQuote))
        {
            return null;
        }

        var instructions = string.IsNullOrWhiteSpace(step.Instructions) ? null : step.Instructions;
        return instructions is null || IsUsable(instructions, ProcedureLimits.LongestInstructions)
            ? new SuggestedStep(
                Guid.CreateVersion7(), step.Label!.Trim(), instructions?.Trim(), page, step.Quote!.Trim(), IsQuoteChecked: false)
            : null;
    }

    private static bool IsUsable(string? text, int longest) =>
        !string.IsNullOrWhiteSpace(text) && text.Trim().Length <= longest && FieldChecks.CanBeStored(text);
}
