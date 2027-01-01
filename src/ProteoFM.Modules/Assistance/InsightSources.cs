using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Measurements;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.Reports;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Assistance;

/// <summary>What a person wants to have explained. There is no place for a question of their own (ADR-0085).</summary>
/// <param name="MeterId">The measurement, for <see cref="InsightKind.Measurement"/>.</param>
/// <param name="InspectionId">For <see cref="InsightKind.Inspection"/>.</param>
/// <param name="ReportId">The report, for <see cref="InsightKind.Report"/>. The filters after the days belong to it.</param>
/// <param name="From">The first day at the site. Without days the usual ones count.</param>
/// <param name="Language">The language of the facts. Without one it is the language of the person.</param>
public sealed record InsightOrder(
    [property: System.Text.Json.Serialization.JsonRequired] InsightKind Kind, Guid? MeterId = null, Guid? InspectionId = null,
    string? ReportId = null, DateOnly? From = null, DateOnly? To = null, Guid? FacilityId = null, Guid? TeamId = null,
    Guid? AssetId = null, string? Language = null);

/// <summary>What the program read and counted at one moment.</summary>
/// <param name="Order">With the days that were used.</param>
/// <param name="IsEnough">False when there is too little to say something about.</param>
/// <param name="FacilityId">The site. Null for a report about several.</param>
internal sealed record InsightData(
    InsightOrder Order, string Language, string? Unit, DateTimeOffset ReadAt, Guid[] SourceIds, InsightOrigin Origin,
    List<InsightFact> Facts, List<string> Unanswered, bool IsEnough, Guid? FacilityId, byte[] Digest);

/// <summary>Reads each kind of source with the rights of the person and fills the sentences with real values.</summary>
public sealed class InsightSources(
    ProteoDbContext context, MeasurementReader measurements, InspectionReader inspections, InspectionForms forms,
    InsightOrigins origins, ReportService reports, TimeProvider clock)
{
    /// <summary>With fewer readings nothing is sent (ADR-0085).</summary>
    public const int FewestReadings = 5;

    /// <summary>With fewer rows in the report nothing is sent.</summary>
    public const int FewestRows = 3;

    /// <summary>More than these readings or rows are refused.</summary>
    public const int MostSources = 2000;

    /// <summary>How many days count when the person names none.</summary>
    private const int UsualDays = 90;

    /// <summary>The mean and the totals are not more exact than this.</summary>
    private const int Digits = 2;

    /// <exception cref="RejectedException">The person may not see the source, or the order does not fit its kind.</exception>
    internal Task<InsightData> ReadAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, InsightOrder order, CancellationToken cancellationToken)
    {
        Check(order);
        var known = order with { Language = active.LanguageFor(order.Language) };
        return order.Kind switch
        {
            InsightKind.Measurement => ReadMeasurementAsync(grants, known, cancellationToken),
            InsightKind.Report => ReadReportAsync(active, grants, known, cancellationToken),
            _ => ReadInspectionAsync(grants, active.UserId, known, cancellationToken),
        };
    }

    /// <summary>Reads the source of a run again, with the rights and the values of this moment.</summary>
    internal Task<InsightData> ReadAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, AnalysisRun row, CancellationToken cancellationToken) =>
        ReadAsync(
            active, grants,
            new InsightOrder(
                row.Kind, row.MeterId, row.InspectionId, row.Report?.Id, row.From, row.To, row.Report?.FacilityId,
                row.Report?.TeamId, row.Report?.AssetId, row.Language),
            cancellationToken);

    /// <summary>For the notes: whoever sees the source reads what others noted about it.</summary>
    /// <exception cref="RejectedException">The person does not see it.</exception>
    internal async Task CheckSeenAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, Guid? meterId, Guid? inspectionId,
        CancellationToken cancellationToken)
    {
        if (meterId is { } meter)
        {
            await measurements.FindAsync(MeasurementReader.ScopeOf(grants), meter, cancellationToken);
        }

        if (inspectionId is { } inspection)
        {
            await inspections.FindAsync(grants, userId, inspection, cancellationToken);
        }
    }

    /// <summary>Tells whether the person can still open the report, at the site of the note or at any site.</summary>
    internal static bool SeesReport(
        IReadOnlyCollection<AccessGrant> grants, InsightReport report, IReadOnlyCollection<Guid> facilityIds) =>
        ReportCatalogue.Find(report.Id) is { } definition
            && facilityIds.Any(id => (report.FacilityId ?? id) == id && definition.IsOpenAt(grants, id));

    private static void Check(InsightOrder order)
    {
        var errors = new Dictionary<string, string[]>();
        var (isMeter, isReport) = (order.Kind == InsightKind.Measurement, order.Kind == InsightKind.Report);
        Need("meterId", order.MeterId is not null, isMeter);
        Need("inspectionId", order.InspectionId is not null, order.Kind == InsightKind.Inspection);
        Need("reportId", !string.IsNullOrWhiteSpace(order.ReportId), isReport);
        Refuse("from", order.From is not null && !isMeter && !isReport);
        Refuse("to", order.To is not null && !isMeter && !isReport);
        Refuse("facilityId", order.FacilityId is not null && !isReport);
        Refuse("teamId", order.TeamId is not null && !isReport);
        Refuse("assetId", order.AssetId is not null && !isReport);
        errors.CheckOptionalLanguage("language", order.Language);
        RejectedException.ThrowIfAny(errors);

        void Need(string field, bool isThere, bool isNeeded)
        {
            if (isNeeded && !isThere)
            {
                errors[field] = ["required"];
            }

            Refuse(field, isThere && !isNeeded);
        }

        void Refuse(string field, bool isRefused)
        {
            if (isRefused)
            {
                errors[field] = ["not_supported"];
            }
        }
    }

    private static void NeedNotes(IReadOnlyCollection<AccessGrant> grants, Guid facilityId)
    {
        if (!AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, facilityId))
        {
            throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
        }
    }

    private async Task<InsightData> ReadMeasurementAsync(
        IReadOnlyCollection<AccessGrant> grants, InsightOrder order, CancellationToken cancellationToken)
    {
        var meter = await measurements.FindAsync(
            MeasurementReader.ScopeOf(grants), order.MeterId!.Value, cancellationToken);
        var facilityId = meter.AssetId is { } assetId
            ? await context.Assets.Where(row => row.Id == assetId).Select(row => row.FacilityId).SingleAsync(cancellationToken)
            : await context.Locations.Where(row => row.Id == meter.LocationId).Select(row => row.FacilityId)
                .SingleAsync(cancellationToken);
        NeedNotes(grants, facilityId);
        var now = clock.GetUtcNow();
        var zone = TimeZoneInfo.FindSystemTimeZoneById(await context.Facilities.Where(row => row.Id == facilityId)
            .Select(row => row.TimeZone).SingleAsync(cancellationToken));
        var (from, to) = DaysOf(order, zone.DayOf(now));
        var (start, end) = (WorkingTime.ToUtc(from, 0, zone), WorkingTime.ToUtc(to.AddDays(1), 0, zone));
        var readings = await context.CountingReadings(meter.Id).AsNoTracking()
            .Where(row => row.ObservedAt >= start && row.ObservedAt < end)
            .OrderBy(row => row.ObservedAt).ThenBy(row => row.Id)
            .Select(row => new { row.Id, row.ObservedAt, row.Value, row.WorkOrderId })
            .Take(MostSources + 1).ToListAsync(cancellationToken);
        RefuseTooMany(readings.Count);

        var limits = await context.MeasurementLimits.AsNoTracking()
            .Where(row => row.MeterId == meter.Id && row.ValidFrom < end)
            .OrderByDescending(row => row.ValidFrom).ThenByDescending(row => row.Number).ToListAsync(cancellationToken);
        var used = readings
            .Select(reading => (reading.Value, Limit: limits.Find(limit => limit.ValidFrom <= reading.ObservedAt)))
            .Where(pair => pair.Limit is not null).ToList();

        List<InsightFact> facts =
        [
            Fact("measurement", subject: meter.Name),
            Fact("period", subject: PeriodOf(from, to)),
            Fact("count", readings.Count),
        ];
        if (readings.Count > 0)
        {
            var longest = TimeSpan.FromDays(meter.IntervalDays);
            facts.Add(Fact("lowest", readings.Min(row => row.Value), meter.Unit));
            facts.Add(Fact("highest", readings.Max(row => row.Value), meter.Unit));
            facts.Add(Fact("mean", Round(readings.Average(row => row.Value)), meter.Unit));
            facts.Add(Fact("gaps", readings.Zip(readings.Skip(1), (first, next) => next.ObservedAt - first.ObservedAt)
                .Count(pause => pause > longest)));
        }

        foreach (var limit in used.Select(pair => pair.Limit!).DistinctBy(limit => limit.Id).OrderBy(limit => limit.Number))
        {
            if (limit.Lower is { } lower)
            {
                facts.Add(Fact("lowerLimit", lower, meter.Unit));
            }

            if (limit.Upper is { } upper)
            {
                facts.Add(Fact("upperLimit", upper, meter.Unit));
            }
        }

        if (used.Count > 0)
        {
            facts.Add(Fact("crossed", used.Count(pair => pair.Limit!.IsBrokenBy(pair.Value))));
        }

        return Data(
            order with { From = from, To = to }, meter.Unit, now, [.. readings.Select(row => row.Id)],
            new([.. readings.Select(row => row.WorkOrderId).OfType<Guid>().Distinct()], []), facts, [],
            readings.Count >= FewestReadings, facilityId, readings.Select(row => $"{row.Id} {row.Value}"));

        InsightFact Fact(string key, decimal? number = null, string? unit = null, string? subject = null) =>
            InsightTexts.Fact(order.Language!, key, number, unit, subject);
    }

    /// <summary>Only the totals, so no row and no name of a person leaves the report.</summary>
    private async Task<InsightData> ReadReportAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, InsightOrder order, CancellationToken cancellationToken)
    {
        var filter = new ReportFilter(order.From, order.To, order.FacilityId, order.TeamId, order.AssetId);
        var answer = await reports.AskAsync(active, grants, order.ReportId!, filter, order.Language, cancellationToken);
        RefuseTooMany(answer.Facts.Count);
        var hasDays = answer.Report.Time is not ReportTime.Now;
        var used = hasDays ? order with { From = answer.Question.From, To = answer.Question.To } : order;
        var usual = answer.Report.Unit is ReportUnit.Count ? null : answer.Texts.Units[answer.Report.Unit];
        List<InsightFact> facts = [Fact("report", subject: answer.Texts.Reports[answer.Report.Id].Name)];
        if (hasDays)
        {
            facts.Add(Fact("period", subject: PeriodOf(answer.Question.From, answer.Question.To)));
        }

        facts.Add(Fact("rows", answer.Facts.Count));
        facts.AddRange(answer.Totals.Select(total => total.Value is { } value
            ? Fact("total", Round(value), total.Unit ?? usual)
            : Fact("noTotal")));
        if (answer.IsPartial)
        {
            facts.Add(Fact("partial"));
        }

        Guid[] ids = [.. answer.Facts.Select(fact => fact.Id).Distinct()];
        // Something that still runs gets longer with every second, so its length says nothing about a change of the data.
        var isGrowing = answer.Report.Unit is ReportUnit.Minutes or ReportUnit.Hours;
        return Data(
            used, usual, answer.Question.Now, ids,
            await origins.FindAsync(answer.Report.Subject, ids, cancellationToken), facts, [],
            answer.Facts.Count >= FewestRows, order.FacilityId,
            answer.Facts.Select(fact => isGrowing
                ? $"{fact.Id} {fact.On:O}"
                : $"{fact.Id} {fact.On:O} {fact.Numerator} {fact.Denominator} {fact.Unit}"),
            withFacts: !isGrowing);

        InsightFact Fact(string key, decimal? number = null, string? unit = null, string? subject = null) =>
            InsightTexts.Fact(order.Language!, key, number, unit, subject);
    }

    /// <summary>
    /// Of an answer only a number, a yes or a no is said. Free text, places, files and signatures count as answered and are
    /// never sent.
    /// </summary>
    private async Task<InsightData> ReadInspectionAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, InsightOrder order, CancellationToken cancellationToken)
    {
        var row = await inspections.FindAsync(grants, userId, order.InspectionId!.Value, cancellationToken);
        NeedNotes(grants, row.FacilityId);
        var form = await forms.ReadAsync(row, cancellationToken);
        var given = form.Given.Where(ProcedureEvaluator.HasContent).DistinctBy(answer => answer.FieldId)
            .ToDictionary(answer => answer.FieldId);
        var questions = form.Procedure.Definition.Sections.SelectMany(section => section.Fields)
            .Where(field => field is not PictureField && form.IsVisible(field.Id)).ToList();
        var open = questions.FindAll(field => !given.ContainsKey(field.Id));
        var failed = questions.FindAll(field => form.Result.FailedFieldIds.Contains(field.Id));
        List<InsightFact> facts =
        [
            Fact("questions", questions.Count),
            Fact("answered", questions.Count - open.Count),
            Fact("unanswered", open.Count),
            Fact("failed", failed.Count),
            .. questions.Where(field => given.ContainsKey(field.Id)).Select(field => (field, given[field.Id]) switch
            {
                (NumberField number, NumberAnswer answer) => Fact("number", answer.Value, number.Unit, field.Label),
                (ScoreField, NumberAnswer answer) => Fact("number", answer.Value, subject: field.Label),
                (_, BooleanAnswer answer) => Fact(answer.Value ? "yes" : "no", subject: field.Label),
                _ => Fact("answer", subject: field.Label),
            }),
            .. failed.Select(field => Fact("failure", subject: field.Label)),
            .. open.Select(field => Fact("open", subject: field.Label)),
        ];
        return Data(
            order, null, clock.GetUtcNow(), [row.Id],
            await origins.FindAsync(ReportSubject.Inspection, [row.Id], cancellationToken), facts,
            open.ConvertAll(field => field.Label), open.Count < questions.Count, row.FacilityId, [$"{row.AnswersVersion}"]);

        InsightFact Fact(string key, decimal? number = null, string? unit = null, string? subject = null) =>
            InsightTexts.Fact(order.Language!, key, number, unit, subject);
    }

    private static InsightData Data(
        InsightOrder order, string? unit, DateTimeOffset readAt, Guid[] sourceIds, InsightOrigin origin,
        List<InsightFact> facts, List<string> unanswered, bool isEnough, Guid? facilityId, IEnumerable<string> values,
        bool withFacts = true) => new(
        order, order.Language!, unit, readAt, sourceIds, origin, facts, unanswered, isEnough, facilityId,
        SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { order, facts = withFacts ? facts : [], values })));

    private static (DateOnly From, DateOnly To) DaysOf(InsightOrder order, DateOnly today)
    {
        var asked = WorkPeriod.Read(false, order.From, order.To);
        var to = asked?.To ?? asked?.From?.AddDays(UsualDays - 1) ?? today;
        return (asked?.From ?? to.AddDays(1 - UsualDays), to);
    }

    private static void RefuseTooMany(int count)
    {
        if (count > MostSources)
        {
            throw new RejectedException(RejectionKind.Conflict, "insight.too_large");
        }
    }

    private static decimal Round(decimal value) => Math.Round(value, Digits, MidpointRounding.AwayFromZero);

    private static string PeriodOf(DateOnly from, DateOnly to) =>
        string.Create(CultureInfo.InvariantCulture, $"{from:yyyy-MM-dd} \u2013 {to:yyyy-MM-dd}");
}
