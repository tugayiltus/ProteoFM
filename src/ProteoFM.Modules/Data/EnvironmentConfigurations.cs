using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.EnvironmentDuties;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.Modules.Data;

internal sealed class EnvironmentObligationConfiguration : IEntityTypeConfiguration<EnvironmentObligation>
{
    public void Configure(EntityTypeBuilder<EnvironmentObligation> builder)
    {
        builder.ToTable("environment_obligations", Schemas.Organization, table =>
        {
            table.HasCheckConstraint(
                "ck_environment_obligations_owner", "num_nonnulls(responsible_id, team_id) = 1");
            table.HasCheckConstraint("ck_environment_obligations_period", "period_every > 0 AND grace_days >= 0");
            table.HasCheckConstraint("ck_environment_obligations_end", "ends_on >= starts_on");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.Id });
        builder.Property(row => row.Medium).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Source).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Unit).HasMaxLength(Lengths.Name);
        builder.Property(row => row.PeriodUnit).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => row.NextLookAt).HasFilter("next_look_at IS NOT NULL");
        builder.HasIndex(row => new { row.TenantId, row.ResponsibleId });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.ResponsibleId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Team>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.TeamId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Procedure>().WithMany().HasForeignKey(row => new { row.TenantId, row.ProcedureId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class EnvironmentThresholdConfiguration : IEntityTypeConfiguration<EnvironmentThreshold>
{
    public void Configure(EntityTypeBuilder<EnvironmentThreshold> builder)
    {
        builder.ToTable("environment_thresholds", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_environment_thresholds_number", "number > 0");
            table.HasCheckConstraint(
                "ck_environment_thresholds_limits", "num_nonnulls(least, most) > 0 AND (least <= most) IS NOT FALSE");

            // The rule of the card, also for somebody who writes past the services.
            table.HasCheckConstraint("ck_environment_thresholds_decider", "decided_by <> written_by");
            table.HasCheckConstraint(
                "ck_environment_thresholds_decision",
                "num_nonnulls(decided_by, decided_at) = CASE state WHEN 'Draft' THEN 0 ELSE 2 END "
                + "AND (state = 'Refused') = (refusal_reason IS NOT NULL)");
        });

        // With the obligation, so that a result never names the limits of another one.
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.ObligationId, row.Id });
        builder.Property(row => row.Basis).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.State).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.RefusalReason).HasMaxLength(Lengths.Reason);
        builder.HasIndex(row => new { row.TenantId, row.ObligationId, row.Number }).IsUnique();
        builder.HasIndex(row => row.ObligationId, "ux_environment_thresholds_draft").IsUnique()
            .HasFilter("state = 'Draft'");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<EnvironmentObligation>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.ObligationId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class EnvironmentPeriodConfiguration : IEntityTypeConfiguration<EnvironmentPeriod>
{
    public void Configure(EntityTypeBuilder<EnvironmentPeriod> builder)
    {
        builder.ToTable("environment_periods", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_environment_periods_days", "first_day <= last_day");

            // A missing value is never "within", and a judged one names the limits that judged it.
            table.HasCheckConstraint(
                "ck_environment_periods_result",
                "num_nonnulls(value, outcome, recorded_at, recorded_by) IN (0, 4) "
                + "AND (threshold_id IS NOT NULL) = (outcome IS NOT NULL AND outcome <> 'Unjudged')");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.Id });
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.ObligationId, row.Id });
        builder.Property(row => row.Outcome).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.HasIndex(row => new { row.TenantId, row.ObligationId, row.FirstDay }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<EnvironmentObligation>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.ObligationId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<EnvironmentThreshold>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.ObligationId, row.ThresholdId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.ObligationId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class EnvironmentBreachConfiguration : IEntityTypeConfiguration<EnvironmentBreach>
{
    public void Configure(EntityTypeBuilder<EnvironmentBreach> builder)
    {
        builder.ToTable("environment_breaches", Schemas.Organization, table =>
            table.HasCheckConstraint(
                "ck_environment_breaches_subject",
                "num_nonnulls(period_id, document_id) = 1 AND (kind = 'RenewalLapsed') = (document_id IS NOT NULL)"));
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);

        // One breach has one case, however often the worker looks and whoever comes first.
        builder.HasIndex(row => new { row.TenantId, row.PeriodId, row.Kind }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.DocumentId }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.FindingId });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<EnvironmentObligation>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.ObligationId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<EnvironmentPeriod>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.ObligationId, row.PeriodId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.ObligationId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<EnvironmentDocument>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.ObligationId, row.DocumentId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.ObligationId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Finding>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.FindingId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class EnvironmentDocumentConfiguration : IEntityTypeConfiguration<EnvironmentDocument>
{
    public void Configure(EntityTypeBuilder<EnvironmentDocument> builder)
    {
        builder.ToTable("environment_documents", Schemas.Organization);
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.ObligationId, row.Id });
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.DocumentNumber).HasMaxLength(Lengths.Name);
        builder.HasIndex(row => new { row.TenantId, row.RenewsId }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.FileId }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<EnvironmentObligation>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.ObligationId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<EnvironmentDocument>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.ObligationId, row.RenewsId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.ObligationId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(row => new { row.TenantId, row.FileId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}
