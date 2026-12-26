using System.Buffers.Binary;
using ProteoFM.Modules.Files;

namespace ProteoFM.UnitTests;

/// <summary>The kind of a sound comes from its content. What the sender says about it does not count.</summary>
public sealed class SoundKindTests
{
    private const int Mp3FrameLength = 417;

    // Where the length of the whole file and that of the second part stand.
    private const int WavPlace = 4;
    private const int WavDataPlace = 28;

    public static TheoryData<string, byte[]> Sounds => new()
    {
        { "audio/mpeg", Mp3(frames: 3) },
        { "audio/mpeg", [.. Mp3Tag(length: 200), .. Mp3(frames: 5)] },
        { "audio/mp4", Mp4("soun") },
        { "audio/mp4", [.. Mp4("soun"), .. Box("mdat", new byte[9])] },
        { "audio/ogg", [.. OggPage(begins: true, "OpusHead"u8), .. OggPage(begins: false, new byte[300])] },
        { "audio/ogg", OggPage(begins: true, "\u0001vorbis"u8) },
        { "audio/wav", Wav("fmt ", "data") },
        { "audio/wav", Wav("LIST", "fmt ", "data") },
        { "audio/mpeg", [.. Mp3(frames: 3), .. Mp3OldTag()] },
        { "audio/mpeg", [.. Mp3(frames: 3), .. ApeTag(hasHead: true), .. Mp3OldTag()] },
        { "audio/mpeg", [.. Mp3(frames: 3), .. ApeTag(hasHead: false)] },
        { "audio/mpeg", Mp3(frames: 4)[..^100] },
        { "audio/wav", Wav("fmt ", "data", "id3 ") },
        { "audio/wav", Wav("fmt ", "data")[..^1] },
        { "audio/wav", WithLength(Wav("fmt ", "data")[..^1], WavPlace, 27) },
        { "audio/wav", WithLength(WithLength(Wav("fmt ", "data"), WavPlace, uint.MaxValue), WavDataPlace, uint.MaxValue) },
        { "audio/wav", WithLength(WithLength(Wav("fmt ", "data"), WavPlace, 0), WavDataPlace, 0) },
        { "audio/wav", WithLength(WithLength(Wav("fmt ", "data"), WavPlace, 0x7FFF_F024), WavDataPlace, 0x7FFF_F000) },
    };

    public static TheoryData<string, byte[]> Others => new()
    {
        { "nothing", [] },
        { "a page", "<html><script>alert(1)</script></html>"u8.ToArray() },
        { "a program", [0x4D, 0x5A, .. new byte[100]] },
        { "too few frames", Mp3(frames: 2) },
        { "frames with a gap", [.. Mp3(frames: 2), 0, .. Mp3(frames: 2)] },
        { "something behind the frames", [.. Mp3(frames: 5), .. "<html><script>alert(1)</script></html>"u8] },
        { "something between the frames and the tag", [.. Mp3(frames: 5), .. "<html>"u8, .. Mp3OldTag()] },
        { "an end tag that is longer than the file", [.. Mp3(frames: 3), .. WithLength(ApeTag(hasHead: false), 22, 5000)] },
        { "too few frames with a cut one", Mp3(frames: 3)[..^1] },
        { "a tag without a sound", Mp3Tag(length: 200) },
        { "a tag that is longer than the file", [.. "ID3"u8, 3, 0, 0, 0x7F, 0x7F, 0x7F, 0x7F, .. Mp3(frames: 3)] },
        { "a film", Mp4("vide") },
        { "a film with sound", Mp4("soun", "vide") },
        { "an empty container", Box("ftyp", "M4A "u8) },
        { "a container that ends too early", Mp4("soun")[..^1] },
        { "a container with a box without a head", [.. Mp4("soun"), 0, 0, 0] },
        { "a stream that is no sound", OggPage(begins: true, "\u0080theora"u8) },
        { "a film next to the sound", [.. OggPage(begins: true, "OpusHead"u8), .. OggPage(begins: true, "\u0080theora"u8)] },
        { "a stream without its beginning", OggPage(begins: false, "OpusHead"u8) },
        { "a stream with something behind it", [.. OggPage(begins: true, "OpusHead"u8), .. "<html>"u8] },
        { "no format", Wav("data") },
        { "the format behind the sound", Wav("data", "fmt ") },
        { "no sound", Wav("fmt ") },
        { "an unknown part", Wav("fmt ", "data", "html") },
        { "an unknown part before the sound", Wav("fmt ", "html", "data") },
        { "a sound without a length and without a format", WithLength(WithLength(Wav("data"), WavPlace, 0), 16, 0) },
        { "a length that is wrong", WithLength(Wav("fmt ", "data"), WavPlace, 1000) },
        { "a sound that is longer than the file", WithLength(Wav("fmt ", "data"), WavDataPlace, 1000) },
        { "something behind the sound", [.. Wav("fmt ", "data"), .. "<html>"u8] },
        { "an image in the same container", [.. "RIFF"u8, 4, 0, 0, 0, .. "WEBP"u8] },
    };

    [Theory]
    [MemberData(nameof(Sounds))]
    public void TheContentSaysWhichSoundItIs(string kind, byte[] content) => Assert.Equal(kind, SoundKind.Read(content));

    [Theory]
    [MemberData(nameof(Others))]
    public void EverythingElseIsNoSound(string what, byte[] content) =>
        Assert.True(SoundKind.Read(content) is null, $"This was taken for a sound: {what}.");

    /// <summary>Whatever a file is cut to, reading it ends and never fails.</summary>
    [Fact]
    public void ACutFileNeverBreaksTheReader()
    {
        foreach (var content in Sounds.Select(row => row.Data.Item2))
        {
            for (var length = 0; length < content.Length; length++)
            {
                _ = SoundKind.Read(content.AsSpan(0, length));
            }
        }
    }

    [Fact]
    public void EveryKindThatIsFoundCanBeStored() =>
        Assert.Empty(Sounds.Select(row => row.Data.Item1).Except(FileKinds.Storable));

    /// <summary>MPEG 1, layer III, 128 kilobits and 44.1 kilohertz.</summary>
    private static byte[] Mp3(int frames)
    {
        var sound = new byte[frames * Mp3FrameLength];
        for (var frame = 0; frame < frames; frame++)
        {
            ((ReadOnlySpan<byte>)[0xFF, 0xFB, 0x90, 0x00]).CopyTo(sound.AsSpan(frame * Mp3FrameLength));
        }

        return sound;
    }

    private static byte[] Mp3Tag(int length) =>
        [.. "ID3"u8, 3, 0, 0, 0, 0, (byte)(length >> 7), (byte)(length & 0x7F), .. new byte[length]];

    private static byte[] Mp3OldTag() => [.. "TAG"u8, .. new byte[125]];

    /// <summary>One entry of ten bytes and the end of the tag, which names both together.</summary>
    private static byte[] ApeTag(bool hasHead)
    {
        byte flag = hasHead ? (byte)0x80 : (byte)0;
        byte[] Border(byte kind) => [.. "APETAGEX"u8, 0xD0, 7, 0, 0, 42, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, (byte)(flag | kind), .. new byte[8]];
        return [.. hasHead ? Border(0x20) : [], .. new byte[10], .. Border(0)];
    }

    private static byte[] WithLength(byte[] sound, int place, uint length)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(sound.AsSpan(place), length);
        return sound;
    }

    internal static byte[] Mp4(params string[] tracks) =>
    [
        .. Box("ftyp", "M4A "u8),
        .. Box("moov", [.. Box("mvhd", new byte[8]), .. tracks.SelectMany(Track)]),
    ];

    private static byte[] Track(string kind) => Box("trak", [
        .. Box("tkhd", new byte[4]),
        .. Box("mdia", [.. Box("hdlr", [.. new byte[8], .. kind.Select(letter => (byte)letter), .. new byte[12]])]),
    ]);

    internal static byte[] Box(string name, ReadOnlySpan<byte> content)
    {
        var box = new byte[8 + content.Length];
        BinaryPrimitives.WriteInt32BigEndian(box, box.Length);
        name.Select(letter => (byte)letter).ToArray().CopyTo(box, 4);
        content.CopyTo(box.AsSpan(8));
        return box;
    }

    private static byte[] OggPage(bool begins, ReadOnlySpan<byte> content)
    {
        var full = content.Length / byte.MaxValue;
        return
        [
            .. "OggS"u8, 0, (byte)(begins ? 2 : 0), .. new byte[20], (byte)(full + 1),
            .. Enumerable.Repeat(byte.MaxValue, full), (byte)(content.Length % byte.MaxValue), .. content,
        ];
    }

    /// <summary>Each part has three bytes and one that fills it up.</summary>
    private static byte[] Wav(params string[] parts)
    {
        byte[] content = [.. parts.SelectMany(name => (byte[])[.. name.Select(letter => (byte)letter), 3, 0, 0, 0, 1, 2, 3, 0])];
        return [.. "RIFF"u8, (byte)(content.Length + 4), 0, 0, 0, .. "WAVE"u8, .. content];
    }
}
