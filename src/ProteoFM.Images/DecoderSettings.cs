using System.Runtime.InteropServices;

namespace ProteoFM.Images;

/// <param name="Program">What decodes one image. The task is added as the last argument.</param>
/// <param name="Arguments">The arguments before the task.</param>
/// <param name="LongestWait">How long an image waits for its turn.</param>
/// <param name="LongestRun">How long one image may take, sending it included. After it the process is ended.</param>
public sealed record DecoderSettings(
    string Program, IReadOnlyList<string> Arguments, TimeSpan LongestWait, TimeSpan LongestRun)
{
    /// <summary>This program once more, started with the runtime that runs it now.</summary>
    public static DecoderSettings Default { get; } = new(
        Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", "dotnet")),
        [typeof(DecoderSettings).Assembly.Location, ImageDecoder.ChildArgument],
        TimeSpan.FromSeconds(15),
        TimeSpan.FromSeconds(20));
}
