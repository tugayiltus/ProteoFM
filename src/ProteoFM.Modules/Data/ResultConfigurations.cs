using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.Quality;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Data;

internal sealed class ResultLinkConfiguration : IEntityTypeConfiguration<ResultLink>
{
    public void Configure(EntityTypeBuilder<ResultLink> builder)
    {
        builder.ToTable("result_links", Schemas.Organization, table =>
            table.HasCheckConstraint("ck_result_links_end", "expires_at > created_at"));
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.RecipientName).HasMaxLength(Lengths.Name);
        builder.Property(row => row.RecipientEmail).HasMaxLength(Lengths.Email);
        builder.Property(row => row.CodeHash).HasMaxLength(Lengths.Hash);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => row.CodeHash).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.InspectionId, row.CreatedAt });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Inspection>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.InspectionId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ResultLinkOpeningConfiguration : IEntityTypeConfiguration<ResultLinkOpening>
{
    public void Configure(EntityTypeBuilder<ResultLinkOpening> builder)
    {
        builder.ToTable("result_link_openings", Schemas.Organization);
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.HasIndex(row => new { row.TenantId, row.LinkId, row.OpenedAt });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ResultLink>().WithMany().HasForeignKey(row => new { row.TenantId, row.LinkId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class HoldRuleConfiguration : IEntityTypeConfiguration<HoldRule>
{
    public void Configure(EntityTypeBuilder<HoldRule> builder)
    {
        builder.ToTable("hold_rules", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.ProcedureId });
        builder.Property(row => row.Trigger).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.IsolationTitle).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Procedure>().WithMany().HasForeignKey(row => new { row.TenantId, row.ProcedureId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class QualityHoldConfiguration : IEntityTypeConfiguration<QualityHold>
{
    public void Configure(EntityTypeBuilder<QualityHold> builder)
    {
        builder.ToTable("quality_holds", Schemas.Organization);
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Product).HasMaxLength(ProcedureLimits.LongestTextAnswer);
        builder.Property(row => row.Batch).HasMaxLength(ProcedureLimits.LongestTextAnswer);
        builder.HasIndex(row => new { row.TenantId, row.InspectionId }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.OpenedAt });
        builder.HasIndex(row => new { row.TenantId, row.IsolationWorkOrderId }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Inspection>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.InspectionId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.IsolationWorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class QualityHoldIsolationConfiguration : IEntityTypeConfiguration<QualityHoldIsolation>
{
    public void Configure(EntityTypeBuilder<QualityHoldIsolation> builder)
    {
        builder.ToTable("quality_hold_isolations", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.HoldId });
        builder.Property(row => row.Place).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Note).HasMaxLength(Lengths.Reason);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<QualityHold>().WithMany().HasForeignKey(row => new { row.TenantId, row.HoldId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class QualityHoldDecisionConfiguration : IEntityTypeConfiguration<QualityHoldDecision>
{
    public void Configure(EntityTypeBuilder<QualityHoldDecision> builder)
    {
        builder.ToTable("quality_hold_decisions", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.HoldId });
        builder.Property(row => row.Outcome).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Reason).HasMaxLength(Lengths.Reason);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<QualityHold>().WithMany().HasForeignKey(row => new { row.TenantId, row.HoldId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
