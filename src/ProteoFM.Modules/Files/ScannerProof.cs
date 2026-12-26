using System.IO.Compression;
using System.Text;

namespace ProteoFM.Modules.Files;

/// <summary>The scanner answers, but it calls content clean that it has to stop.</summary>
public sealed class ScannerUntrustedException : ScanFailedException
{
    public ScannerUntrustedException()
        : this("The scanner passes content that it has to stop. Check its settings.")
    {
    }

    public ScannerUntrustedException(string message)
        : base(message)
    {
    }

    public ScannerUntrustedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Shows with harmless samples that the scanner works as the settings of the installation want it. With its own default
/// settings it answers OK also for what it has not looked at. The samples are made while the program runs, so no file
/// of the product holds something that a virus scanner would remove.
/// </summary>
public sealed class ScannerProof(IFileScanner scanner)
{
    // More than clamd can be allowed to unpack: its MaxRecursion is 100 at most.
    private const int Layers = 101;

    // The flags of an entry stand at these places in the two headers of a ZIP file. The first bit means encrypted.
    private const int FlagsInLocalHeader = 6;
    private const int FlagsInCentralHeader = 8;
    private static readonly byte[] CentralHeader = [0x50, 0x4B, 0x01, 0x02];

    // The text of the EICAR test, which every scanner knows. The compiler would join constants.
    private static readonly string[] TestText = [@"X5O!P%@AP[4\PZX54(P^)7CC)7}$EICAR-STANDARD-", "ANTIVIRUS-TEST-FILE!$H+H*"];

    private static readonly byte[] Nested = Nest();
    private static readonly byte[] Encrypted = MarkEncrypted(Pack("closed"u8.ToArray()));

    /// <exception cref="ScannerUntrustedException">A sample got another answer than it has to.</exception>
    /// <exception cref="ScanFailedException">The scanner did not answer.</exception>
    public async Task ProveAsync(CancellationToken cancellationToken)
    {
        await ExpectAsync(Encoding.ASCII.GetBytes(string.Concat(TestText)), FileScanState.Refused, cancellationToken);
        await ExpectAsync(Nested, FileScanState.Uncheckable, cancellationToken);
        await ExpectAsync(Encrypted, FileScanState.Uncheckable, cancellationToken);
    }

    private async Task ExpectAsync(byte[] sample, FileScanState expected, CancellationToken cancellationToken)
    {
        using var content = new MemoryStream(sample, writable: false);
        if ((await scanner.ScanAsync(content, cancellationToken)).State != expected)
        {
            throw new ScannerUntrustedException();
        }
    }

    private static byte[] Nest()
    {
        var content = "harmless"u8.ToArray();
        for (var layer = 0; layer < Layers; layer++)
        {
            content = Pack(content);
        }

        return content;
    }

    private static byte[] Pack(byte[] content)
    {
        using var file = new MemoryStream();
        using (var archive = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var entry = archive.CreateEntry("sample.zip", CompressionLevel.NoCompression).Open();
            entry.Write(content);
        }

        return file.ToArray();
    }

    private static byte[] MarkEncrypted(byte[] archive)
    {
        archive[FlagsInLocalHeader] |= 1;
        archive[archive.AsSpan().LastIndexOf(CentralHeader) + FlagsInCentralHeader] |= 1;
        return archive;
    }
}
