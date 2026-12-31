using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Manuals;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.Modules.Data;

internal sealed class ManualConfiguration : IEntityTypeConfiguration<Manual>
{
    public void Configure(EntityTypeBuilder<Manual> builder)
    {
        builder.ToTable("manuals", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_manuals_end", "(ends_on IS NULL OR ends_on >= starts_on)");
            table.HasCheckConstraint(
                "ck_manuals_withdrawal",
                "(withdrawn_at IS NULL) = (withdrawal_reason IS NULL) AND (withdrawn_at IS NULL OR ends_on IS NOT NULL)");
            table.HasCheckConstraint("ck_manuals_replacement", "(replaced_by_id IS NULL OR ends_on IS NOT NULL)");
            table.HasCheckConstraint("ck_manuals_pages", "(page_count IS NULL OR page_count > 0)");
        });
        builder.HasKey(row => row.Id);
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Title).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Manufacturer).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Model).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Edition).HasMaxLength(Lengths.Name);
        builder.Property(row => row.WithdrawalReason).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.Manufacturer, row.Model });

        // An edition with a wrong file is withdrawn and entered again.
        builder.HasIndex(row => new { row.TenantId, row.SeriesId, row.Edition }).IsUnique()
            .HasFilter("withdrawn_at IS NULL");
        builder.HasIndex(row => new { row.TenantId, row.FileId }).IsUnique().HasFilter("file_id IS NOT NULL");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(row => new { row.TenantId, row.FileId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Manual>().WithMany().HasForeignKey(row => new { row.TenantId, row.SeriesId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Manual>().WithMany().HasForeignKey(row => new { row.TenantId, row.ReplacedById })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ManualSuggestionConfiguration : IEntityTypeConfiguration<ManualSuggestion>
{
    public void Configure(EntityTypeBuilder<ManualSuggestion> builder)
    {
        builder.ToTable("manual_suggestions", Schemas.Organization, table =>
        {
            table.HasCheckConstraint(
                "ck_manual_suggestions_steps", "(jsonb_typeof(steps) = 'array' AND (state = 'Done' OR steps = '[]'::jsonb))");
            table.HasCheckConstraint(
                "ck_manual_suggestions_copy",
                "((procedure_id IS NULL) = (copied_at IS NULL) AND (procedure_id IS NULL OR state = 'Done'))");
        });
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Language).HasMaxLength(Lengths.Locale);
        builder.Property(row => row.State).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Steps).IsJsonList();
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Manual>().WithMany().HasForeignKey(row => new { row.TenantId, row.ManualId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Procedure>().WithMany().HasForeignKey(row => new { row.TenantId, row.ProcedureId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProcedureSourceConfiguration : IEntityTypeConfiguration<ProcedureSource>
{
    public void Configure(EntityTypeBuilder<ProcedureSource> builder)
    {
        builder.ToTable("procedure_sources", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_procedure_sources_page", "(page > 0 AND quote <> '')");
            table.HasCheckConstraint(
                "ck_procedure_sources_review", "((reviewed_at IS NULL) = (reviewed_by IS NULL))");
        });
        builder.HasKey(row => new { row.TenantId, row.ProcedureId, row.FieldId });
        builder.Property(row => row.Quote).HasMaxLength(ManualStepReading.LongestQuote);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Procedure>().WithMany().HasForeignKey(row => new { row.TenantId, row.ProcedureId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Manual>().WithMany().HasForeignKey(row => new { row.TenantId, row.ManualId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
