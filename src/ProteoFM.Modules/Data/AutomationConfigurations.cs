using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Automation;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Data;

internal sealed class StatusNameConfiguration : IEntityTypeConfiguration<StatusName>
{
    private const int LanguageLength = 2;

    public void Configure(EntityTypeBuilder<StatusName> builder)
    {
        builder.ToTable("status_names", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.Status, row.Language });
        builder.Property(row => row.Status).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Language).HasMaxLength(LanguageLength);
        builder.Property(row => row.Name).HasMaxLength(StatusNameService.LongestName);
        builder.HasIndex(row => new { row.TenantId, row.Language, row.Name }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AutomationRuleConfiguration : IEntityTypeConfiguration<AutomationRule>
{
    public void Configure(EntityTypeBuilder<AutomationRule> builder)
    {
        builder.ToTable("automation_rules", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_automation_rules_active", "published_number > 0 OR (published_number = 0 AND NOT is_active)"));
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Definition).HasColumnType("jsonb");
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.Name }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AutomationVersionConfiguration : IEntityTypeConfiguration<AutomationVersion>
{
    public void Configure(EntityTypeBuilder<AutomationVersion> builder)
    {
        builder.ToTable("automation_versions", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_automation_versions_number", "number > 0"));
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Trigger).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Definition).HasColumnType("jsonb");
        builder.HasIndex(row => new { row.TenantId, row.RuleId, row.Number }).IsUnique();
        builder.HasOne<AutomationRule>().WithMany().HasForeignKey(row => new { row.TenantId, row.RuleId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RuleRunConfiguration : IEntityTypeConfiguration<RuleRun>
{
    public void Configure(EntityTypeBuilder<RuleRun> builder)
    {
        builder.ToTable("rule_runs", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_rule_runs_refused", "(outcome = 'Refused') = (code IS NOT NULL)"));
        builder.Property(row => row.Outcome).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Code).HasMaxLength(Lengths.Code);

        // One event and one version of a rule run once.
        builder.HasIndex(row => new { row.TenantId, row.VersionId, row.EventId }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.VersionId, row.CreatedAt });
        builder.HasOne<AutomationVersion>().WithMany().HasForeignKey(row => new { row.TenantId, row.VersionId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.MadeWorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
