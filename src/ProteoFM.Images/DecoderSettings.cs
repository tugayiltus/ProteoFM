using System.Runtime.InteropServices;

namespace ProteoFM.Images;

/// <param name="Program">What decodes one image. The task is added as the last argument.</param>
/// <param name="Arguments">The arguments before the task.</param>
/// <param name="LongestWait">How long an image waits for its turn. Longer than two slow images before it take.</param>
/// <param name="LongestRun">How long one image may take, sending it included. After it the process is ended.</param>
public sealed record DecoderSettings(
    string Program, IReadOnlyList<string> Arguments, TimeSpan LongestWait, TimeSpan LongestRun)
{
    /// <summary>
    /// Ends whatever runs beside this process, after each image. False when something is left; then no other image is
    /// decoded any more. Without a container there is nothing to end but the decoder itself, which happens anyway.
    /// </summary>
    public Func<Task<bool>> EndOthersAsync { get; init; } = () => Task.FromResult(true);

    /// <summary>This program once more, started with the runtime that runs it now.</summary>
    public static DecoderSettings Default { get; } = new(
        Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", "dotnet")),
        [typeof(DecoderSettings).Assembly.Location, ImageDecoder.ChildArgument],
        TimeSpan.FromSeconds(45),
        TimeSpan.FromSeconds(20));
}
