using ProteoFM.Modules.Files;

namespace ProteoFM.Modules.Procedures;

/// <summary>
/// How large a procedure and its answers can be. A published version is checked again when it is read, so a limit can grow
/// but never shrink. Only <see cref="LongestDefinition"/> is not measured then.
/// </summary>
public static class ProcedureLimits
{
    public const int MostSections = 50;
    public const int MostFields = 300;
    public const int MostOptions = 100;
    public const int MostContentTypes = 20;

    /// <summary>Levels of groups in one condition, the outermost one included.</summary>
    public const int DeepestCondition = 5;

    /// <summary>Groups and comparisons in one condition together.</summary>
    public const int MostConditionParts = 30;

    /// <summary>For the title of a section, the label of a field and the label of an option.</summary>
    public const int LongestLabel = 300;

    /// <summary>For the code of a field, and for the code and the number of a section.</summary>
    public const int LongestItemCode = 50;
    public const int LongestInstructions = 4000;
    public const int LongestNote = 1000;
    public const int LongestAddress = 2000;
    public const int LongestUnit = 20;

    /// <summary>Characters of the whole definition as <see cref="ProcedureJson"/> writes it.</summary>
    public const int LongestDefinition = 1_000_000;

    /// <summary>
    /// Bytes of the request that saves a draft. A letter has at most three bytes for each character of the stored text. The
    /// rest is room for the properties without a value, which the storage leaves out. The gateway has the same limit.
    /// </summary>
    public const int LargestDraftRequest = (3 * LongestDefinition) + 200_000;

    /// <summary>Digits after the point.</summary>
    public const int FinestPrecision = 6;

    /// <summary>Files that one procedure can have, those of its earlier versions included.</summary>
    public const int MostFiles = 100;

    /// <summary>The file storage takes no larger file.</summary>
    public const long LargestFile = FileService.LargestSize;

    /// <summary>PostgreSQL stores it neither in `text` nor in `jsonb`.</summary>
    internal const char ForbiddenCharacter = '\0';

    public const int LongestTextAnswer = 4000;
    public const int LongestBarcode = 500;

    /// <summary>The most that one item can count for the score.</summary>
    public const int LargestWeight = 100;
}
