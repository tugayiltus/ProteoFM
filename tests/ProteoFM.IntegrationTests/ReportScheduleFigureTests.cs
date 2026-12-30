using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Known results of the reports about people, estimates, warranties, controls and certificates.</summary>
public sealed class ReportScheduleFigureTests(DatabaseFixture database) : ScheduleTestBase(database)
{
    [Fact]
    public async Task R10HoldsTheBookedTimeAgainstTheShift()
    {
        await AddDayShiftAsync(Member);
        await BookAsync(await AddWorkAsync(assignee: Member), Member, At(Tomorrow, Eight + Length), Length);

        var report = await Planner.ReportAsync("R10", $"&from={Text(Tomorrow)}&to={Text(Tomorrow)}");

        Assert.Equal((12.5m, 60m, 480m), report.Share);
    }

    [Fact]
    public async Task R11IsTheDifferenceBetweenTheTimeAndTheEstimate()
    {
        var work = await AddWorkAsync(assignee: Member);
        await ActAsync(Technician, work, "start");
        Api.Clock.Advance(TimeSpan.FromMinutes(90));
        await ActAsync(Technician, work, "submit", version => new { version, solution = "New bearing." });
        await ActAsync(Planner, work, "close");

        Assert.Equal(30, Math.Round((await Planner.ReportAsync("R11")).Value!.Value));
    }

    [Fact]
    public async Task R22NamesTheWarrantyThatEndsFirst()
    {
        await AddWarrantyAsync(Pump, 10);
        await AddWarrantyAsync(await AddAssetAsync("P-2"), 20);
        await AddWarrantyAsync(await AddAssetAsync("P-3"), 90);

        var report = await Planner.ReportAsync("R22");

        Assert.Equal(10, report.Value);
        Assert.Equal(2, report.Rows.Count);
    }

    [Fact]
    public async Task R30CountsCalibrationsThatAreOverdue()
    {
        await AddControlAsync("Calibration", 1);
        await AddControlAsync("Calibration", 30);
        await AddControlAsync("LegalInspection", 1);

        await GoToAsync(At(Today.AddDays(3)));

        Assert.Equal(1, (await Planner.ReportAsync("R30")).Value);
    }

    [Fact]
    public async Task R31LooksAtTheLatestVersionOfADocument()
    {
        await AddCertificateAsync("Lift", 10);
        var renewed = await AddCertificateAsync("Crane", 5);
        var answer = await Planner.PostAsync(
            $"certificates/{renewed}/renew",
            new { version = 1, terms = TermsOf("A-2", Today.AddDays(6), Today.AddYears(1)) });
        Assert.True(answer.Status == HttpStatusCode.OK, $"renew: {answer.Status} {answer.Body}");

        var report = await Planner.ReportAsync("R31");

        Assert.Equal(10, report.Value);
        Assert.Single(report.Rows);
    }

    private static object TermsOf(string number, DateOnly from, DateOnly until) =>
        new { documentNumber = number, issuer = "Test house", validFrom = Text(from), validUntil = Text(until) };

    private async Task<Guid> AddCertificateAsync(string name, int days)
    {
        var created = await Planner.PostAsync(
            "certificates", new { assetId = Pump, name, terms = TermsOf("A-1", Today.AddYears(-1), Today.AddDays(days)) });
        Assert.True(created.Status == HttpStatusCode.Created, $"certificate: {created.Status} {created.Body}");
        return created.Id;
    }

    private async Task AddControlAsync(string type, int days)
    {
        var created = await Planner.PostAsync("controls", new
        {
            assetId = Pump,
            terms = new
            {
                title = $"{type} {days}",
                type,
                inspectorId = Member,
                standard = "EN 1",
                unit = "Month",
                every = 6,
                nextDueOn = Text(Today.AddDays(days)),
                reminderDays = 7,
            },
        });
        Assert.True(created.Status == HttpStatusCode.Created, $"control: {created.Status} {created.Body}");
    }

    private async Task AddWarrantyAsync(Guid asset, int days)
    {
        var added = await Admin.PostAsync($"assets/{asset}/events", new
        {
            kind = "Warranty",
            occurredOn = Text(Today.AddDays(-30)),
            endsOn = Text(Today.AddDays(days)),
            version = (await Admin.GetAsync($"assets/{asset}")).Version,
        });
        Assert.True(added.Status == HttpStatusCode.Created, $"warranty: {added.Status} {added.Body}");
    }
}
