using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using ProteoFM.Images;
using SkiaSharp;

namespace ProteoFM.UnitTests;

/// <summary>Every image here is decoded by a real child process, as in an installation.</summary>
public sealed class ImageDecoderTests : IDisposable
{
    private const int LengthSize = 4;
    private const int LongestPreviewSide = 480;
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan Long = TimeSpan.FromMinutes(1);
    private readonly string folder = Directory.CreateTempSubdirectory("proteofm-images-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Holds the process id of a <see cref="FaultyOnce"/> decoder.</summary>
    private string Mark => Path.Combine(folder, "mark");

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Theory]
    [InlineData("jpeg", SKEncodedImageFormat.Jpeg)]
    [InlineData("png", SKEncodedImageFormat.Png)]
    [InlineData("webp", SKEncodedImageFormat.Webp)]
    public async Task EveryKindIsWrittenAgainWithAPreview(string task, SKEncodedImageFormat format)
    {
        using var decoder = Create(DecoderSettings.Default);

        var (image, preview) = Split(await DecodeAsync(decoder, task, Draw(960, 240, format)));

        Assert.Equal((format, new SKSizeI(960, 240)), KindOf(image));
        Assert.Equal((SKEncodedImageFormat.Webp, new SKSizeI(LongestPreviewSide, 120)), KindOf(preview));
    }

    [Fact]
    public async Task APrintGetsTheNakedPixelsOfAPreviewOnWhite()
    {
        using var decoder = Create(DecoderSettings.Default);
        using var bitmap = new SKBitmap(new SKImageInfo(960, 240, SKColorType.Rgba8888, SKAlphaType.Premul));
        bitmap.Erase(SKColors.Transparent);
        using (var canvas = new SKCanvas(bitmap))
        using (var paint = new SKPaint { Color = SKColors.Black })
        {
            canvas.DrawRect(0, 0, 480, 240, paint);
        }

        using var preview = bitmap.Encode(SKEncodedImageFormat.Webp, 100);

        var result = await DecodeAsync(decoder, "print", preview.ToArray());

        Assert.Equal(DecodingState.Done, result.State);
        var answer = result.Answer.ToArray();
        Assert.Equal(LongestPreviewSide, BinaryPrimitives.ReadInt32BigEndian(answer));
        Assert.Equal(120, BinaryPrimitives.ReadInt32BigEndian(answer.AsSpan(LengthSize)));
        var pixels = answer.AsSpan(2 * LengthSize);
        Assert.Equal(LongestPreviewSide * 120 * 4, pixels.Length);
        Assert.True(pixels[4 * 10] < 10, "The drawn half is dark.");
        Assert.True(pixels[4 * (LongestPreviewSide - 10)] > 245, "The empty half is white.");
    }

    [Theory]
    [InlineData(SKEncodedImageFormat.Jpeg)]
    [InlineData(SKEncodedImageFormat.Png)]
    public async Task APrintTakesNothingButPreviews(SKEncodedImageFormat format)
    {
        using var decoder = Create(DecoderSettings.Default);

        Assert.Equal(DecodingState.WrongType, (await DecodeAsync(decoder, "print", Draw(40, 20, format))).State);
    }

    // The dark corner lies at the top left of the stored picture. The note says where that corner belongs.
    [Theory]
    [InlineData(1, false, false, false)]
    [InlineData(2, false, true, false)]
    [InlineData(3, false, true, true)]
    [InlineData(4, false, false, true)]
    [InlineData(5, true, false, false)]
    [InlineData(6, true, true, false)]
    [InlineData(7, true, true, true)]
    [InlineData(8, true, false, true)]
    public async Task ATurnedPhotoIsTurnedUpright(int note, bool isTurned, bool isRight, bool isBottom)
    {
        using var decoder = Create(DecoderSettings.Default);

        var result = await DecodeAsync(decoder, "jpeg", AddNote(Draw(80, 40, SKEncodedImageFormat.Jpeg), note));

        var (image, preview) = Split(result);
        foreach (var part in new[] { image, preview })
        {
            using var bitmap = SKBitmap.Decode(part);
            Assert.Equal(isTurned ? new SKSizeI(40, 80) : new SKSizeI(80, 40), new SKSizeI(bitmap.Width, bitmap.Height));
            foreach (var (right, bottom) in new[] { (false, false), (true, false), (false, true), (true, true) })
            {
                var corner = bitmap.GetPixel(right ? bitmap.Width - 5 : 4, bottom ? bitmap.Height - 5 : 4);
                Assert.Equal((right, bottom) == (isRight, isBottom), corner.Red < 128);
            }
        }
    }

    [Fact]
    public async Task FiftyMegapixelsAreTheLimit()
    {
        using var decoder = Create(DecoderSettings.Default);

        var most = await DecodeAsync(decoder, "jpeg", Draw(8000, 6250, SKEncodedImageFormat.Jpeg));
        var more = await DecodeAsync(decoder, "png", Draw(10_000, 5001, SKEncodedImageFormat.Png));

        Assert.Equal(new SKSizeI(8000, 6250), KindOf(Split(most).Image).Size);
        Assert.Equal(DecodingState.TooManyPixels, more.State);
    }

    [Fact]
    public async Task AnImageThatGrowsBeyondTheLimitOfTheScannerIsRefused()
    {
        using var decoder = Create(DecoderSettings.Default);
        using var noise = new SKBitmap(new SKImageInfo(3200, 3200, SKColorType.Rgba8888, SKAlphaType.Opaque));
        new Random(1).NextBytes(noise.GetPixelSpan());
        using var data = noise.Encode(SKEncodedImageFormat.Png, 90);

        Assert.Equal(DecodingState.TooLarge, (await DecodeAsync(decoder, "png", data.ToArray())).State);
    }

    [Fact]
    public async Task BytesThatAreNoWholeImageOfTheirKindAreRefused()
    {
        using var decoder = Create(DecoderSettings.Default);
        var png = Draw(400, 400, SKEncodedImageFormat.Png);
        var jpeg = Draw(400, 400, SKEncodedImageFormat.Jpeg);
        var damaged = png.ToArray();
        damaged.AsSpan(damaged.Length / 2, 20).Clear();

        foreach (var (task, content) in new[]
            {
                ("png", []), ("png", "<svg/>"u8.ToArray()), ("png", jpeg), ("jpeg", png), ("webp", png),
                ("png", png[..^30]), ("png", damaged), ("jpeg", jpeg[..(jpeg.Length / 2)]), ("png", png[..20]),
            })
        {
            Assert.Equal(DecodingState.WrongType, (await DecodeAsync(decoder, task, content)).State);
        }
    }

    [Fact]
    public async Task AHangingDecoderIsEndedAndTheNextImageGoesOn()
    {
        using var hanging = Create(FaultyOnce("exec /bin/sleep 600") with { LongestRun = TimeSpan.FromSeconds(3) });

        var refused = await DecodeAsync(hanging, "png", Draw(4, 4, SKEncodedImageFormat.Png));

        Assert.Equal(DecodingState.Busy, refused.State);
        AssertEnded();

        // The next one gets the time of an installation, so that a slow machine does not fail the test.
        using var next = Create(FaultyOnce("exit 1"));
        Assert.Equal(DecodingState.Done, (await DecodeAsync(next, "png", Draw(4, 4, SKEncodedImageFormat.Png))).State);
    }

    [Theory]
    [InlineData("kill -SEGV $$")]
    [InlineData("kill -KILL $$")]
    [InlineData("exit 1")]
    [InlineData("exit 0")]
    [InlineData("exec /bin/cat /dev/zero")]
    public async Task ACrashingDecoderRefusesOnlyItsImage(string fault)
    {
        using var decoder = Create(FaultyOnce(fault));
        var image = Draw(4, 4, SKEncodedImageFormat.Png);

        var refused = await DecodeAsync(decoder, "png", image);
        var next = await DecodeAsync(decoder, "png", image);

        Assert.Equal((DecodingState.WrongType, DecodingState.Done), (refused.State, next.State));
        AssertEnded();
    }

    [Fact]
    public async Task ADecoderThatNeverWorksIsNotTheFaultOfTheImage()
    {
        using var broken = Create(Shell("kill -SEGV $$"));
        using var working = Create(DecoderSettings.Default);

        Assert.Equal(
            DecodingState.Failed, (await DecodeAsync(broken, "png", Draw(4, 4, SKEncodedImageFormat.Png))).State);
        Assert.False(await broken.IsWorkingAsync(Token));
        Assert.True(await working.IsWorkingAsync(Token));
    }

    [Fact]
    public async Task OnlyOneImageIsDecodedAtATimeAndAClientThatLeavesGivesItsTurnBack()
    {
        using var decoder = Create(FaultyOnce("exec /bin/sleep 600") with { LongestWait = Short });
        using var leave = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var image = Draw(4, 4, SKEncodedImageFormat.Png);
        using var content = new MemoryStream(image);

        var first = decoder.RunAsync("png", content, leave.Token);
        while (!File.Exists(Mark) || new FileInfo(Mark).Length == 0)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), Token);
        }

        Assert.Equal(DecodingState.Busy, (await DecodeAsync(decoder, "png", image)).State);
        Assert.True(await decoder.IsWorkingAsync(Token));

        await leave.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        AssertEnded();
        Assert.Equal(DecodingState.Done, (await DecodeAsync(decoder, "png", image)).State);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("exit 1")]
    [InlineData("exec /bin/sleep 600")]
    public async Task NothingOfAnImageIsLeftForTheNextOne(string? fault)
    {
        var ended = 0;
        var settings = fault is null ? DecoderSettings.Default : FaultyOnce(fault);
        using var decoder = Create(settings with
        {
            LongestRun = fault is null ? Long : TimeSpan.FromSeconds(3),
            EndOthersAsync = () => Task.FromResult(++ended > 0),
        });

        await DecodeAsync(decoder, "png", Draw(4, 4, SKEncodedImageFormat.Png));

        Assert.Equal(1, ended);
    }

    [Fact]
    public async Task WhenSomethingDoesNotEndNoImageFollows()
    {
        using var decoder = Create(DecoderSettings.Default with { EndOthersAsync = () => Task.FromResult(false) });
        var image = Draw(4, 4, SKEncodedImageFormat.Png);

        await DecodeAsync(decoder, "png", image);

        Assert.Equal(DecodingState.Failed, (await DecodeAsync(decoder, "png", image)).State);
        Assert.False(await decoder.IsWorkingAsync(Token));
    }

    [Fact]
    public async Task OnlyProcessOneOfAContainerEndsTheOthers()
    {
        Assert.Throws<InvalidOperationException>(ContainerProcesses.Protect);
        await Assert.ThrowsAsync<InvalidOperationException>(ContainerProcesses.EndOthersAsync);
    }

    [Fact]
    public void AnImageRunsClearlyShorterThanTheNextOneWaits() =>
        Assert.True(DecoderSettings.Default.LongestRun * 2 <= DecoderSettings.Default.LongestWait);

    [Fact]
    public void TheMemoryOfARequestIsClearedBeforeItIsUsedAgain()
    {
        using var pool = new ClearedMemory().Create();
        var block = pool.Rent();
        var memory = block.Memory;
        memory.Span.Fill(7);

        block.Dispose();

        Assert.Equal(-1, memory.Span.IndexOfAnyExcept((byte)0));
    }

    [Fact]
    public async Task TheDecoderGetsNoSettingsOfTheService()
    {
        using var decoder = Create(Shell("exec /usr/bin/env"));

        var given = Encoding.UTF8.GetString(
            (await DecodeAsync(decoder, "png", Draw(4, 4, SKEncodedImageFormat.Png))).Answer.Span);

        Assert.NotNull(Environment.GetEnvironmentVariable("HOME"));
        Assert.Contains("DOTNET_EnableDiagnostics=0", given, StringComparison.Ordinal);
        Assert.DoesNotContain("HOME=", given, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Database:Host")]
    [InlineData("DataProtection:KeysPath")]
    [InlineData("Mail:Host")]
    [InlineData("Storage:ServiceUrl")]
    public void TheServiceDoesNotStartWithAccessToAnythingElse(string setting)
    {
        var refusal = Assert.Throws<InvalidOperationException>(() => ImagesHost.Build([$"--{setting}=anywhere"]));

        Assert.Contains(setting.Split(':')[0], refusal.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("anywhere", refusal.Message, StringComparison.Ordinal);
    }

    private static ImageDecoder Create(DecoderSettings settings) => new(settings, NullLogger<ImageDecoder>.Instance);

    private static DecoderSettings Shell(string script, params string[] arguments) =>
        new("/bin/sh", ["-c", script, .. arguments], Long, Long);

    /// <summary>Goes wrong for the first image, and is the real decoder after that.</summary>
    private DecoderSettings FaultyOnce(string fault)
    {
        var real = DecoderSettings.Default;
        return Shell(
            $$"""if [ -s "$0" ]; then exec "$@"; fi; echo $$ > "$0"; {{fault}}""",
            [Mark, real.Program, .. real.Arguments]);
    }

    private void AssertEnded()
    {
        var id = int.Parse(File.ReadAllText(Mark), CultureInfo.InvariantCulture);
        Assert.Throws<ArgumentException>(() => Process.GetProcessById(id));
    }

    private static async Task<DecodingResult> DecodeAsync(ImageDecoder decoder, string task, byte[] content)
    {
        using var image = new MemoryStream(content);
        return await decoder.RunAsync(task, image, Token);
    }

    private static (byte[] Image, byte[] Preview) Split(DecodingResult result)
    {
        Assert.Equal(DecodingState.Done, result.State);
        var answer = result.Answer.ToArray();
        var end = LengthSize + BinaryPrimitives.ReadInt32BigEndian(answer);
        return (answer[LengthSize..end], answer[end..]);
    }

    private static (SKEncodedImageFormat Format, SKSizeI Size) KindOf(byte[] image)
    {
        using var data = SKData.CreateCopy(image);
        using var codec = SKCodec.Create(data);
        return (codec.EncodedFormat, codec.Info.Size);
    }

    /// <summary>White, with a dark corner at the top left.</summary>
    private static byte[] Draw(int width, int height, SKEncodedImageFormat format)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Gray8, SKAlphaType.Opaque));
        bitmap.Erase(SKColors.White);
        bitmap.Erase(SKColors.Black, SKRectI.Create(width / 4, height / 4));
        using var data = bitmap.Encode(format, 90);
        return data.ToArray();
    }

    /// <summary>Adds what a camera writes when it was held another way.</summary>
    private static byte[] AddNote(byte[] jpeg, int orientation)
    {
        byte[] note =
        [
            0xFF, 0xE1, 0, 34, .. "Exif\0\0"u8, .. "II*\0"u8, 8, 0, 0, 0,
            1, 0, 0x12, 0x01, 3, 0, 1, 0, 0, 0, (byte)orientation, 0, 0, 0, 0, 0, 0, 0,
        ];
        return [.. jpeg[..2], .. note, .. jpeg[2..]];
    }
}
