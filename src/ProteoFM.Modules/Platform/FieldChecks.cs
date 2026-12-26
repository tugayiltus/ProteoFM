namespace ProteoFM.Modules.Platform;

internal static class FieldChecks
{
    /// <summary>Notes an error when a text that a person has to enter is missing or too long.</summary>
    public static void CheckText(this Dictionary<string, string[]> errors, string field, string? text, int longest)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            errors[field] = ["required"];
        }
        else if (text.Trim().Length > longest)
        {
            errors[field] = ["too_long"];
        }
    }

    /// <summary>Notes an error when a text that may be left out is too long.</summary>
    public static void CheckOptionalText(
        this Dictionary<string, string[]> errors, string field, string? text, int longest)
    {
        if (text?.Trim().Length > longest)
        {
            errors[field] = ["too_long"];
        }
    }

    /// <summary>Notes an error when a language that may be left out is not one of the app.</summary>
    public static void CheckOptionalLanguage(this Dictionary<string, string[]> errors, string field, string? language)
    {
        if (language is not null && !Languages.IsSupported(language))
        {
            errors[field] = ["not_supported"];
        }
    }

    /// <summary>Refuses one field because its value cannot be used.</summary>
    public static RejectedException NotSupported(string field)
    {
        var errors = new Dictionary<string, string[]> { [field] = ["not_supported"] };
        return new RejectedException(RejectionKind.Invalid, "validation.failed") { Errors = errors };
    }
}
