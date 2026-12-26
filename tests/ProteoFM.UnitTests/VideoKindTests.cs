using ProteoFM.Modules.Files;
using static ProteoFM.UnitTests.SoundKindTests;

namespace ProteoFM.UnitTests;

/// <summary>Whether a file is a video comes from its content. Only MP4 with pictures, and nothing else in it, is one.</summary>
public sealed class VideoKindTests
{
    private const int BrandPlace = 8;

    public static TheoryData<string, byte[]> Others => new()
    {
        { "nothing", [] },
        { "a page", "<html><script>alert(1)</script></html>"u8.ToArray() },
        { "a sound", Mp4("soun") },
        { "a track that is neither sound nor pictures", Mp4("vide", "text") },
        { "a container without tracks", Mp4() },
        { "a container that ends too early", Mp4("vide")[..^1] },
        { "something behind the container", [.. Mp4("vide"), .. "<html>"u8] },
        { "a film of QuickTime", WithBrand("qt  "u8) },
        { "a film of Matroska", [0x1A, 0x45, 0xDF, 0xA3, .. new byte[100]] },
    };

    [Fact]
    public void APictureTrackMakesAVideo()
    {
        Assert.Equal("video/mp4", VideoKind.Read(Mp4("vide")));
        Assert.Equal("video/mp4", VideoKind.Read(Mp4("soun", "vide")));
        Assert.Equal("video/mp4", VideoKind.Read([.. Mp4("vide", "soun"), .. Box("mdat", new byte[9])]));
    }

    [Theory]
    [MemberData(nameof(Others))]
    public void EverythingElseIsNoVideo(string what, byte[] content) =>
        Assert.True(VideoKind.Read(content) is null, $"This was taken for a video: {what}.");

    /// <summary>Whatever a file is cut to, reading it ends and never fails.</summary>
    [Fact]
    public void ACutFileNeverBreaksTheReader()
    {
        var film = Mp4("vide", "soun");
        for (var length = 0; length < film.Length; length++)
        {
            Assert.Null(VideoKind.Read(film.AsSpan(0, length)));
        }
    }

    /// <summary>A step explains with a video, but nobody answers with one yet.</summary>
    [Fact]
    public void AVideoIsNoKindOfAnAnswer() => Assert.DoesNotContain("video/mp4", FileKinds.Storable);

    private static byte[] WithBrand(ReadOnlySpan<byte> brand)
    {
        var film = Mp4("vide");
        brand.CopyTo(film.AsSpan(BrandPlace));
        return film;
    }
}
