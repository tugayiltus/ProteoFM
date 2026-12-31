using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Security;

namespace ProteoFM.Modules.Data;

internal sealed class PatrolProgramConfiguration : IEntityTypeConfiguration<PatrolProgram>
{
    public void Configure(EntityTypeBuilder<PatrolProgram> builder)
    {
        builder.ToTable("patrol_programs", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.ProgramId });
        builder.Property(row => row.Shift).HasMaxLength(Lengths.Name);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InspectionProgram>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.ProgramId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PatrolRoundConfiguration : IEntityTypeConfiguration<PatrolRound>
{
    public void Configure(EntityTypeBuilder<PatrolRound> builder)
    {
        builder.ToTable("patrol_rounds", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.RoundId });
        builder.Property(row => row.Shift).HasMaxLength(Lengths.Name);
        builder.HasIndex(row => row.NoticeAt).HasFilter("notice_at IS NOT NULL");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InspectionRound>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.RoundId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PatrolVisitConfiguration : IEntityTypeConfiguration<PatrolVisit>
{
    public void Configure(EntityTypeBuilder<PatrolVisit> builder)
    {
        builder.ToTable("patrol_visits", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.CheckpointId });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InspectionRoundCheckpoint>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.CheckpointId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PatrolMissConfiguration : IEntityTypeConfiguration<PatrolMiss>
{
    public void Configure(EntityTypeBuilder<PatrolMiss> builder)
    {
        builder.ToTable("patrol_misses", Schemas.Organization);

        // The key is what keeps a point from being raised twice.
        builder.HasKey(row => new { row.TenantId, row.CheckpointId });
        builder.Property(row => row.Reason).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InspectionRoundCheckpoint>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.CheckpointId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SecurityIncidentConfiguration : IEntityTypeConfiguration<SecurityIncident>
{
    public void Configure(EntityTypeBuilder<SecurityIncident> builder)
    {
        builder.ToTable("security_incidents", Schemas.Organization, table =>
        {
            table.HasCheckConstraint(
                "ck_security_incidents_state",
                "(state = 'Open') = (resolved_at IS NULL) AND (state = 'Closed') = (closed_at IS NOT NULL)");
            table.HasCheckConstraint(
                "ck_security_incidents_notice", "next_notice_at IS NULL OR first_response_at IS NULL");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.Id });
        builder.Property(row => row.Severity).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.State).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Title).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Description).HasMaxLength(Lengths.Description);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => row.NextNoticeAt).HasFilter("next_notice_at IS NOT NULL");
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.ReportedAt });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.LocationId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SecurityIncidentEntryConfiguration : IEntityTypeConfiguration<SecurityIncidentEntry>
{
    public void Configure(EntityTypeBuilder<SecurityIncidentEntry> builder)
    {
        builder.ToTable("security_incident_entries", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_security_incident_entries_text", "text IS NOT NULL OR kind IN ('Reviewed', 'HandedOver')"));
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Text).HasMaxLength(Lengths.Comment);
        builder.HasIndex(row => new { row.TenantId, row.IncidentId, row.CreatedAt });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SecurityIncident>().WithMany().HasForeignKey(row => new { row.TenantId, row.IncidentId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SecurityIncidentFileConfiguration : IEntityTypeConfiguration<SecurityIncidentFile>
{
    public void Configure(EntityTypeBuilder<SecurityIncidentFile> builder)
    {
        builder.ToTable("security_incident_files", Schemas.Organization);
        builder.HasIndex(row => new { row.TenantId, row.IncidentId });
        builder.HasIndex(row => new { row.TenantId, row.FileId }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SecurityIncident>().WithMany().HasForeignKey(row => new { row.TenantId, row.IncidentId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(row => new { row.TenantId, row.FileId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SecurityIncidentNoticeConfiguration : IEntityTypeConfiguration<SecurityIncidentNotice>
{
    public void Configure(EntityTypeBuilder<SecurityIncidentNotice> builder)
    {
        builder.ToTable("security_incident_notices", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_security_incident_notices_level", "level BETWEEN 1 AND 3 AND recipients >= 0"));

        // The key is what keeps a level from being told twice.
        builder.HasKey(row => new { row.TenantId, row.IncidentId, row.Level });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SecurityIncident>().WithMany().HasForeignKey(row => new { row.TenantId, row.IncidentId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SecurityHandoverConfiguration : IEntityTypeConfiguration<SecurityHandover>
{
    public void Configure(EntityTypeBuilder<SecurityHandover> builder)
    {
        builder.ToTable("security_handovers", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_security_handovers_state",
            "from_user_id <> to_user_id AND (accepted_at IS NULL OR withdrawn_at IS NULL)"));
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.Id });
        builder.Property(row => row.Shift).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Note).HasMaxLength(Lengths.Comment);

        // One handover of a facility waits at a time, so nobody accepts an old one after a new one was offered.
        builder.HasIndex(row => new { row.TenantId, row.FacilityId }).IsUnique()
            .HasFilter("accepted_at IS NULL AND withdrawn_at IS NULL");
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.CreatedAt });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SecurityHandoverIncidentConfiguration : IEntityTypeConfiguration<SecurityHandoverIncident>
{
    public void Configure(EntityTypeBuilder<SecurityHandoverIncident> builder)
    {
        builder.ToTable("security_handover_incidents", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.HandoverId, row.IncidentId });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SecurityHandover>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.HandoverId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SecurityIncident>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.IncidentId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SecurityVisitorConfiguration : IEntityTypeConfiguration<SecurityVisitor>
{
    public void Configure(EntityTypeBuilder<SecurityVisitor> builder)
    {
        builder.ToTable("security_visitors", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_security_visitors_times", "left_at >= arrived_at AND clear_at > arrived_at"));
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.HasIndex(row => row.ClearAt);
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.ArrivedAt });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
