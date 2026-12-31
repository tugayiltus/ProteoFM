using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.Telemetry;

namespace ProteoFM.Modules.Data;

internal sealed class ChannelConfiguration : IEntityTypeConfiguration<Channel>
{
    /// <summary>A sensor is at one machine at a time. The migration adds this rule by hand (ADR-0087).</summary>
    internal const string OneMachineAtATime = "ex_channels_sensor";

    public void Configure(EntityTypeBuilder<Channel> builder)
    {
        builder.ToTable("channels", Schemas.Organization, table =>
        {
            table.HasCheckConstraint(
                "ck_channels_source",
                "num_nonnulls(source_system, key, expected_seconds) = CASE WHEN source = 'Manual' THEN 0 ELSE 3 END");
            table.HasCheckConstraint(
                "ck_channels_interval",
                $"expected_seconds BETWEEN {ChannelChange.ShortestInterval} AND {ChannelChange.LongestInterval}");
            table.HasCheckConstraint(
                "ck_channels_removal",
                "num_nonnulls(removed_at, removed_by, removal_reason) IN (0, 3) AND (removed_at IS NULL OR NOT is_active)");
            table.HasCheckConstraint("ck_channels_off", "deactivated_at IS NULL OR NOT is_active");
            table.HasCheckConstraint("ck_channels_time", "removed_at > installed_at");
            table.HasCheckConstraint(
                "ck_channels_sensor", "source <> 'Manual' OR num_nonnulls(installed_at, removed_at) = 0");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.HasAlternateKey(row => new { row.TenantId, row.MeterId, row.Id });
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Quantity).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Unit).HasMaxLength(SampleUnits.LongestSign);
        builder.Property(row => row.Source).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.SourceSystem).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Key).HasMaxLength(Lengths.Key);
        builder.Property(row => row.RemovalReason).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Version).IsConcurrencyToken();

        // The name of a system stays when its connection gets a new key, so the channel belongs to the name.
        builder.HasIndex(row => new { row.TenantId, row.SourceSystem, row.Key }).HasFilter("key IS NOT NULL");

        // The readings by hand are those of the meter, so there is one such channel.
        builder.HasIndex(row => new { row.TenantId, row.MeterId }).IsUnique().HasFilter("source = 'Manual'");
        builder.HasOne<Meter>().WithMany().HasForeignKey(row => new { row.TenantId, row.MeterId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ChannelChoiceConfiguration : IEntityTypeConfiguration<ChannelChoice>
{
    public void Configure(EntityTypeBuilder<ChannelChoice> builder)
    {
        builder.ToTable("channel_choices", Schemas.Organization);
        builder.Property(row => row.Reason).HasMaxLength(Lengths.Reason);
        builder.HasIndex(row => new { row.TenantId, row.MeterId, row.ValidFrom });
        builder.HasOne<Channel>().WithMany().HasForeignKey(row => new { row.TenantId, row.MeterId, row.ChannelId })
            .HasPrincipalKey(row => new { row.TenantId, row.MeterId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ChannelOutageConfiguration : IEntityTypeConfiguration<ChannelOutage>
{
    public void Configure(EntityTypeBuilder<ChannelOutage> builder)
    {
        builder.ToTable("channel_outages", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_channel_outages_time",
            "opened_at > last_sample_at AND ended_at >= opened_at AND next_sample_at > last_sample_at"
            + " AND (next_sample_at IS NULL OR ended_at IS NOT NULL)"));
        builder.HasIndex(row => new { row.TenantId, row.ChannelId }).IsUnique().HasFilter("ended_at IS NULL")
            .HasDatabaseName("ix_channel_outages_open");
        builder.HasIndex(row => new { row.TenantId, row.ChannelId, row.OpenedAt });
        builder.HasOne<Channel>().WithMany().HasForeignKey(row => new { row.TenantId, row.ChannelId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SampleConfiguration : IEntityTypeConfiguration<Sample>
{
    public void Configure(EntityTypeBuilder<Sample> builder)
    {
        builder.ToTable("samples", Schemas.Organization);

        // One value for each moment of a channel. The key also finds the samples of a period.
        builder.HasKey(row => new { row.TenantId, row.ChannelId, row.ObservedAt });
        builder.Property(row => row.Value).HasPrecision(SampleValues.Digits, SampleValues.Decimals);
        builder.Property(row => row.Quality).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.HasOne<Channel>().WithMany().HasForeignKey(row => new { row.TenantId, row.ChannelId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SampleSumConfiguration : IEntityTypeConfiguration<SampleSum>
{
    public void Configure(EntityTypeBuilder<SampleSum> builder)
    {
        builder.ToTable("sample_sums", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_sample_sums_values",
            "num_nonnulls(first_at, first_value, last_at, last_value, lowest, highest) = "
                + "CASE WHEN good + uncertain > 0 THEN 6 ELSE 0 END"));
        builder.HasKey(row => new { row.TenantId, row.ChannelId, row.StartAt, row.Epoch });
        foreach (var name in new[]
                 {
                     nameof(SampleSum.FirstValue), nameof(SampleSum.LastValue), nameof(SampleSum.Used),
                     nameof(SampleSum.UsedInGaps), nameof(SampleSum.Lowest), nameof(SampleSum.Highest),
                 })
        {
            builder.Property(name).HasPrecision(SampleValues.Digits, SampleValues.Decimals);
        }

        // A sum of many values has more digits than one of them.
        builder.Property(row => row.Total).HasPrecision(SampleValues.Digits + SampleValues.Decimals, SampleValues.Decimals);
        builder.HasOne<Channel>().WithMany().HasForeignKey(row => new { row.TenantId, row.ChannelId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
