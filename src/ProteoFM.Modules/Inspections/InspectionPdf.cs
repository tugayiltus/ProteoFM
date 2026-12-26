using System.Globalization;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.WorkOrders;
using SkiaSharp;

namespace ProteoFM.Modules.Inspections;

/// <summary>What stands on the printed inspection.</summary>
/// <param name="Procedure">The questions of the version that was filled.</param>
/// <param name="Pictures">The pictures by file. A photo that has none here is only named.</param>
public sealed record InspectionSheet(
    InspectionHeading Heading, ProcedureDefinition Procedure, InspectionDetails Inspection,
    IReadOnlyDictionary<Guid, PicturePixels> Pictures);

/// <summary>
/// Draws an inspection as a PDF. One that is handed in gives the same content each time, so it carries the time of the hand-in
/// and not that of the print.
/// </summary>
public static class InspectionPdf
{
    public const string ContentType = "application/pdf";
    private const string PlaceSeparator = " / ";
    private const string Separator = " · ";
    private const float SmallSize = 10;
    private const float TextSize = 11;
    private const float HeadingSize = 13;
    private const float TitleSize = 18;
    private const float Gap = 14;

    // Each takes up to 1 MB of memory until the PDF is written. An inspection can have more files than this.
    private const int MostPictures = 40;

    // Good for photos, at a tenth of the size of an exact copy.
    private const int PictureQuality = 85;

    // A heading and two lines below it.
    private const float SectionStart = 60;

    /// <summary>The files that the print shows as a picture. Signatures come first, so that many photos cannot push them out.</summary>
    public static IReadOnlyList<Guid> PicturedFilesOf(InspectionSheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        var visible = VisibleFieldsOf(sheet.Inspection);
        return [.. sheet.Procedure.Sections.SelectMany(section => section.Fields)
            .Where(field => visible.Contains(field.Id))
            .SelectMany(field => sheet.Inspection.Evidence.Where(piece => piece.FieldId == field.Id && piece.IsShown))
            .Where(IsPicture).OrderBy(piece => piece.Category != EvidenceCategory.Signature).Select(piece => piece.File).OfType<FileItem>()
            .Where(file => file is { HasThumbnail: true, ScanState: FileScanState.Clean })
            .Select(file => file.Id).Take(MostPictures)];
    }

    public static byte[] Draw(InspectionSheet sheet, string locale, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        var texts = InspectionPdfTexts.In(locale);
        var culture = CultureInfo.GetCultureInfo(locale);
        var heading = sheet.Heading;
        var item = sheet.Inspection.Item;
        using var pages = new PdfPages();
        pages.AddText($"{heading.Organization}{Separator}{texts.Title}", SmallSize, isPale: true);
        AddContent(pages, sheet, locale);

        var printed = item.Status == InspectionStatus.HandedIn
            ? $"{texts.Fields.HandedInAt}: {TimeIn(heading.TimeZone, item.HandedInAt, texts, culture)}"
            : texts.Printed.Replace("{time}", TimeIn(heading.TimeZone, now, texts, culture), StringComparison.Ordinal);
        var metadata = SKDocumentPdfMetadata.Default with
        {
            Title = $"{texts.Title}{Separator}{item.Procedure.Title}",
            Author = heading.Organization,
            Creation = (item.HandedInAt ?? now).UtcDateTime,
            EncodingQuality = PictureQuality,
        };
        return pages.Write(metadata, (page, count) => string.Join(
            Separator, printed,
            texts.Page.Replace("{page}", page.ToString(culture), StringComparison.Ordinal)
                .Replace("{pages}", count.ToString(culture), StringComparison.Ordinal)));
    }

    /// <summary>The name of the procedure and everything below it. The record of a hand-in shows it too.</summary>
    internal static void AddContent(PdfPages pages, InspectionSheet sheet, string locale)
    {
        var texts = InspectionPdfTexts.In(locale);
        var culture = CultureInfo.GetCultureInfo(locale);
        var heading = sheet.Heading;
        var inspection = sheet.Inspection;
        var item = inspection.Item;
        var isFinal = item.Status == InspectionStatus.HandedIn;
        var answers = inspection.Answers.Where(answer => answer.Answer is not null)
            .ToDictionary(answer => answer.FieldId, answer => answer.Answer!);
        var visible = VisibleFieldsOf(inspection);

        pages.AddText(item.Procedure.Title, TitleSize, isBold: true);
        pages.AddSpace(Gap);
        AddHeading();
        if (isFinal)
        {
            AddNonconformities();
        }

        foreach (var section in sheet.Procedure.Sections)
        {
            var fields = section.Fields.Where(field => visible.Contains(field.Id) && field is not PictureField).ToList();
            if (fields.Count == 0)
            {
                continue;
            }

            AddTitle(section.Title);
            foreach (var field in fields)
            {
                AddAnswer(field);
            }
        }

        void AddHeading()
        {
            var labels = texts.Fields;
            AddField(labels.Procedure, texts.Version
                .Replace("{number}", item.Procedure.Number.ToString(culture), StringComparison.Ordinal)
                .Replace("{title}", item.Procedure.Title, StringComparison.Ordinal));
            AddField(labels.State, texts.States[item.Status]);
            AddField(labels.CancelReason, inspection.CancelReason);
            AddField(labels.Place, string.Join(PlaceSeparator, heading.Place));
            AddField(labels.Asset, heading.Asset);
            AddField(labels.Work, heading.Work);
            AddField(labels.StartedAt, Time(item.StartedAt));
            if (!isFinal)
            {
                pages.AddText(texts.NotFinal, TextSize, isBold: true);
                return;
            }

            AddField(labels.HandedInAt, Time(item.HandedInAt));
            AddField(labels.HandedInBy, inspection.HandedInByName);
            AddField(labels.Score, item.Score is { } score ? $"{Number(score)} %" : null);
            AddField(labels.Result, item.IsNonconforming == true ? texts.Nonconforming : texts.Conforming);
        }

        void AddNonconformities()
        {
            AddTitle(texts.Nonconformities);
            var failed = sheet.Procedure.Sections.SelectMany(section => section.Fields)
                .Where(field => inspection.Result.FailedFieldIds.Contains(field.Id)).ToList();
            foreach (var field in failed)
            {
                AddField(field.Label, MarkOf(field.Id));
            }

            if (failed.Count == 0)
            {
                pages.AddText(texts.NoNonconformities, TextSize);
            }
        }

        void AddAnswer(ProcedureField field)
        {
            var pieces = inspection.Evidence.Where(piece => piece.FieldId == field.Id && piece.IsShown).ToList();
            var value = answers.TryGetValue(field.Id, out var answer) ? Describe(field, answer)
                : field is MediaField && pieces.Count > 0 ? string.Join(Separator, pieces.Select(NameOf))
                : texts.NoAnswer;
            AddField(field.Label, MarkOf(field.Id) is { } mark ? $"{value}{Separator}{mark}" : value);
            foreach (var piece in pieces)
            {
                AddPiece(piece);
            }
        }

        void AddPiece(InspectionEvidenceItem piece)
        {
            if (piece.Signature is { } signature)
            {
                var labels = texts.Signature;
                AddField(texts.Evidence[piece.Category], labels.Note);
                AddField(labels.SignedBy, piece.CreatedByName);
                AddField(labels.Role, signature.Role);
                AddField(labels.SignedAt, Time(signature.SignedAt));
                AddField(labels.Declaration, signature.Declaration);
                AddField(labels.Covers, signature.AnswersVersion.ToString(culture));
                AddPicture(piece);
                return;
            }

            List<string?> lines =
            [
                string.Join(Separator, new[] { NameOf(piece), piece.File?.ContentType }.OfType<string>()),
                string.Join(Separator, new[] { piece.CreatedByName, Time(piece.CreatedAt) }.OfType<string>()),
                piece.OriginalId is { } originalId
                    && inspection.Evidence.SingleOrDefault(other => other.Id == originalId) is { } original
                    ? texts.MarkedCopy.Replace("{name}", NameOf(original), StringComparison.Ordinal)
                    : null,
                piece.Note,
            ];
            AddField(texts.Evidence[piece.Category], string.Join('\n', lines.Where(line => !string.IsNullOrEmpty(line))));
            AddPicture(piece);
        }

        void AddPicture(InspectionEvidenceItem piece)
        {
            if (!IsPicture(piece))
            {
                return;
            }

            if (piece.File is { } file && sheet.Pictures.TryGetValue(file.Id, out var picture))
            {
                pages.AddPicture(picture);
                return;
            }

            pages.AddField(string.Empty, texts.NoPicture, SmallSize);
        }

        string? MarkOf(Guid fieldId) => !inspection.Result.FailedFieldIds.Contains(fieldId) ? null
            : inspection.Result.CriticalFieldIds.Contains(fieldId) ? $"{texts.Failed}{Separator}{texts.Critical}"
            : texts.Failed;

        string Describe(ProcedureField field, ProcedureAnswer answer) => answer switch
        {
            TextAnswer text => text.Value,
            NumberAnswer number => field is NumberField { Unit: var unit } ? $"{Number(number.Value)} {unit}" : Number(number.Value),
            BooleanAnswer yes => yes.Value ? texts.Yes : texts.No,
            ChoiceAnswer choice => string.Join(", ", ((ChoiceField)field).Options
                .Where(option => choice.OptionIds.Contains(option.Id)).Select(option => option.Label)),
            DateAnswer date => date.Value.ToString(texts.DateFormat, culture),
            PlaceAnswer place => DescribePlace(place),
            NotApplicableAnswer none => texts.NotApplicable.Replace("{reason}", none.Reason, StringComparison.Ordinal),
            _ => texts.NoAnswer,
        };

        // Coordinates go into other programs, so they keep the point in every language.
        string DescribePlace(PlaceAnswer place)
        {
            var position = string.Create(CultureInfo.InvariantCulture, $"{place.Latitude}, {place.Longitude}");
            return place.AccuracyMeters is { } meters
                ? $"{position} ({texts.Accuracy.Replace("{meters}", Number(meters), StringComparison.Ordinal)})"
                : position;
        }

        void AddTitle(string title)
        {
            pages.AddSpace(Gap);
            pages.Keep(SectionStart);
            pages.AddText(title, HeadingSize, isBold: true);
        }

        void AddField(string label, string? value)
        {
            if (!string.IsNullOrEmpty(value))
            {
                pages.AddField(label, value, TextSize);
            }
        }

        string Number(decimal value) => value.ToString("0.############", culture);

        string? Time(DateTimeOffset? time) => TimeIn(heading.TimeZone, time, texts, culture);
    }

    private static string? TimeIn(string timeZone, DateTimeOffset? time, InspectionPdfTexts texts, CultureInfo culture) =>
        time is { } known
            ? $"{TimeZoneInfo.ConvertTimeBySystemTimeZoneId(known, timeZone).ToString(texts.TimeFormat, culture)} ({timeZone})"
            : null;

    private static HashSet<Guid> VisibleFieldsOf(InspectionDetails inspection) =>
        [.. inspection.Fields.Where(field => field.IsVisible).Select(field => field.FieldId)];

    private static bool IsPicture(InspectionEvidenceItem piece) =>
        piece.Category is EvidenceCategory.Photo or EvidenceCategory.MarkedPhoto or EvidenceCategory.Signature;

    /// <summary>The scan can take the file of a piece that never counted. The row then stands without a name.</summary>
    private static string NameOf(InspectionEvidenceItem piece) => piece.File?.Name ?? piece.Id.ToString();
}
