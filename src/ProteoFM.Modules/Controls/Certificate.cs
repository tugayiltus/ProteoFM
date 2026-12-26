using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Controls;

/// <summary>A certificate of an asset. What it says stands in its versions, and none of them goes away.</summary>
public sealed class Certificate : ITenantOwned
{
    /// <summary>What the audit log calls it.</summary>
    public const string Subject = "certificate";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid AssetId { get; init; }

    public required string Name { get; init; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>
    /// When the worker reminds that the newest version ends soon. Empty after the reminder and for a version that has ended.
    /// While the asset is out of use it moves on day by day, and nobody is reminded.
    /// </summary>
    public DateTimeOffset? NextNoticeAt { get; set; }

    /// <summary>Rises with each renewal, so that two people do not renew the same version.</summary>
    public int Version { get; set; } = 1;

    /// <summary>
    /// Starts the reminder for the newest version. It goes out when the certificate comes into the usual list of what ends
    /// soon.
    /// </summary>
    /// <param name="validUntil">The last day of the newest version.</param>
    /// <param name="zone">The time zone of the site.</param>
    /// <param name="now">The present time.</param>
    internal void ScheduleNotice(DateOnly validUntil, TimeZoneInfo zone, DateTimeOffset now) => NextNoticeAt =
        validUntil < zone.DayOf(now) ? null : zone.NoticeOn(validUntil.AddDays(-CertificateReader.UsualDays));
}

/// <summary>What the certificate said from one day to another. It never changes. Only its file may follow once.</summary>
public sealed class CertificateVersion : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid CertificateId { get; init; }

    /// <summary>Counts from 1.</summary>
    public required int Number { get; init; }

    /// <summary>The number on the paper.</summary>
    public required string DocumentNumber { get; init; }

    public required string Issuer { get; init; }

    public required DateOnly ValidFrom { get; init; }

    /// <summary>The last day.</summary>
    public required DateOnly ValidUntil { get; init; }

    /// <summary>The scan of the paper. Null until somebody adds it, and again when it was harmful and is deleted.</summary>
    public Guid? FileId { get; set; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
