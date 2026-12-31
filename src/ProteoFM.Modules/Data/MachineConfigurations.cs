using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Integrations;
using ProteoFM.Modules.Machines;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Reliability;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Data;

internal sealed class MachineCodeConfiguration : IEntityTypeConfiguration<MachineCode>
{
    public void Configure(EntityTypeBuilder<MachineCode> builder)
    {
        builder.ToTable("machine_codes", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_machine_codes_named", "(meaning IS NULL) = (changed_by IS NULL)");
            table.HasCheckConstraint(
                "ck_machine_codes_downtime",
                "CASE WHEN is_downtime THEN num_nonnulls(meaning, work_type_id, priority) = 3 "
                    + "ELSE num_nonnulls(work_type_id, category_id, priority) = 0 END");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.SourceSystem).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Code).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Meaning).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Priority).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.SourceSystem, row.Code }).IsUnique();
        builder.HasOne<WorkType>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkTypeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<RequestCategory>().WithMany().HasForeignKey(row => new { row.TenantId, row.CategoryId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MachineDeviceConfiguration : IEntityTypeConfiguration<MachineDevice>
{
    public void Configure(EntityTypeBuilder<MachineDevice> builder)
    {
        builder.ToTable("machine_devices", Schemas.Organization);
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.SourceSystem).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Key).HasMaxLength(Lengths.Key);
        builder.Property(row => row.Version).IsConcurrencyToken();

        // A key names one machine at a time. One out of use keeps its history, and its key can name another machine.
        builder.HasIndex(row => new { row.TenantId, row.SourceSystem, row.Key }).IsUnique().HasFilter("is_active");
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MachineAlarmConfiguration : IEntityTypeConfiguration<MachineAlarm>
{
    public void Configure(EntityTypeBuilder<MachineAlarm> builder)
    {
        builder.ToTable("machine_alarms", Schemas.Organization, table =>
        {
            table.HasCheckConstraint(
                "ck_machine_alarms_end",
                "ended_at >= opened_at AND num_nonnulls(ended_by, end_reason) IN (0, 2) "
                    + "AND (ended_by IS NULL OR ended_at IS NOT NULL)");
            table.HasCheckConstraint(
                "ck_machine_alarms_downtime",
                "(downtime_id IS NOT NULL OR NOT opened_downtime) AND (downtime_id IS NULL) = (work_order_id IS NULL)");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.EndReason).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Version).IsConcurrencyToken();

        // The same alarm is open once, also for two messages at the same moment.
        builder.HasIndex(row => new { row.TenantId, row.DeviceId, row.CodeId }).IsUnique().HasFilter("ended_at IS NULL");
        builder.HasIndex(row => new { row.TenantId, row.DowntimeId }).IsUnique().HasFilter("opened_downtime");
        builder.HasOne<MachineDevice>().WithMany().HasForeignKey(row => new { row.TenantId, row.DeviceId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MachineCode>().WithMany().HasForeignKey(row => new { row.TenantId, row.CodeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Downtime>().WithMany().HasForeignKey(row => new { row.TenantId, row.DowntimeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MachineEventConfiguration : IEntityTypeConfiguration<MachineEvent>
{
    public void Configure(EntityTypeBuilder<MachineEvent> builder)
    {
        builder.ToTable("machine_events", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_machine_events_review",
            "num_nonnulls(reviewed_by, reviewed_at, review_note) IN (0, 3) "
                + "AND (review IS NOT NULL OR reviewed_at IS NULL)"));
        builder.Property(row => row.SourceSystem).HasMaxLength(Lengths.Code);
        builder.Property(row => row.MessageId).HasMaxLength(Lengths.Key);
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.State).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Review).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.ReviewNote).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Version).IsConcurrencyToken();

        // The same message counts once, also when it comes twice at the same moment or through another connection.
        builder.HasIndex(row => new { row.TenantId, row.SourceSystem, row.MessageId }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.DeviceId, row.CodeId, row.OccurredAt });
        builder.HasOne<MachineDevice>().WithMany().HasForeignKey(row => new { row.TenantId, row.DeviceId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MachineCode>().WithMany().HasForeignKey(row => new { row.TenantId, row.CodeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MachineAlarm>().WithMany().HasForeignKey(row => new { row.TenantId, row.AlarmId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Connector>().WithMany().HasForeignKey(row => new { row.TenantId, row.ConnectorId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
