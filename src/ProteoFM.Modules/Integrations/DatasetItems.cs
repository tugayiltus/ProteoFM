using System.Text.Json.Serialization;
using ProteoFM.Modules.Reports;

namespace ProteoFM.Modules.Integrations;

/// <param name="Version">Grows when a field changes its meaning or goes away. A new field does not change it.</param>
/// <param name="ReadAt">Every dataset is made from the records at the moment of the question, so this is its last refresh.</param>
/// <param name="Sites">The sites of the connection. The days of a row are days in the zone of its site.</param>
public sealed record DatasetOverview(
    int Version, Guid OrganizationId, string OrganizationName, DateTimeOffset ReadAt, IReadOnlyList<DatasetSite> Sites,
    IReadOnlyList<DatasetItem> Datasets);

/// <param name="TimeZone">The name of the zone in the IANA database.</param>
public sealed record DatasetSite(Guid Id, string Name, string TimeZone);

/// <param name="Id">Stays the same for ever. It is the number of the report on the screen.</param>
/// <param name="Definition">What the measure counts.</param>
/// <param name="Unit">The unit of the measure. A row can name a finer one, such as liters.</param>
/// <param name="Fold">How the rows make the total.</param>
/// <param name="Source">The records that the rows come from.</param>
/// <param name="TimeField">The time that puts a row on a day, or empty when the dataset shows how things are now.</param>
/// <param name="UsualDays">How many days a question without days is about, or empty.</param>
/// <param name="LongestDays">The longest period of one question, or empty.</param>
/// <param name="LooksAhead">Without days it shows the next ones, not the last ones.</param>
/// <param name="Columns">The fields of a row that this connection gets.</param>
public sealed record DatasetItem(
    string Id, string Name, string Definition, ReportUnit Unit, ReportFold Fold, string Source, string? TimeField,
    int? UsualDays, int? LongestDays, bool LooksAhead, IReadOnlyList<string> Columns);

public enum DatasetChange
{
    Added,
    Changed,

    /// <summary>The row left the dataset. It comes with its last values.</summary>
    Removed,
}

/// <param name="Key">Names the row from one reading to the next.</param>
/// <param name="Change">What happened since the earlier reading, or empty in a full reading.</param>
/// <param name="Id">The record behind the row.</param>
/// <param name="On">The day at the site, or empty.</param>
/// <param name="Value">Empty when it cannot be known.</param>
/// <param name="Numerator">Add these up, not the values, when the total is a mean or a share.</param>
/// <param name="Unit">The unit of this row when it is finer than that of the dataset.</param>
/// <param name="IsPartial">A part of what it is made from is missing.</param>
/// <param name="Price">The price of one unit of the part. The field is there only for a connection that may see costs.</param>
/// <param name="Currency">The currency of the price.</param>
public sealed record DatasetRow(
    string Key, DatasetChange? Change, Guid Id, string Name, Guid FacilityId, string FacilityName, DateOnly? On,
    Guid? TeamId, string? TeamName, Guid? AssetId, string? AssetName, string? Kind, decimal? Value, decimal? Numerator,
    decimal Denominator, string? Unit, bool IsPartial,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Price = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Currency = null);

/// <param name="Version">The version of the dictionary that describes the rows.</param>
/// <param name="From">The first day, or empty for a dataset without days.</param>
/// <param name="ReadAt">The moment that every page of this reading shows.</param>
/// <param name="Totals">The totals of the whole dataset at that moment, also in a reading of changes.</param>
/// <param name="Rows">One page.</param>
/// <param name="RowCount">The rows of all pages.</param>
/// <param name="IsPartial">A part of the records behind the figures is missing.</param>
/// <param name="NextCursor">Opens the next page. Empty on the last one.</param>
/// <param name="ChangeCursor">Asks later what changed since this reading.</param>
/// <param name="ExpiresAt">Until then both cursors work.</param>
public sealed record DatasetPage(
    string DatasetId, int Version, DateOnly? From, DateOnly? To, DateTimeOffset ReadAt, IReadOnlyList<string> Columns,
    IReadOnlyList<ReportFigure> Totals, IReadOnlyList<DatasetRow> Rows, int RowCount, bool IsPartial, string? NextCursor,
    string ChangeCursor, DateTimeOffset ExpiresAt);

/// <param name="From">The first day, both days count.</param>
/// <param name="FacilityId">Only this site.</param>
/// <param name="Language">The language of the names.</param>
/// <param name="Cursor">The next page of a reading. It stands alone.</param>
/// <param name="Since">What changed since a reading. It stands alone and asks the same question again.</param>
/// <param name="PageSize">From 1 to 1000. Without it 500.</param>
public sealed record DatasetQuestion(
    DateOnly? From, DateOnly? To, Guid? FacilityId, string? Language, string? Cursor, string? Since, int? PageSize);

/// <summary>What a snapshot keeps.</summary>
internal sealed record DatasetContent(
    ReportFilter Filter, string? Language, DateOnly? From, DateOnly? To, IReadOnlyList<ReportFigure> Totals, bool IsPartial,
    List<DatasetRow> Rows, List<DatasetRow>? Changes);
