namespace ProteoFM.Images;

/// <summary>
/// What the image service and its client agree on. This file is compiled into both, so that neither refers to the other.
/// The service gets POST /prepare/{task} with the bytes. It answers with the length of the new image in four bytes
/// (big endian), the image itself and its preview, or with one of the refusals as text.
/// </summary>
internal static class ImageProtocol
{
    public const string Path = "/prepare/";
    public const string WrongType = "type";
    public const string TooManyPixels = "dimensions";
    public const string TooLarge = "size";
    public const string Busy = "busy";
    public const string Failed = "failed";

    public const string PreviewType = "image/webp";
    public const int LongestPreviewSide = 480;
    public const long MostPixels = 50_000_000;
    public const int LargestUpload = 20 * 1024 * 1024;
    public const int LengthSize = sizeof(int);

    /// <summary>The scanner reads no more than this (StreamMaxLength), so a larger file could never be opened.</summary>
    public const int LargestImage = 25 * 1024 * 1024;

    // More than the pixels of a preview take without any compression.
    public const int LargestPreview = 1024 * 1024;
    public const int LargestAnswer = LengthSize + LargestImage + LargestPreview;

    /// <summary>
    /// Turns a stored preview into what a PDF can draw without a decoder. The answer is the width and the height in four
    /// bytes each (big endian), and then the pixels row by row: red, green, blue and one byte that says nothing.
    /// </summary>
    public const string PrintTask = "print";
    public const int PixelSize = 4;
    public const int PrintHeadSize = 2 * sizeof(int);

    /// <summary>The tasks by the type that the sender claims. The new image has the same type.</summary>
    public static IReadOnlyDictionary<string, string> Tasks { get; } = new Dictionary<string, string>
    {
        ["image/jpeg"] = "jpeg",
        ["image/png"] = "png",
        ["image/webp"] = "webp",
    };
}
