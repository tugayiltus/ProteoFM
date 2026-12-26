using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;

namespace ProteoFM.Modules.Data;

internal sealed class ControlPlanConfiguration : IEntityTypeConfiguration<ControlPlan>
{
    public void Configure(EntityTypeBuilder<ControlPlan> builder)
    {
        builder.ToTable("control_plans", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_control_plans_inspector", "num_nonnulls(inspector_id, outside_body) = 1");
            table.HasCheckConstraint("ck_control_plans_period", "every BETWEEN 1 AND 365 AND reminder_days BETWEEN 0 AND 365");
            table.HasCheckConstraint("ck_control_plans_notice", "is_active OR next_notice_at IS NULL");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Title).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Type).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.OutsideBody).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Standard).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Unit).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => row.NextNoticeAt).HasFilter("next_notice_at IS NOT NULL");
        builder.HasIndex(row => new { row.TenantId, row.NextDueOn });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.InspectorId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ControlRecordConfiguration : IEntityTypeConfiguration<ControlRecord>
{
    public void Configure(EntityTypeBuilder<ControlRecord> builder)
    {
        builder.ToTable("control_records", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_control_records_inspector", "num_nonnulls(inspector_id, outside_body) = 1"));
        builder.Property(row => row.Outcome).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.OutsideBody).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Note).HasMaxLength(Lengths.Description);
        builder.HasIndex(row => new { row.TenantId, row.PlanId, row.PerformedOn });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ControlPlan>().WithMany().HasForeignKey(row => new { row.TenantId, row.PlanId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.InspectorId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
