namespace ProteoFM.Modules.Files;

/// <param name="State">Clean, refused or uncheckable.</param>
/// <param name="Finding">The name of what the scanner found, or null when the content is clean.</param>
public sealed record ScanResult(FileScanState State, string? Finding);

/// <summary>Looks for harmful content. Whatever is not a clear answer has to be an error, never a pass.</summary>
public interface IFileScanner
{
    /// <exception cref="ScanFailedException">The content was not checked, or not to its end.</exception>
    Task<ScanResult> ScanAsync(Stream content, CancellationToken cancellationToken);

    /// <summary>Tells how old the knowledge of the scanner is.</summary>
    /// <exception cref="ScanFailedException">The scanner did not answer.</exception>
    Task<DateTimeOffset> GetSignatureDateAsync(CancellationToken cancellationToken);
}

/// <summary>There is no result. The message never holds content of the file.</summary>
public class ScanFailedException : Exception
{
    public ScanFailedException()
    {
    }

    public ScanFailedException(string message)
        : base(message)
    {
    }

    public ScanFailedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
