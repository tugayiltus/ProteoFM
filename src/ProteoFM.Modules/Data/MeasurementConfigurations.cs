using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Measurements;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Data;

internal sealed class MeasurementDefinitionConfiguration : IEntityTypeConfiguration<MeasurementDefinition>
{
    public void Configure(EntityTypeBuilder<MeasurementDefinition> builder)
    {
        builder.ToTable("measurement_definitions", Schemas.Organization, table =>
            table.HasCheckConstraint("ck_measurement_definitions_decimals", $"decimals BETWEEN 0 AND {MeterValues.Decimals}"));
        builder.HasKey(row => row.MeterId);
        builder.Property(row => row.MeterId).ValueGeneratedNever();
        builder.Property(row => row.Kind).HasMaxLength(Lengths.Code);
        builder.HasOne<Meter>().WithOne().HasForeignKey<MeasurementDefinition>(row => new { row.TenantId, row.MeterId })
            .HasPrincipalKey<Meter>(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.DeviceId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MeasurementLimitConfiguration : IEntityTypeConfiguration<MeasurementLimit>
{
    public void Configure(EntityTypeBuilder<MeasurementLimit> builder)
    {
        builder.ToTable("measurement_limits", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_measurement_limits_number", "number >= 1");
            table.HasCheckConstraint(
                "ck_measurement_limits_lower", "(lower IS NOT NULL) = (operator IN ('Below', 'AtOrBelow', 'Outside'))");
            table.HasCheckConstraint(
                "ck_measurement_limits_upper", "(upper IS NOT NULL) = (operator IN ('Above', 'AtOrAbove', 'Outside'))");
            table.HasCheckConstraint("ck_measurement_limits_order", "lower < upper");
            table.HasCheckConstraint(
                "ck_measurement_limits_work", "num_nonnulls(title, priority) = CASE WHEN makes_work THEN 2 ELSE 0 END");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.MeterId, row.Id });
        builder.Property(row => row.Operator).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Lower).HasPrecision(MeterValues.Digits, MeterValues.Decimals);
        builder.Property(row => row.Upper).HasPrecision(MeterValues.Digits, MeterValues.Decimals);
        builder.Property(row => row.Title).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Priority).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.HasIndex(row => new { row.TenantId, row.MeterId, row.Number }).IsUnique();
        builder.HasOne<Meter>().WithMany().HasForeignKey(row => new { row.TenantId, row.MeterId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MeasurementAlarmConfiguration : IEntityTypeConfiguration<MeasurementAlarm>
{
    public void Configure(EntityTypeBuilder<MeasurementAlarm> builder)
    {
        builder.ToTable("measurement_alarms", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_measurement_alarms_end",
            "(ended_at IS NULL) = (ending_reading_id IS NULL) AND (ended_at IS NULL OR ended_at >= started_at)"));

        // At most one is open, whatever runs twice.
        builder.HasIndex(row => new { row.TenantId, row.MeterId }).IsUnique().HasFilter("ended_at IS NULL");
        builder.HasIndex(row => new { row.TenantId, row.MeterId, row.StartedAt });
        builder.HasIndex(row => new { row.TenantId, row.WorkOrderId }).IsUnique();
        builder.HasOne<Meter>().WithMany().HasForeignKey(row => new { row.TenantId, row.MeterId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MeasurementLimit>().WithMany().HasForeignKey(row => new { row.TenantId, row.MeterId, row.LimitId })
            .HasPrincipalKey(row => new { row.TenantId, row.MeterId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MeterReading>().WithMany().HasForeignKey(row => new { row.TenantId, row.MeterId, row.ReadingId })
            .HasPrincipalKey(row => new { row.TenantId, row.MeterId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MeterReading>().WithMany().HasForeignKey(row => new { row.TenantId, row.MeterId, row.EndingReadingId })
            .HasPrincipalKey(row => new { row.TenantId, row.MeterId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MeasurementReviewConfiguration : IEntityTypeConfiguration<MeasurementReview>
{
    public void Configure(EntityTypeBuilder<MeasurementReview> builder)
    {
        builder.ToTable("measurement_reviews", Schemas.Organization);

        // A reading is decided once.
        builder.HasKey(row => row.ReadingId);
        builder.Property(row => row.ReadingId).ValueGeneratedNever();
        builder.Property(row => row.Reason).HasMaxLength(Lengths.Reason);
        builder.HasOne<MeterReading>().WithOne().HasForeignKey<MeasurementReview>(row => new { row.TenantId, row.ReadingId })
            .HasPrincipalKey<MeterReading>(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
