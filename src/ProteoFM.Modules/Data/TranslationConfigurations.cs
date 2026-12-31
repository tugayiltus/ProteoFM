using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Translations;

namespace ProteoFM.Modules.Data;

internal sealed class TranslationSettingsConfiguration : IEntityTypeConfiguration<TranslationSettings>
{
    public void Configure(EntityTypeBuilder<TranslationSettings> builder)
    {
        builder.ToTable("translation_settings", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_translation_settings_address",
            "(address IS NOT NULL OR (NOT is_on AND protected_key IS NULL))"));
        builder.HasKey(row => row.TenantId);
        builder.Property(row => row.SourceLanguage).HasMaxLength(Lengths.Locale);
        builder.Property(row => row.Provider).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Address).HasMaxLength(TranslationSettingsService.LongestAddress);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class TranslationGlossaryConfiguration : IEntityTypeConfiguration<TranslationGlossary>
{
    public void Configure(EntityTypeBuilder<TranslationGlossary> builder)
    {
        builder.ToTable("translation_glossaries", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_translation_glossaries_number", "number > 0"));
        builder.HasKey(row => new { row.TenantId, row.Number });
        builder.Property(row => row.Number).ValueGeneratedNever();
        builder.Property(row => row.Terms).HasColumnType("jsonb");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class TranslationConfiguration : IEntityTypeConfiguration<Translation>
{
    public void Configure(EntityTypeBuilder<Translation> builder)
    {
        builder.ToTable("translations", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_translations_kind", "kind <> 'Notice'");
            table.HasCheckConstraint(
                "ck_translations_state",
                "state <> 'Original' AND (state IN ('Machine', 'Reviewed')) = (texts IS NOT NULL) "
                + "AND (state = 'Failed') = (code IS NOT NULL) "
                + "AND (state = 'Reviewed') = (reviewed_by IS NOT NULL) "
                + "AND (reviewed_by IS NULL) = (reviewed_at IS NULL)");
            table.HasCheckConstraint(
                "ck_translations_hash", $"octet_length(source_hash) = {Lengths.Hash}");
        });
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Language).HasMaxLength(Lengths.Locale);
        builder.Property(row => row.State).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Texts).HasColumnType("jsonb");
        builder.Property(row => row.Code).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Version).IsConcurrencyToken();
        // The key of the cache. The same text is never sent twice at the same moment.
        builder.HasIndex(row => new
        {
            row.TenantId,
            row.Kind,
            row.SourceId,
            row.PartId,
            row.SourceHash,
            row.Language,
            row.GlossaryNumber,
        }).IsUnique().HasDatabaseName("ix_translations_cache_key");
        builder.HasIndex(row => new { row.TenantId, row.State, row.CreatedAt });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
