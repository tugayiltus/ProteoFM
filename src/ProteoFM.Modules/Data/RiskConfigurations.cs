using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Reliability;
using ProteoFM.Modules.Telemetry;

namespace ProteoFM.Modules.Data;

internal sealed class AssetRiskConfiguration : IEntityTypeConfiguration<AssetRisk>
{
    public void Configure(EntityTypeBuilder<AssetRisk> builder)
    {
        // A stored observation always had enough data for a result.
        builder.ToTable("asset_risks", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_asset_risks_confidence", "confidence <> 'Insufficient'"));
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Method).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Confidence).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Reason).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Action).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Factors).IsJsonList();
        builder.Property(row => row.Sources).IsJsonList();
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.AssetId, row.Kind }).IsUnique().HasFilter("ended_at IS NULL");
        builder.HasIndex(row => new { row.TenantId, row.ObservedAt });
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AssetRiskCheckConfiguration : IEntityTypeConfiguration<AssetRiskCheck>
{
    public void Configure(EntityTypeBuilder<AssetRiskCheck> builder)
    {
        builder.ToTable("asset_risk_checks", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.AssetId });
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class IntervalProposalConfiguration : IEntityTypeConfiguration<IntervalProposal>
{
    public void Configure(EntityTypeBuilder<IntervalProposal> builder)
    {
        builder.ToTable("interval_proposals", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_interval_proposals_confidence", "confidence <> 'Insufficient'");
            table.HasCheckConstraint(
                "ck_interval_proposals_decision",
                "(state = 'Open') = (decided_at IS NULL) AND (state = 'Open') = (decision_reason IS NULL)");
        });
        builder.Property(row => row.Method).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Confidence).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Reason).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.PresentUnit).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.ProposedUnit).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.State).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.DecisionReason).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.PlanId }).IsUnique().HasFilter("state = 'Open'");
        builder.HasIndex(row => new { row.TenantId, row.CreatedAt });
        builder.HasOne<MaintenancePlan>().WithMany().HasForeignKey(row => new { row.TenantId, row.PlanId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ConditionPilotConfiguration : IEntityTypeConfiguration<ConditionPilot>
{
    public void Configure(EntityTypeBuilder<ConditionPilot> builder)
    {
        builder.ToTable("condition_pilots", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_condition_pilots_period", "from_day <= to_day");
            table.HasCheckConstraint("ck_condition_pilots_input_hash", "octet_length(input_hash) = 32");
        });
        builder.Property(row => row.Method).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Unit).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Inputs).IsJson();
        builder.Property(row => row.Result).IsJson();

        // The same run again would only say the same. The hash covers the work too, so a person who is refused may see the
        // run that is there.
        builder.HasIndex(row => new
        {
            row.TenantId,
            row.ChannelId,
            row.FromDay,
            row.ToDay,
            row.MethodVersion,
            row.InputHash,
        }).IsUnique().HasDatabaseName("ix_condition_pilots_run");
        builder.HasOne<Channel>().WithMany().HasForeignKey(row => new { row.TenantId, row.ChannelId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class FailureAnalysisConfiguration : IEntityTypeConfiguration<FailureAnalysis>
{
    public void Configure(EntityTypeBuilder<FailureAnalysis> builder)
    {
        builder.ToTable("failure_analyses", Schemas.Organization, table =>
        {
            table.HasCheckConstraint(
                "ck_failure_analyses_target", "(asset_id IS NULL) <> (category_id IS NULL)");
            table.HasCheckConstraint(
                "ck_failure_analyses_ratings",
                "severity BETWEEN 1 AND 10 AND occurrence BETWEEN 1 AND 10 AND detection BETWEEN 1 AND 10");
        });
        builder.Property(row => row.Effect).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Cause).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Control).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.AssetId });
        builder.HasIndex(row => new { row.TenantId, row.CategoryId });
        builder.HasIndex(row => new { row.TenantId, row.FailureModeId });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AssetCategory>().WithMany().HasForeignKey(row => new { row.TenantId, row.CategoryId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FailureMode>().WithMany().HasForeignKey(row => new { row.TenantId, row.FailureModeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class FailureAnalysisChangeConfiguration : IEntityTypeConfiguration<FailureAnalysisChange>
{
    public void Configure(EntityTypeBuilder<FailureAnalysisChange> builder)
    {
        builder.ToTable("failure_analysis_changes", Schemas.Organization);
        builder.Property(row => row.Effect).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Cause).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Control).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Reason).HasMaxLength(Lengths.Reason);
        builder.HasIndex(row => new { row.TenantId, row.AnalysisId, row.ChangedAt });
        builder.HasOne<FailureAnalysis>().WithMany().HasForeignKey(row => new { row.TenantId, row.AnalysisId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProductionRecordConfiguration : IEntityTypeConfiguration<ProductionRecord>
{
    public void Configure(EntityTypeBuilder<ProductionRecord> builder)
    {
        builder.ToTable("production_records", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_production_records_time", "ended_at > started_at");
            table.HasCheckConstraint(
                "ck_production_records_amounts",
                "produced >= 0 AND good >= 0 AND good <= produced AND ideal_per_hour > 0 AND planned_minutes > 0");
        });
        builder.Property(row => row.Produced).HasPrecision(18, 4);
        builder.Property(row => row.Good).HasPrecision(18, 4);
        builder.Property(row => row.IdealPerHour).HasPrecision(18, 4);
        builder.Property(row => row.Unit).HasMaxLength(Lengths.Code);
        builder.Property(row => row.WithdrawalReason).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.AssetId, row.StartedAt });
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
