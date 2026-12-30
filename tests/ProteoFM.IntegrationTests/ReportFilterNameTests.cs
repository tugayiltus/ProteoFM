using System.IO.Compression;
using System.Text;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using UglyToad.PdfPig;

namespace ProteoFM.IntegrationTests;

/// <summary>An id in the filter of a report is no way to learn a name.</summary>
public sealed class ReportFilterNameTests(DatabaseFixture database) : ReportTestBase(database)
{
    private const string Report = "report-catalogue/R01";
    private const string Name = "Nightingale";

    [Fact]
    public async Task AFileDoesNotNameATeamOfASiteThatItsReaderMayNotSee()
    {
        var team = await AddTeamAsync(await AddSiteAsync("FAR"));
        var reader = await AddPersonAsync("near", Role.Planner);

        var files = await WriteAsync(reader, team);

        Assert.All(files, file => Assert.DoesNotContain(Name, file, StringComparison.Ordinal));
        // The reader learns no more than from an id that nobody has.
        Assert.Equal(
            files.Select(file => file.Replace(team.ToString(), string.Empty, StringComparison.Ordinal).Length),
            (await WriteAsync(reader, Guid.Empty)).Select(
                file => file.Replace(Guid.Empty.ToString(), string.Empty, StringComparison.Ordinal).Length));
    }

    [Fact]
    public async Task AFileNamesATeamThatItsReaderSeesAlsoWithoutRows()
    {
        var far = await AddTeamAsync(await AddSiteAsync("FAR"));
        var near = await AddTeamAsync(Organization.FacilityId);
        var reader = await AddPersonAsync("near", Role.Planner);

        var (own, all) = (await WriteAsync(reader, near), await WriteAsync(Admin, far));

        // The first one is the file of values. It has the rows only, and there are none.
        Assert.All([.. own.Skip(1), .. all.Skip(1)], file => Assert.Contains(Name, file, StringComparison.Ordinal));
    }

    private async Task<Guid> AddTeamAsync(Guid facilityId) =>
        (await Admin.PostAsync("teams", new { facilityId, name = Name })).Id;

    /// <summary>The texts of the three files: values, workbook and print.</summary>
    private static async Task<List<string>> WriteAsync(OrganizationClient person, Guid team)
    {
        var csv = await person.ReadBytesAsync($"{Report}/export?format=Csv&language=en&teamId={team}");
        var xlsx = await person.ReadBytesAsync($"{Report}/export?format=Xlsx&language=en&teamId={team}");
        var pdf = await person.ReadBytesAsync($"{Report}/export?format=Pdf&language=en&teamId={team}");
        using var archive = new ZipArchive(new MemoryStream(xlsx));
        using var reader = new StreamReader(archive.GetEntry("xl/worksheets/sheet2.xml")!.Open());
        using var document = PdfDocument.Open(pdf);
        return
        [
            Encoding.UTF8.GetString(csv),
            await reader.ReadToEndAsync(Token),
            string.Concat(document.GetPages().SelectMany(page => page.Letters).Select(letter => letter.Value)),
        ];
    }
}
