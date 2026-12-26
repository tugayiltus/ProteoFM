using System.Text.Json;
using System.Text.Json.Serialization;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Compliance;

/// <summary>A form that was handed in.</summary>
/// <param name="Procedure">The questions of the version that was filled, in their storage format.</param>
public sealed record ComplianceForm(InspectionHeading Heading, string Procedure, InspectionDetails Inspection)
{
    internal InspectionSheet ToSheet() => new(
        Heading, ProcedureJson.Read(Procedure), Inspection, new Dictionary<Guid, PicturePixels>());
}

/// <summary>A file that was added to the work. The record names it and does not hold it.</summary>
public sealed record ComplianceFile(Guid Id, string Name, DateTimeOffset AddedAt);

/// <summary>Everything that a record says, as it was at the approval.</summary>
/// <param name="Locale">The language of the organization at that time.</param>
/// <param name="TimeZone">The one of the facility.</param>
/// <param name="SourceId">The work or the inspection.</param>
/// <param name="PreviousId">The record that this one follows.</param>
/// <param name="Work">Empty for an inspection.</param>
/// <param name="Files">Those of the work. A form names its own evidence.</param>
/// <param name="Forms">The forms of the work, the first one first, or the one inspection.</param>
/// <param name="Findings">Those of the forms and of the work, and the one that the work corrects.</param>
public sealed record ComplianceSnapshot(
    string Organization, string Locale, string TimeZone, ComplianceSource Source, Guid SourceId, int Number,
    Guid? PreviousId, string? ApprovedByName, DateTimeOffset ApprovedAt, WorkOrderSheet? Work,
    IReadOnlyList<ComplianceFile> Files, IReadOnlyList<ComplianceForm> Forms,
    IReadOnlyList<FindingDetails> Findings)
{
    /// <summary>PostgreSQL sorts the properties of `jsonb`, so the kind of an answer does not always come first.</summary>
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        AllowOutOfOrderMetadataProperties = true,
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) },
    };

    public string Write() => JsonSerializer.Serialize(this, Options);

    public static ComplianceSnapshot Read(string json) => JsonSerializer.Deserialize<ComplianceSnapshot>(json, Options)!;
}
