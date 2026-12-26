namespace ProteoFM.Modules.Files;

/// <summary>Looks for harmful content. Whatever is not a clear answer has to be an error, never a pass.</summary>
public interface IFileScanner
{
    /// <returns>The name of what was found, or null when the content is clean.</returns>
    /// <exception cref="ScanFailedException">The content was not checked, or not to its end.</exception>
    Task<string?> FindThreatAsync(Stream content, CancellationToken cancellationToken);

    /// <summary>Tells how old the knowledge of the scanner is.</summary>
    /// <exception cref="ScanFailedException">The scanner did not answer.</exception>
    Task<DateTimeOffset> GetSignatureDateAsync(CancellationToken cancellationToken);
}

/// <summary>There is no result. The message never holds content of the file.</summary>
public sealed class ScanFailedException : Exception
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
