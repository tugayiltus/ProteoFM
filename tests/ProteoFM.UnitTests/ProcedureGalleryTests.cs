using System.Text;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.UnitTests;

public sealed class ProcedureGalleryTests
{
    private const int LongestCode = 50;
    private const int LongestTitle = 200;
    private const int LongestDescription = 4000;

    private static readonly string[] Languages = ["en", "tr", "de", "fr", "es"];
    private static readonly GalleryFilter Everything = new(null, null, null, null, null, null);
    private static readonly PageRequest FirstPage = new(1, 100);
    private static readonly ProcedureGallery Gallery = ProcedureGallery.Load();

    public static TheoryData<string, string> FormsAndLanguages
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (var form in Gallery.Forms)
            {
                foreach (var language in Languages)
                {
                    data.Add(form.Code, language);
                }
            }

            return data;
        }
    }

    [Fact]
    public void ThereAreFormsWithCodesOfTheirOwn()
    {
        Assert.InRange(Gallery.Forms.Count, 10, 12);
        Assert.Equal(Gallery.Forms.Count, Gallery.Forms.Select(form => form.Code).Distinct().Count());
        Assert.All(Gallery.Forms, form =>
        {
            Assert.Matches("^[a-z]+(-[a-z]+)*$", form.Code);
            Assert.InRange(form.Code.Length, 1, LongestCode);
            Assert.True(form.Version > 0);
            Assert.True(Enum.IsDefined(form.Sector));
            Assert.Contains(form.WorkKind, WorkType.SystemKeys);
            Assert.Contains(form.SubSector, GalleryMarks.All.SubSectors.Keys);
            Assert.Contains(form.EquipmentKind, GalleryMarks.All.EquipmentKinds.Keys);
            Assert.Equal(Languages.Order(), form.Texts.Keys.Order());
        });
    }

    [Fact]
    public void TwoFormsWithOneCodeAreRefused()
    {
        var form = Gallery.Forms.First();

        Assert.Throws<ArgumentException>(() => new ProcedureGallery([form, form with { Version = 2 }]));
    }

    [Theory]
    [MemberData(nameof(FormsAndLanguages))]
    public void EveryFormPassesTheCheckOfThePublishing(string code, string language)
    {
        var text = Gallery.Get(code).Texts[language];

        Assert.Empty(ProcedurePublishing.FindFaults(
            text.Procedure.Definition, FileKinds.Storable, KnownReferences.None, out var json));
        Assert.NotNull(json);
        Assert.True(ProcedurePublishing.TryPublish(
            Guid.NewGuid(), 1, ProcedureJson.Read(json), FileKinds.Storable, KnownReferences.None, out _, out _));
        Assert.InRange(text.Title.Length, 1, LongestTitle);
        Assert.InRange(text.Description.Length, 1, LongestDescription);
    }

    [Theory]
    [MemberData(nameof(FormsAndLanguages))]
    public void EveryLanguageHasTheSameFields(string code, string language)
    {
        var form = Gallery.Get(code);

        Assert.Equal(IdsOf(form.Texts["en"]), IdsOf(form.Texts[language]));
        Assert.All(Labels(form.Texts[language]), label => Assert.False(string.IsNullOrWhiteSpace(label)));
    }

    /// <summary>A picture belongs to one organization, so a form for all of them cannot hold one.</summary>
    [Fact]
    public void NoFormHoldsAPicture() =>
        Assert.All(
            Gallery.Forms.SelectMany(form => form.Texts["en"].Procedure.Definition.Sections)
                .SelectMany(section => section.Fields),
            field => Assert.IsNotType<PictureField>(field));

    [Fact]
    public void EveryMarkHasANameInEveryLanguageAndIsUsed()
    {
        Assert.Equal(
            Gallery.Forms.Select(form => form.SubSector).Distinct().Order(), GalleryMarks.All.SubSectors.Keys.Order());
        Assert.Equal(
            Gallery.Forms.Select(form => form.EquipmentKind).Distinct().Order(),
            GalleryMarks.All.EquipmentKinds.Keys.Order());
        Assert.All(GalleryMarks.All.SubSectors.Values.Concat(GalleryMarks.All.EquipmentKinds.Values), names =>
        {
            Assert.Equal(Languages.Order(), names.Keys.Order());
            Assert.All(names.Values, name => Assert.False(string.IsNullOrWhiteSpace(name)));
        });
    }

    [Theory]
    [MemberData(nameof(LanguageNames))]
    public void FormsWithTheSameTitleDifferInCodeSubSectorAndDescription(string language)
    {
        var twins = List(Everything, language).GroupBy(item => item.Title).Where(group => group.Count() > 1).ToList();

        Assert.NotEmpty(twins);
        Assert.All(twins, group =>
        {
            Assert.Equal(group.Count(), group.Select(item => item.Code).Distinct().Count());
            Assert.Equal(group.Count(), group.Select(item => item.SubSector.Name).Distinct().Count());
            Assert.Equal(group.Count(), group.Select(item => item.Description).Distinct().Count());
        });
    }

    public static TheoryData<string> LanguageNames => [.. Languages];

    [Theory]
    [InlineData("tr", "YANGIN SÖNDÜRÜCÜ", "fire-extinguisher-check")]
    [InlineData("tr", "asansor", "lift-visual-check")]
    [InlineData("fr", "electrique visuel", "electrical-panel-visual-check")]
    [InlineData("en", "pump heating", "heating-pump-service")]
    [InlineData("de", "forklift-daily", "forklift-daily-check")]
    public void TheSearchIgnoresCaseAndAccents(string language, string search, string code) =>
        Assert.Equal([code], List(Everything with { Search = search }, language).Select(item => item.Code));

    [Fact]
    public void EveryMarkNarrowsTheList()
    {
        Assert.Equal(
            ["heating-pump-service", "waste-water-pump-service"], Codes(Everything with { EquipmentKind = "pump" }));
        Assert.Equal(["heating-pump-service"], Codes(Everything with { EquipmentKind = "pump", Sector = BusinessSector.Housing }));
        Assert.Equal(["cold-room-temperature"], Codes(Everything with { SubSector = "food_store" }));
        Assert.All(List(Everything with { WorkKind = "preventive" }), item => Assert.Equal("preventive", item.WorkKind));
        Assert.Empty(Codes(Everything with { EquipmentKind = "unknown" }));
    }

    [Fact]
    public void AnEmptyMarkNarrowsNothing() =>
        Assert.Equal(Gallery.Forms.Count, List(new GalleryFilter("", "", null, "", "", " ")).Count);

    [Theory]
    [InlineData("en", "Check of the pumps", "heating-pump-service")]
    [InlineData("en", "Monthly generator run", "generator-test-run")]
    [InlineData("tr", "Forklift kontrolü", "forklift-daily-check")]
    [InlineData("de", "Aufzug ansehen", "lift-visual-check")]
    public void ATitleSuggestsTheBestMatchFirst(string language, string title, string code) =>
        Assert.Equal(code, List(Everything with { SuggestFor = title }, language)[0].Code);

    [Theory]
    [InlineData("Quarterly budget")]
    [InlineData("of a")]
    [InlineData("?!")]
    public void ATitleWithoutACommonWordSuggestsNothing(string title) =>
        Assert.Empty(List(Everything with { SuggestFor = title }));

    [Fact]
    public void PagesFollowTheTitle()
    {
        var all = List(Everything);
        var second = Gallery.List(Everything, "en", new PageRequest(2, 5));

        Assert.Equal(all.Select(item => item.Title).Order(StringComparer.OrdinalIgnoreCase), all.Select(item => item.Title));
        Assert.Equal(all.Skip(5).Take(5), second.Items);
        Assert.Equal(all.Count, second.Total);
    }

    [Theory]
    [InlineData("\"q\": \"Q\"", true)]
    [InlineData("", false)]
    [InlineData("\"q\": \"Q\", \"extra\": \"E\"", false)]
    [InlineData("\"q\": \" \"", false)]
    public void AFileNeedsExactlyTheTextsThatItUses(string labels, bool isRight)
    {
        var json = $$"""
            {
              "code": "sample", "version": 1, "sector": "Offices", "subSector": "office_building",
              "equipmentKind": "room", "workKind": "inspection",
              "definition": { "format": 1, "sections": [{ "id": "{{Guid.NewGuid()}}", "title": "q", "fields": [
                { "type": "yesNo", "id": "{{Guid.NewGuid()}}", "phase": "work", "label": "q", "isRequired": true }] }] },
              "texts": { "en": { "title": "T", "description": "D", "labels": { {{labels}} } } }
            }
            """;
        using var file = new MemoryStream(Encoding.UTF8.GetBytes(json));

        if (isRight)
        {
            Assert.Equal("Q", Assert.Single(ReadyForm.Read(file).Texts["en"].Procedure.Definition.Sections).Title);
        }
        else
        {
            Assert.Throws<InvalidDataException>(() => ReadyForm.Read(file));
        }
    }

    private static List<GalleryItem> List(GalleryFilter filter, string language = "en") =>
        [.. Gallery.List(filter, language, FirstPage).Items];

    private static List<string> Codes(GalleryFilter filter) => [.. List(filter).Select(item => item.Code)];

    private static List<Guid> IdsOf(ReadyFormText text) =>
        [.. text.Procedure.Definition.Sections.SelectMany(
            section => section.Fields.Select(field => field.Id).Prepend(section.Id))];

    private static List<string> Labels(ReadyFormText text) =>
        [.. text.Procedure.Definition.Sections.SelectMany(
            section => section.Fields.Select(field => field.Label).Prepend(section.Title))];
}
