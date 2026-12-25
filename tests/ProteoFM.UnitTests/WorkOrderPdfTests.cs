using System.Text.Json;
using ProteoFM.Modules.WorkOrders;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace ProteoFM.UnitTests;

public sealed class WorkOrderPdfTests
{
    private const float Margin = 50;
    private static readonly DateTimeOffset Now = new(2026, 7, 4, 21, 30, 0, TimeSpan.Zero);

    private static readonly WorkOrderSheet Sheet = new(
        "Kuzey Yerleşkesi", "2026-00042", "Çatı onarımı", WorkOrderStatus.InProgress, WorkPriority.VeryHigh,
        "corrective", null, "Su", ["Merkez", "3. Kat", "Oda 12"], "P-7 Pompa", "Işıl Öğüt", Now, 90, "Şule Çağ", Now,
        null, null, null, "Su damlıyor.", null, null, "Europe/Istanbul");

    public static TheoryData<string> Locales => ["de", "en", "es", "fr", "tr"];

    [Theory]
    [MemberData(nameof(Locales))]
    public void EveryLanguageUsesTheWordsOfTheInterface(string locale)
    {
        using var file = File.OpenRead(Locate($"web/src/i18n/locales/{locale}.json"));
        using var words = JsonDocument.Parse(file);
        var texts = WorkOrderPdfTexts.All[locale];

        foreach (var status in Enum.GetValues<WorkOrderStatus>())
        {
            Assert.Equal(Word("workStatus", $"{status}"), texts.Statuses[status]);
        }

        foreach (var priority in Enum.GetValues<WorkPriority>())
        {
            Assert.Equal(Word("priority", $"{priority}"), texts.Priorities[priority]);
        }

        var types = words.RootElement.GetProperty("workTypes").GetProperty("system");
        Assert.Equal(
            types.EnumerateObject().ToDictionary(type => type.Name, type => type.Value.GetString()!), texts.WorkTypes);

        string? Word(string group, string key) => words.RootElement.GetProperty(group).GetProperty(key).GetString();
    }

    [Theory]
    [MemberData(nameof(Locales))]
    public void EveryLetterOfTheLanguageHasAShapeInTheFont(string locale)
    {
        var letters = locale switch
        {
            "de" => "ÄÖÜäöüßẞ„“",
            "es" => "ÁÉÍÑÓÚÜáéíñóúü¿¡«»ºª",
            "fr" => "ÀÂÆÇÉÈÊËÎÏÔŒÙÛÜŸàâæçéèêëîïôœùûüÿ’«»",
            "tr" => "ÇĞİÖŞÜçğıöşüÂâÎîÛû",
            _ => "AZaz09€–—’",
        };

        var page = Assert.Single(Read(Sheet with { Description = letters }, locale));

        Assert.Contains(letters, Text(page), StringComparison.Ordinal);
        Assert.All(page.Letters, letter => Assert.StartsWith("NotoSans", FontOf(letter), StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("en", "5 July 2026 00:30 (Europe/Istanbul)")]
    [InlineData("tr", "5 Temmuz 2026 00:30 (Europe/Istanbul)")]
    [InlineData("de", "5. Juli 2026 00:30 (Europe/Istanbul)")]
    [InlineData("es", "5 de julio de 2026 00:30 (Europe/Istanbul)")]
    [InlineData("fr", "5 juillet 2026 00:30 (Europe/Istanbul)")]
    public void TimesAreThoseOfTheFacilityInTheLanguageOfTheReader(string locale, string expected) =>
        Assert.Contains(expected, Text(Assert.Single(Read(Sheet, locale))), StringComparison.Ordinal);

    [Fact]
    public void LongTextGoesOnToMorePagesAndStaysInsideTheMargins()
    {
        var text = string.Join(' ', Enumerable.Range(0, 1500).Select(number => $"kelime{number}"));

        var pages = Read(Sheet with { Description = text, Solution = new string('W', 400) }, "tr");

        Assert.True(pages.Count > 1);
        var all = string.Concat(pages.Select(Text));
        Assert.All(Enumerable.Range(0, 1500), number => Assert.Contains($"kelime{number}", all, StringComparison.Ordinal));
        Assert.Equal(400, pages.SelectMany(page => page.Letters).Count(letter => letter.Value == "W"));
        Assert.Contains($"Sayfa 2 / {pages.Count}", Text(pages[1]), StringComparison.Ordinal);
        Assert.All(pages, page => Assert.All(page.Letters, letter =>
        {
            Assert.InRange(letter.BoundingBox.Left, Margin - 2, page.Width - Margin);
            Assert.InRange(letter.BoundingBox.Right, Margin - 2, page.Width - Margin + 2);
            Assert.InRange(letter.BoundingBox.Bottom, Margin - 5, page.Height - Margin);
        }));
    }

    [Fact]
    public void LettersWithSeparateAccentsAreJoined() => Assert.Contains(
        "ğüş", Text(Assert.Single(Read(Sheet with { Description = "g\u0306u\u0308s\u0327\u0007" }, "tr"))),
        StringComparison.Ordinal);

    [Fact]
    public void ASignThatIsNoLetterIsLeftOut() => Assert.Contains(
        "beforeafter", Text(Assert.Single(Read(Sheet with { Description = "before\uFFFEafter" }, "en"))),
        StringComparison.Ordinal);

    private static string Text(Page page) => string.Concat(page.Letters.Select(letter => letter.Value));

    private static string FontOf(Letter letter) => letter.FontName!.Split('+')[^1];

    private static List<Page> Read(WorkOrderSheet sheet, string locale)
    {
        using var document = PdfDocument.Open(WorkOrderPdf.Draw(sheet, locale, Now));
        return [.. document.GetPages()];
    }

    private static string Locate(string path)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "ProteoFM.slnx")))
        {
            folder = folder.Parent!;
        }

        return Path.Combine(folder.FullName, path);
    }
}
