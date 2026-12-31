using System.Globalization;
using ProteoFM.Modules.Reports;

namespace ProteoFM.UnitTests;

public sealed class ReportTextsTests
{
    /// <summary>The 44 reports, and the one that waits for its records.</summary>
    private const int ReportCount = 45;

    public static TheoryData<string> Languages => ["en", "tr", "de", "fr", "es"];

    [Fact]
    public void ThereAreTextsForTheLanguagesOfTheInterface()
    {
        Assert.Equal(5, ReportTexts.Languages.Count);
        Assert.All(ReportTexts.Languages.Keys, language => Assert.True(Modules.Platform.Languages.IsSupported(language)));
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void EveryReportHasANameAndADescriptionInEachLanguage(string language)
    {
        var texts = ReportTexts.Languages[language];

        Assert.Equal(ReportCount, texts.Reports.Count);
        Assert.Equal(ReportTexts.Languages["en"].Reports.Keys.Order(), texts.Reports.Keys.Order());
        Assert.Equal(ReportCount, texts.Reports.Values.Select(report => report.Name).Distinct().Count());
        Assert.Equal(ReportTexts.Languages["en"].Kinds.Keys.Order(), texts.Kinds.Keys.Order());
        Assert.Equal(Enum.GetValues<ReportGroup>(), texts.Groups.Keys.Order());
        Assert.Equal(Enum.GetValues<ReportUnit>(), texts.Units.Keys.Order());
        Assert.All(
            [.. texts.Reports.Values.SelectMany(report => new[] { report.Name, report.Description }), .. texts.Kinds.Values,
                .. texts.Groups.Values, .. texts.Units.Values],
            text => Assert.False(string.IsNullOrWhiteSpace(text)));
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void TheMessageOfAPlannedReportNamesTheReportThePeriodAndTheEndOfTheLink(string language)
    {
        var texts = ReportTexts.Languages[language];

        Assert.Contains("REPORT", Fill(texts.MailSubject, "REPORT"), StringComparison.Ordinal);
        var body = Fill(texts.MailText, "FIRST", "LAST", "END");
        Assert.All(["FIRST", "LAST", "END"], part => Assert.Contains(part, body, StringComparison.Ordinal));
    }

    private static string Fill(string text, params object[] values) =>
        string.Format(CultureInfo.InvariantCulture, text, values);
}
