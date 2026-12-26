using System.Security.Cryptography;

namespace ProteoFM.Modules.Files;

internal static class Retry
{
    private const int MaxJitterPercent = 20;

    // Far beyond every longest pause. Without it the number would grow out of range after some hours.
    private const int MostDoublings = 20;

    /// <summary>Doubles the pause with every attempt. The random part keeps many retries from starting together.</summary>
    public static TimeSpan GetPause(int attempts, TimeSpan first, TimeSpan longest)
    {
        var pause = first * Math.Pow(2, Math.Min(attempts - 1, MostDoublings));
        var jitter = 1 + (RandomNumberGenerator.GetInt32(MaxJitterPercent + 1) / 100.0);
        return (pause < longest ? pause : longest) * jitter;
    }
}
