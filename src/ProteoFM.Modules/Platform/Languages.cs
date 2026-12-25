namespace ProteoFM.Modules.Platform;

/// <summary>The languages of the interface.</summary>
public static class Languages
{
    private static readonly HashSet<string> Supported = ["en", "tr", "de", "fr", "es"];

    public static bool IsSupported(string name) => Supported.Contains(name);
}
