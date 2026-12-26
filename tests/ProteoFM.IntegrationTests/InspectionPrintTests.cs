using System.Net;

using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace ProteoFM.IntegrationTests;

/// <summary>The printed inspection.</summary>
public sealed class InspectionPrintTests(DatabaseFixture database, StorageFixture storage)
    : InspectionFileTestBase(database, storage), IClassFixture<StorageFixture>
{
    private const string NoQualifiedSignature = "It is not a qualified electronic signature.";
    private const string NotOnThePrint = "The picture is not on this print.";

    [Fact]
    public async Task AHandedInInspectionPrintsTheSameEachTime()
    {
        var id = await OfWorkAsync(await PublishedWithAsync(
            FilterField(), MediaField("photo", Photo), MediaField("signature", Signature, isRequired: true)));
        await AnswerAsync(id, YesNo(Seal, false), Seal);
        await AddAsync(id, Seal);
        var original = await AddAsync(id, Photo);
        var marked = await AddAsync(id, Photo, IdOf(original));
        var noted = await Technician.Client.PutAsync(
            $"{Inspections}/{id}/evidence/{IdOf(marked)}", new { version = 1, note = "The arrow shows the leak." });
        Assert.Equal(HttpStatusCode.OK, noted.Status);
        var signature = IdOf(await AddAsync(id, Signature));
        var version = noted.Body.GetProperty("answersVersion").GetInt32();
        Assert.Equal(HttpStatusCode.OK, (await SignAsync(Technician.Client, id, signature, version)).Status);
        await Organization.PassFilesAsync();
        Assert.Equal(HttpStatusCode.OK, (await StepAsync(Technician.Client, id, "submit")).Status);

        var before = await PrintAsync(Technician.Client, id);
        await Organization.ExecuteAsync("UPDATE org.locations SET name = 'Renamed' WHERE tenant_id = $1", Organization.Id);
        await Organization.ExecuteAsync("UPDATE org.work_orders SET title = 'Renamed' WHERE tenant_id = $1", Organization.Id);
        var after = await PrintAsync(Admin, id);

        Assert.Equal(before, after);
        Assert.Contains("Check the pump, version 1", before, StringComparison.Ordinal);
        Assert.Contains("Nonconforming", before, StringComparison.Ordinal);
        Assert.Contains("Is the filter clean?", before, StringComparison.Ordinal);
        Assert.Contains("Marked photo", before, StringComparison.Ordinal);
        Assert.Contains("The arrow shows the leak.", before, StringComparison.Ordinal);
        Assert.Contains("Caretaker", before, StringComparison.Ordinal);
        Assert.Contains("I have seen the pump.", before, StringComparison.Ordinal);
        Assert.Contains(NoQualifiedSignature, before, StringComparison.Ordinal);
        Assert.DoesNotContain("Created on", before, StringComparison.Ordinal);
    }

    /// <summary>The original stays with the inspection. The print has the marked copy and the signature.</summary>
    [Fact]
    public async Task ThePrintShowsThePicturesThatWereScanned()
    {
        var id = await WithPicturesAsync();
        Assert.Equal(0, await CountPicturesAsync(id));
        Assert.Contains(NotOnThePrint, await PrintAsync(Technician.Client, id), StringComparison.Ordinal);

        await Organization.PassFilesAsync();

        Assert.Equal(2, await CountPicturesAsync(id));
        Assert.DoesNotContain(NotOnThePrint, await PrintAsync(Technician.Client, id), StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutTheImageServiceNothingIsPrintedWithGaps()
    {
        var id = await WithPicturesAsync();
        await Organization.PassFilesAsync();
        var keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
        try
        {
            var settings = Settings.Concat(ImageServer.Unreachable).GroupBy(setting => setting.Key)
                .ToDictionary(group => group.Key, group => group.Last().Value);
            await using var api = new ApiHost(Database, keys) { Settings = settings };
            var technician = new OrganizationClient(
                await api.SignInAsync(Organization, EmailOf("tech")), Organization);

            Assert.Equal(
                (HttpStatusCode.ServiceUnavailable, "images.unavailable"),
                (await technician.GetAsync($"{Inspections}/{id}/pdf")).Refusal);
        }
        finally
        {
            Directory.Delete(keys, recursive: true);
        }
    }

    [Fact]
    public async Task AnOpenOneSaysSoAndShowsNoOldSignature()
    {
        var id = await OwnAsync(await PublishedWithAsync(FilterField(), MediaField("signature", Signature, isRequired: true)));
        await AnswerAsync(id, YesNo(Seal, true), Seal);
        var signature = IdOf(await AddAsync(id, Signature));
        var unsigned = await PrintAsync(Technician.Client, id);
        await SignAsync(Technician.Client, id, signature, 1);
        var signed = await PrintAsync(Technician.Client, id);
        await AnswerAsync(Technician.Client, id, Seal, 1, YesNo(Seal, false));
        var changed = await PrintAsync(Technician.Client, id);

        Assert.All([unsigned, signed, changed], text =>
            Assert.Contains("This inspection is not handed in.", text, StringComparison.Ordinal));
        Assert.Contains(NoQualifiedSignature, signed, StringComparison.Ordinal);
        Assert.DoesNotContain(NoQualifiedSignature, unsigned, StringComparison.Ordinal);
        Assert.DoesNotContain(NoQualifiedSignature, changed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnlyAReaderOfTheInspectionPrintsIt()
    {
        var id = await OwnAsync(await PublishedWithAsync(FilterField()));
        var other = await SignInAsync("other", Role.Technician);
        var requester = await SignInAsync("req", Role.Requester);

        Assert.Equal(HttpStatusCode.NotFound, (await other.Client.GetAsync($"{Inspections}/{id}/pdf")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await requester.Client.GetAsync($"{Inspections}/{id}/pdf")).Status);
    }

    private async Task<Guid> WithPicturesAsync()
    {
        var id = await OwnAsync(await PublishedWithAsync(
            MediaField("photo", Photo), MediaField("signature", Signature)));
        await AddAsync(id, Photo, IdOf(await AddAsync(id, Photo)));
        var signature = IdOf(await AddAsync(id, Signature));
        var version = (await ReadInspectionAsync(id)).GetProperty("answersVersion").GetInt32();
        Assert.Equal(HttpStatusCode.OK, (await SignAsync(Technician.Client, id, signature, version)).Status);
        return id;
    }

    private async Task<int> CountPicturesAsync(Guid id)
    {
        using var document = PdfDocument.Open(await Technician.Client.ReadBytesAsync($"{Inspections}/{id}/pdf"));
        return document.GetPages().Sum(page => page.GetImages().Count());
    }

    /// <summary>Lines break where the page ends, so only the words are compared.</summary>
    private static async Task<string> PrintAsync(OrganizationClient person, Guid id)
    {
        using var document = PdfDocument.Open(await person.ReadBytesAsync($"{Inspections}/{id}/pdf?language=en"));
        var text = string.Join(' ', document.GetPages().Select(page => ContentOrderTextExtractor.GetText(page)));
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
