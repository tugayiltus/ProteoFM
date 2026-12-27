using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Xml.Linq;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>The package has exactly the site and the time that were asked for, and asks for the rights each time.</summary>
public sealed class EnvironmentEvidenceTests(DatabaseFixture database, StorageFixture storage)
    : EnvironmentTestBase(database), IClassFixture<StorageFixture>
{
    /// <summary>The sheets in their order.</summary>
    private const int Cover = 1;
    private const int ObligationSheet = 2;
    private const int PeriodSheet = 3;
    private const int ThresholdSheet = 4;
    private const int BreachSheet = 5;
    private const int DocumentSheet = 6;

    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    protected override IReadOnlyDictionary<string, string?> Settings => storage.Settings;

    [Fact]
    public async Task ItHoldsEverySheetOfTheChosenTime()
    {
        var id = await ObligationAsync();
        await LimitAsync(id, least: null, most: 50);
        await RecordAsync(id, 80);
        NewestDocument(await AddDocumentAsync(id, First.AddDays(400)));
        await PassAsync(TimeSpan.FromDays((3 * Week) + Grace));

        // The first and the second period. The third one ends later.
        var file = await PackageAsync(Organization.FacilityId, First, First.AddDays((2 * Week) - 1));

        Assert.Equal("Waste water", Assert.Single(Rows(file, ObligationSheet))[0]);
        var periods = Rows(file, PeriodSheet);
        Assert.Equal([Text(First), Text(First.AddDays(Week))], periods.Select(row => row[1]));
        Assert.Contains("80", periods[0]);
        Assert.Contains(AmountUnit, periods[0]);
        Assert.Contains("50", Assert.Single(Rows(file, ThresholdSheet)));
        Assert.Contains(Text(First), Assert.Single(Rows(file, BreachSheet)));
        Assert.Contains("Discharge permit", Assert.Single(Rows(file, DocumentSheet)));
        Assert.Contains(Rows(file, Cover), row => row is [_, "2"]);
    }

    [Fact]
    public async Task AMissingPeriodStandsInItAsMissing()
    {
        var id = await ObligationAsync();
        await LimitAsync(id, least: null, most: 50);
        await PassAsync(TimeSpan.FromDays(Week + Grace));

        var file = await PackageAsync(Organization.FacilityId, First, First.AddDays(Week - 1));

        const int State = 4;
        const int Value = 6;
        var period = Assert.Single(Rows(file, PeriodSheet));
        var within = await ReadWithinAsync();
        Assert.NotEqual(within, period[State]);
        Assert.Equal(string.Empty, period[Value]);

        async Task<string> ReadWithinAsync()
        {
            var other = await ObligationAsync(("name", "Another one"));
            await LimitAsync(other, least: null, most: 50);
            await PostRecordAsync(other);
            var today = await PackageAsync(Organization.FacilityId, Today, Today.AddDays(Week - 1));
            return Rows(today, PeriodSheet).Single(row => row[0] == "Another one")[State];
        }
    }

    [Fact]
    public async Task APeriodStandsInExactlyOneOfTwoPackages()
    {
        await ObligationAsync();
        await PassAsync(TimeSpan.FromDays(2 * Week));
        var border = First.AddDays(Week - 1);

        var before = await PackageAsync(Organization.FacilityId, First, border.AddDays(-1));
        var on = await PackageAsync(Organization.FacilityId, border, border);
        var after = await PackageAsync(Organization.FacilityId, border.AddDays(1), border.AddDays(Week));

        Assert.Empty(Rows(before, PeriodSheet));
        Assert.Equal(Text(First), Assert.Single(Rows(on, PeriodSheet))[1]);
        Assert.Equal(Text(First.AddDays(Week)), Assert.Single(Rows(after, PeriodSheet))[1]);
    }

    [Fact]
    public async Task AnotherSiteIsNotInIt()
    {
        await ObligationAsync();
        var other = await Admin.AddFacilityAsync("OTHER");

        var file = await PackageAsync(other, First, First.AddDays(Week));

        Assert.Empty(Rows(file, ObligationSheet));
        Assert.Empty(Rows(file, PeriodSheet));
    }

    [Fact]
    public async Task EveryDownloadAsksForTheRightAgain()
    {
        await ObligationAsync();
        var address = Address(Organization.FacilityId, First, First.AddDays(Week));
        Assert.NotEmpty(await Planner.Client.ReadBytesAsync(address));
        var other = await Admin.AddFacilityAsync("OTHER");
        Assert.Equal(NotFound, (await Planner.Client.GetAsync(Address(other, First, First))).Refusal);
        Assert.Equal(Forbidden, (await Technician.Client.GetAsync(address)).Refusal);

        await Organization.ExecuteAsync(
            "UPDATE identity.role_assignments SET role = 'Technician' WHERE membership_id = $1", Planner.Member);

        Assert.Equal(Forbidden, (await Planner.Client.GetAsync(address)).Refusal);
    }

    [Fact]
    public async Task TheTimeHasToEndAfterItsBegin()
    {
        var refused = await Admin.GetAsync(Address(Organization.FacilityId, First, First.AddDays(-1)));

        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), refused.Refusal);
        Assert.Equal(["to"], refused.Fields);
    }

    [Fact]
    public async Task ADocumentHasOneFileThatOpensOnlyWithTheObligation()
    {
        var id = await ObligationAsync();
        var document = NewestDocument(await AddDocumentAsync(id, until: null)).GetProperty("id").GetGuid();
        var other = await SignInAsync("other", Role.Technician);

        Assert.Equal(Forbidden, (await UploadAsync(Technician.Client, id, document)).Refusal);
        Assert.Equal(NotFound, (await UploadAsync(Planner.Client, id, Guid.NewGuid())).Refusal);
        var file = await UploadAsync(Planner.Client, id, document);
        Assert.Equal(HttpStatusCode.Created, file.Status);
        Assert.Equal(
            (HttpStatusCode.Conflict, "environment.has_file"),
            (await UploadAsync(Planner.Client, id, document)).Refusal);

        await Organization.ExecuteAsync(
            "UPDATE org.files SET scan_state = 'Clean', action_due_at = NULL WHERE id = $1", file.Id);
        Assert.NotEmpty(await Technician.Client.ReadBytesAsync($"files/{file.Id}/content"));
        Assert.Equal(NotFound, (await other.Client.GetAsync($"files/{file.Id}/content")).Refusal);
        Assert.Equal(NotFound, (await Planner.Client.DeleteAsync($"files/{file.Id}")).Refusal);
        var package = await PackageAsync(Organization.FacilityId, First, First.AddDays(Week));
        Assert.Contains("permit.pdf", Assert.Single(Rows(package, DocumentSheet)));
    }

    private static async Task<Answer> UploadAsync(OrganizationClient person, Guid id, Guid document)
    {
        using var body = new ByteArrayContent(Encoding.ASCII.GetBytes("%PDF-1.7 harmless"))
        {
            Headers = { ContentType = new MediaTypeHeaderValue("application/pdf") },
        };
        return await person.PostAsync($"{Obligations}/{id}/documents/{document}/files?name=permit.pdf", body);
    }

    /// <summary>Records the first period of an obligation that began today.</summary>
    private async Task PostRecordAsync(Guid id)
    {
        var opened = await Technician.Client.PostAsync($"{Obligations}/{id}/periods/{Text(Today)}/record", new { });
        Assert.Equal(HttpStatusCode.Created, opened.Status);
        await AnswerAsync(opened.Id, new { type = "number", fieldId = Amount, value = 40 }, Amount);
        Done(await StepAsync(Technician.Client, opened.Id, "submit"));
        await PassAsync(TimeSpan.FromHours(1));
    }

    private static string Address(Guid facility, DateOnly from, DateOnly to) =>
        $"environment-evidence?facilityId={facility}&from={Text(from)}&to={Text(to)}&language=en";

    private Task<byte[]> PackageAsync(Guid facility, DateOnly from, DateOnly to) =>
        Admin.ReadBytesAsync(Address(facility, from, to));

    /// <summary>The cells of a sheet below its heading, with an empty text for an empty cell.</summary>
    private static List<string[]> Rows(byte[] file, int sheet)
    {
        using var archive = new ZipArchive(new MemoryStream(file));
        using var stream = archive.GetEntry($"xl/worksheets/sheet{sheet}.xml")!.Open();
        return
        [
            .. XDocument.Load(stream).Descendants(Main + "row").Skip(1)
                .Select(row => row.Elements().Select(cell => cell.Value).ToArray()),
        ];
    }
}
