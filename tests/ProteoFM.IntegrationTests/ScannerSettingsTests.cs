using System.Globalization;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Files;

namespace ProteoFM.IntegrationTests;

/// <summary>The limits of the installed scanner and the ones of the product must not drift apart.</summary>
public sealed class ScannerSettingsTests
{
    private const long Megabyte = 1024 * 1024;

    [Fact]
    public async Task TheScannerTakesEveryUploadAndReportsWhatItCannotSee()
    {
        var lines = await File.ReadAllLinesAsync(
            RepositoryFile.Locate("deploy/scanner/clamd.conf"), TestContext.Current.CancellationToken);
        var settings = lines.Where(line => line.Length > 0 && line[0] != '#').Select(line => line.Split(' ', 2))
            .ToDictionary(parts => parts[0], parts => parts[1]);

        Assert.Equal("yes", settings["AlertExceedsMax"]);
        Assert.Equal("yes", settings["AlertEncrypted"]);
        foreach (var limit in new[] { "StreamMaxLength", "MaxFileSize", "MaxScanSize" })
        {
            Assert.EndsWith("M", settings[limit], StringComparison.Ordinal);
            Assert.True(NumberOf(settings[limit][..^1]) * Megabyte > FileService.LargestSize, limit);
        }

        Assert.InRange(NumberOf(settings["MaxFiles"]), 1, long.MaxValue);
        Assert.InRange(NumberOf(settings["MaxRecursion"]), 1, 100);
        Assert.InRange(NumberOf(settings["MaxScanTime"]), 1, (long)ClamAvScanner.ScanTimeout.TotalMilliseconds - 1);
    }

    private static long NumberOf(string value) => long.Parse(value, CultureInfo.InvariantCulture);
}
