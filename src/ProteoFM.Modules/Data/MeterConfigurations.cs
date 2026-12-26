using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Data;

internal sealed class MeterConfiguration : IEntityTypeConfiguration<Meter>
{
    private const int LongestUnit = 20;

    public void Configure(EntityTypeBuilder<Meter> builder)
    {
        builder.ToTable("meters", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_meters_interval", "interval_days BETWEEN 1 AND 365");
            table.HasCheckConstraint("ck_meters_ask", "is_active OR ask_at IS NULL");
            table.HasCheckConstraint("ck_meters_place", "num_nonnulls(asset_id, location_id) = 1");
            table.HasCheckConstraint("ck_meters_epoch", "epoch >= 0 AND (epoch = 0 OR kind = 'Counter')");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Unit).HasMaxLength(LongestUnit);
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.ReadingTitle).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => row.AskAt).HasFilter("ask_at IS NOT NULL");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(row => new { row.TenantId, row.LocationId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkType>().WithMany().HasForeignKey(row => new { row.TenantId, row.ReadingWorkTypeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Team>().WithMany().HasForeignKey(row => new { row.TenantId, row.ReadingTeamId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MeterReadingConfiguration : IEntityTypeConfiguration<MeterReading>
{
    public void Configure(EntityTypeBuilder<MeterReading> builder)
    {
        builder.ToTable("meter_readings", Schemas.Organization, table =>
        {
            table.HasCheckConstraint(
                "ck_meter_readings_reason", "(reason IS NOT NULL) = (kind = 'Reset' OR corrects_id IS NOT NULL)");
            table.HasCheckConstraint("ck_meter_readings_time", "observed_at <= recorded_at");
            table.HasCheckConstraint("ck_meter_readings_origin", "(origin IS NULL) = (external_id IS NULL)");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.HasAlternateKey(row => new { row.TenantId, row.MeterId, row.Id });
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Value).HasPrecision(MeterValues.Digits, MeterValues.Decimals);
        builder.Property(row => row.Reason).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Origin).HasMaxLength(Lengths.Code);
        builder.Property(row => row.ExternalId).HasMaxLength(Lengths.Key);
        builder.Property(row => row.ReviewReason).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.HasIndex(row => new { row.TenantId, row.MeterId, row.ObservedAt });

        // One message makes one reading in the organization, whichever meter or measurement it is sent to (ADR-0057).
        builder.HasIndex(row => new { row.TenantId, row.Origin, row.ExternalId }).IsUnique()
            .HasFilter("origin IS NOT NULL");
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.DeviceId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        // A line is corrected once. The next correction takes the place of the new line.
        builder.HasIndex(row => new { row.TenantId, row.MeterId, row.CorrectsId }).IsUnique()
            .HasFilter("corrects_id IS NOT NULL");
        builder.HasOne<Meter>().WithMany().HasForeignKey(row => new { row.TenantId, row.MeterId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MeterReading>().WithMany().HasForeignKey(row => new { row.TenantId, row.MeterId, row.CorrectsId })
            .HasPrincipalKey(row => new { row.TenantId, row.MeterId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MeterRuleConfiguration : IEntityTypeConfiguration<MeterRule>
{
    public void Configure(EntityTypeBuilder<MeterRule> builder)
    {
        builder.ToTable("meter_rules", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_meter_rules_use",
            "(condition = 'EveryUse') = (start_value IS NOT NULL) AND (condition <> 'EveryUse' OR threshold > 0)"));
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Condition).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Threshold).HasPrecision(MeterValues.Digits, MeterValues.Decimals);
        builder.Property(row => row.StartValue).HasPrecision(MeterValues.Digits, MeterValues.Decimals);
        builder.Property(row => row.Title).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Description).HasMaxLength(Lengths.Description);
        builder.Property(row => row.Priority).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasOne<Meter>().WithMany().HasForeignKey(row => new { row.TenantId, row.MeterId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkType>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkTypeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<RequestCategory>().WithMany().HasForeignKey(row => new { row.TenantId, row.CategoryId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Team>().WithMany().HasForeignKey(row => new { row.TenantId, row.TeamId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MeterCrossingConfiguration : IEntityTypeConfiguration<MeterCrossing>
{
    public void Configure(EntityTypeBuilder<MeterCrossing> builder)
    {
        builder.ToTable("meter_crossings", Schemas.Organization, table =>
            table.HasCheckConstraint("ck_meter_crossings_period", "period >= 1"));

        // One crossing makes one work, whatever runs twice.
        builder.HasIndex(row => new { row.TenantId, row.RuleId, row.Period }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.WorkOrderId }).IsUnique();
        builder.HasOne<MeterRule>().WithMany().HasForeignKey(row => new { row.TenantId, row.RuleId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MeterReading>().WithMany().HasForeignKey(row => new { row.TenantId, row.ReadingId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MeterReadingTaskConfiguration : IEntityTypeConfiguration<MeterReadingTask>
{
    public void Configure(EntityTypeBuilder<MeterReadingTask> builder)
    {
        builder.ToTable("meter_reading_tasks", Schemas.Organization);

        // A meter asks once until somebody answers.
        builder.HasIndex(row => new { row.TenantId, row.MeterId }).IsUnique().HasFilter("answered_at IS NULL");
        builder.HasIndex(row => new { row.TenantId, row.WorkOrderId }).IsUnique();
        builder.HasOne<Meter>().WithMany().HasForeignKey(row => new { row.TenantId, row.MeterId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
