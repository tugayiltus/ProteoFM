using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Reports;

namespace ProteoFM.Modules.Data;

internal sealed class ReportBoardConfiguration : IEntityTypeConfiguration<ReportBoard>
{
    public void Configure(EntityTypeBuilder<ReportBoard> builder)
    {
        builder.ToTable("dashboards", Schemas.Organization);
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.SharedWith).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Cards).IsJsonList();
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.UserId, row.Name }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ReportScheduleConfiguration :
    IEntityTypeConfiguration<ReportSchedule>, IEntityTypeConfiguration<ReportRun>
{
    public void Configure(EntityTypeBuilder<ReportSchedule> builder)
    {
        builder.ToTable("report_schedules", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_report_schedules_minute", "minute BETWEEN 0 AND 1439");
            table.HasCheckConstraint(
                "ck_report_schedules_day",
                "CASE frequency WHEN 'Daily' THEN day IS NULL WHEN 'Weekly' THEN day IS NOT NULL AND day BETWEEN 1 AND 7 "
                + "ELSE day IS NOT NULL AND day BETWEEN 1 AND 28 END");
            table.HasCheckConstraint("ck_report_schedules_state", "(state = 'Active') = (next_run_at IS NOT NULL)");
            table.HasCheckConstraint("ck_report_schedules_recipients", "cardinality(recipient_ids) BETWEEN 1 AND 20");
        });
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.ReportId).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Filter).IsJson();
        builder.Property(row => row.Format).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Language).HasMaxLength(Lengths.Locale);
        builder.Property(row => row.Frequency).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.State).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.UserId, row.Name });
        builder.HasIndex(row => row.NextRunAt).HasFilter("next_run_at IS NOT NULL");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<ReportRun> builder)
    {
        builder.ToTable("report_runs", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_report_runs_period", "period_from <= period_to");
            table.HasCheckConstraint("ck_report_runs_sent", "state <> 'Sent' OR (sent_at IS NOT NULL AND expires_at > sent_at)");
            table.HasCheckConstraint("ck_report_runs_next_try", "next_try_at IS NULL OR state = 'Failed'");
        });
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.ReportId).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Filter).IsJson();
        builder.Property(row => row.Format).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Language).HasMaxLength(Lengths.Locale);
        builder.Property(row => row.State).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.LastError).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Version).IsConcurrencyToken();

        // One delivery for each recipient and period, also when two workers start the same schedule.
        builder.HasIndex(row => new { row.TenantId, row.ScheduleId, row.RecipientId, row.PeriodFrom, row.PeriodTo }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.RecipientId, row.CreatedAt });
        builder.HasIndex(row => new { row.TenantId, row.OwnerId, row.CreatedAt });
        builder.HasIndex(row => row.NextTryAt).HasFilter("next_try_at IS NOT NULL");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ReportSchedule>().WithMany().HasForeignKey(row => new { row.TenantId, row.ScheduleId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
