using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace ProteoFM.Images;

/// <summary>
/// Protects the service from its decoders, which have the same user. It is process 1 of its container, which the kernel
/// does not let anybody in there kill, and which gets every process whose parent has ended. See ADR-0031.
/// </summary>
public static partial class ContainerProcesses
{
    private const int First = 1;
    private const int SetDumpable = 4;
    private const int EveryOther = -1;
    private const int KillSignal = 9;
    private const int AnyChild = -1;
    private const int DoNotWait = 1;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(10);

    /// <summary>Closes the memory of this process to every other one. Runs before the first image comes.</summary>
    /// <exception cref="InvalidOperationException">This is not process 1, or the kernel refused.</exception>
    public static void Protect()
    {
        if (Environment.ProcessId != First)
        {
            throw new InvalidOperationException("The image service must be process 1 of a container of its own.");
        }

        if (SetProcess(SetDumpable, 0, 0, 0, 0) != 0)
        {
            throw new InvalidOperationException("The kernel does not close the memory of the image service.");
        }
    }

    /// <summary>
    /// Kills everything else in the container at once, so that no process can start another one in between, and waits
    /// until it is gone. Only after the decoder has been waited for: this also collects ended children.
    /// </summary>
    /// <returns>False when something does not end.</returns>
    public static async Task<bool> EndOthersAsync()
    {
        // Anywhere else this would end every program of the user.
        if (Environment.ProcessId != First)
        {
            throw new InvalidOperationException("Only process 1 of a container ends the others.");
        }

        var start = Stopwatch.GetTimestamp();
        while (true)
        {
            // An error means that there is nobody to kill.
            _ = Kill(EveryOther, KillSignal);
            while (WaitFor(AnyChild, out _, DoNotWait) > 0)
            {
            }

            if (!AreThereOthers())
            {
                return true;
            }

            if (Stopwatch.GetElapsedTime(start) > Patience)
            {
                return false;
            }

            await Task.Delay(Pause);
        }
    }

    private static bool AreThereOthers() => Directory.EnumerateDirectories("/proc")
        .Any(path => int.TryParse(Path.GetFileName(path), NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            && id != First);

    [LibraryImport("libc", EntryPoint = "prctl", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial int SetProcess(int option, nuint value, nuint third, nuint fourth, nuint fifth);

    [LibraryImport("libc", EntryPoint = "kill", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial int Kill(int process, int signal);

    [LibraryImport("libc", EntryPoint = "waitpid", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial int WaitFor(int process, out int status, int options);
}
