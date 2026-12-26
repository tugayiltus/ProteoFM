using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace ProteoFM.ArchitectureTests;

/// <summary>
/// Uploaded images are decoded in the image service only (ADR-0031). The other processes still draw PDF files with the
/// same library, so this looks at what their code uses of it.
/// </summary>
public sealed class ImageDecodingTests
{
    private const string Library = "SkiaSharp";

    private const string PictureType = "SKImage";

    // What it takes to set text on pages and to draw pixels that the image service has decoded (ADR-0047). A type that can
    // read an image, such as SKBitmap or SKCodec, does not belong here: use the image service. SKImage can do it too, so
    // its members are checked one by one below.
    private static readonly string[] AllowedTypes =
    [
        "SKAlphaType", "SKCanvas", "SKColor", "SKColorType", "SKDocument", "SKDocumentPdfMetadata", "SKFont",
        "SKFontHinting", PictureType, "SKImageInfo", "SKNativeObject", "SKPaint", "SKRect",
        "SKSamplingOptions", "SKTextAlign", "SKTypeface",
    ];

    // It copies pixels that are already there. Every other way to get an SKImage can read a file.
    private static readonly string[] AllowedPictureMembers = ["FromPixelCopy"];

    // Other ways to decode an image.
    private static readonly string[] ForbiddenLibraries =
        ["ImageMagick", "Magick.NET", "PresentationCore", "SixLabors.ImageSharp", "StbImageSharp", "System.Drawing.Common"];

    [Theory]
    [InlineData("ProteoFM.Modules")]
    [InlineData("ProteoFM.Api")]
    [InlineData("ProteoFM.Worker")]
    [InlineData("ProteoFM.Migrator")]
    public void OnlyTheImageServiceDecodesImages(string assembly)
    {
        Assert.Empty(FindDecoding(assembly));
        Assert.DoesNotContain(
            Assembly.Load(assembly).GetReferencedAssemblies(),
            reference => ForbiddenLibraries.Any(name => reference.Name!.StartsWith(name, StringComparison.Ordinal)));
    }

    /// <summary>The check above has to see decoding where there is some.</summary>
    [Fact]
    public void TheCheckFindsTheDecoder()
    {
        var found = FindDecoding("ProteoFM.Images");

        Assert.Contains("SKCodec", found);
        Assert.Contains("SKBitmap", found);
        Assert.Contains("SKImage.FromBitmap", found);
    }

    private static List<string> FindDecoding(string assembly)
    {
        using var file = File.OpenRead(Assembly.Load(assembly).Location);
        using var image = new PEReader(file);
        var metadata = image.GetMetadataReader();
        var types = metadata.TypeReferences.Select(metadata.GetTypeReference)
            .Where(type => metadata.GetString(type.Namespace).StartsWith(Library, StringComparison.Ordinal))
            .Select(type => metadata.GetString(type.Name))
            .Where(name => !AllowedTypes.Contains(name));
        var pictureMembers = metadata.MemberReferences.Select(metadata.GetMemberReference)
            .Where(member => member.Parent.Kind == HandleKind.TypeReference
                && metadata.GetString(metadata.GetTypeReference((TypeReferenceHandle)member.Parent).Name) == PictureType)
            .Select(member => metadata.GetString(member.Name))
            .Where(name => !AllowedPictureMembers.Contains(name))
            .Select(name => $"{PictureType}.{name}");
        return [.. types.Concat(pictureMembers).Distinct()];
    }
}
