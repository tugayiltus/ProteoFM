using System.Runtime.CompilerServices;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>A file of the repository that is created from the code. The gate fails when it is old.</summary>
internal static class RepositoryFile
{
    /// <summary>Set to 1 by the scripts that write the files instead of comparing them.</summary>
    private const string WriteSwitch = "PROTEOFM_WRITE_GENERATED";

    public static async Task AssertCurrentAsync(string path, string current, CancellationToken token)
    {
        var file = Locate(path);
        if (Environment.GetEnvironmentVariable(WriteSwitch) == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllTextAsync(file, current, token);
        }

        Assert.Equal(await File.ReadAllTextAsync(file, token), current);
    }

    public static string Locate(string path) =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(ThisFile())!, "..", "..", "..", path));

    private static string ThisFile([CallerFilePath] string path = "") => path;
}
