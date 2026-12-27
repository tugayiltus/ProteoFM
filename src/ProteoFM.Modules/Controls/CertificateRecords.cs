using System.Text.Json.Serialization;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Controls;

/// <summary>What the paper says.</summary>
/// <param name="DocumentNumber">The number on the paper.</param>
/// <param name="Issuer">Who gave it out.</param>
/// <param name="ValidFrom">The first day.</param>
/// <param name="ValidUntil">The last day.</param>
public sealed record CertificateTerms(
    string DocumentNumber, string Issuer, [property: JsonRequired] DateOnly ValidFrom,
    [property: JsonRequired] DateOnly ValidUntil)
{
    internal void Check(Dictionary<string, string[]> errors)
    {
        errors.CheckText("documentNumber", DocumentNumber, Lengths.Name);
        errors.CheckText("issuer", Issuer, Lengths.Name);
        if (ValidUntil < ValidFrom)
        {
            errors["validUntil"] = ["certificate.ends_before_start"];
        }
    }
}

/// <param name="AssetId">The certificate stays with this asset.</param>
/// <param name="Name">What it is called through all versions.</param>
/// <param name="Terms">What the first version says.</param>
public sealed record NewCertificate(
    [property: JsonRequired] Guid AssetId, string Name, [property: JsonRequired] CertificateTerms Terms);

/// <param name="Version">The version that the person saw.</param>
/// <param name="Terms">What the next version says. It has to end later than the one before.</param>
public sealed record CertificateRenewal([property: JsonRequired] int Version, [property: JsonRequired] CertificateTerms Terms);

public enum CertificateState
{
    /// <summary>Its first day is still to come.</summary>
    Upcoming,
    Valid,
    Ended,
}

/// <param name="ScanState">Only a clean file opens.</param>
public sealed record CertificateFile(Guid Id, string Name, string ContentType, FileScanState ScanState);

/// <param name="CreatedBy">The name of whoever entered it, or null when that person is not a member any more.</param>
public sealed record CertificateVersionItem(
    Guid Id, int Number, string DocumentNumber, string Issuer, DateOnly ValidFrom, DateOnly ValidUntil,
    CertificateState State, CertificateFile? File, string? CreatedBy, DateTimeOffset CreatedAt)
{
    /// <summary>Always <c>compliance.no_guarantee</c>: the record is no guarantee that a law or a standard is met.</summary>
    public string Notice { get; } = ComplianceNotice.NoGuarantee;
}

/// <param name="State">Valid when any version is valid today. Otherwise the state of the newest one.</param>
/// <param name="ValidUntil">The last day of the newest version.</param>
/// <param name="Versions">The newest first. An old one stays also after its end.</param>
public sealed record CertificateItem(
    Guid Id, int Version, AssetReference Asset, Guid FacilityId, string Name, CertificateState State, DateOnly ValidUntil,
    IReadOnlyList<CertificateVersionItem> Versions)
{
    /// <summary>Always <c>compliance.no_guarantee</c>: the record is no guarantee that a law or a standard is met.</summary>
    public string Notice { get; } = ComplianceNotice.NoGuarantee;
}
