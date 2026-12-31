using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Costs;
using ProteoFM.Modules.Integrations;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Purchasing;

namespace ProteoFM.Modules.Data;

internal sealed class ConnectorConfiguration : IEntityTypeConfiguration<Connector>
{
    public void Configure(EntityTypeBuilder<Connector> builder)
    {
        builder.ToTable("connectors", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_connectors_scopes", "cardinality(scopes) > 0");
            table.HasCheckConstraint("ck_connectors_sites", "cardinality(facility_ids) > 0");
            table.HasCheckConstraint("ck_connectors_source", "source_system ~ '^[a-z0-9]+(-[a-z0-9]+)*$'");
            table.HasCheckConstraint("ck_connectors_end", "valid_until > created_at");
            table.HasCheckConstraint(
                "ck_connectors_webhook",
                "(webhook_address IS NULL) = (webhook_secret IS NULL) "
                + "AND (webhook_address IS NULL) = (cardinality(webhook_events) = 0) "
                + "AND (webhook_address IS NULL OR revoked_at IS NULL)");
        });
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.SourceSystem).HasMaxLength(Lengths.Code);
        builder.Property(row => row.KeyHash).HasMaxLength(Lengths.Hash);
        builder.Property(row => row.WebhookAddress).HasMaxLength(Lengths.Authority);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.HasIndex(row => row.KeyHash).IsUnique();

        // One open connection for each system. A closed one makes room for the next.
        builder.HasIndex(row => new { row.TenantId, row.SourceSystem }).IsUnique().HasFilter("revoked_at IS NULL");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class InboxEventConfiguration : IEntityTypeConfiguration<InboxEvent>
{
    public void Configure(EntityTypeBuilder<InboxEvent> builder)
    {
        builder.ToTable("inbox_events", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_inbox_events_version", "external_version > 0");
            table.HasCheckConstraint("ck_inbox_events_applied", "(state = 'Applied') = (applied_at IS NOT NULL)");
            table.HasCheckConstraint(
                "ck_inbox_events_order", "(purchase_order_id IS NULL) = (purchase_order_version IS NULL)");
        });
        builder.Property(row => row.SourceSystem).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.State).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.ExternalKey).HasMaxLength(Lengths.Key);
        builder.Property(row => row.Payload).HasColumnType("jsonb");
        builder.Property(row => row.ContentHash).HasMaxLength(Lengths.Hash);
        builder.Property(row => row.LastError).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Version).IsConcurrencyToken();

        // The entry is there once, whatever connection of the system brings it.
        builder.HasIndex(row => new { row.TenantId, row.SourceSystem, row.Kind, row.ExternalKey, row.ExternalVersion })
            .IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.State, row.ReceivedAt });
        builder.HasOne<Connector>().WithMany().HasForeignKey(row => new { row.TenantId, row.ConnectorId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PurchaseOrder>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.PurchaseOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class DeliveryConfiguration : IEntityTypeConfiguration<Delivery>
{
    public void Configure(EntityTypeBuilder<Delivery> builder)
    {
        builder.ToTable("deliveries", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_deliveries_sent", "(state = 'Sent') = (sent_at IS NOT NULL)");
            table.HasCheckConstraint("ck_deliveries_next", "next_try_at IS NULL OR state = 'Failed'");
        });
        builder.Property(row => row.EventType).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.State).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.LastError).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Answer).HasMaxLength(Delivery.MostAnswer);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.CreatedAt });
        builder.HasIndex(row => row.NextTryAt).HasFilter("next_try_at IS NOT NULL");
        builder.HasOne<Connector>().WithMany().HasForeignKey(row => new { row.TenantId, row.ConnectorId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class QuickPartConfiguration : IEntityTypeConfiguration<QuickPart>
{
    public void Configure(EntityTypeBuilder<QuickPart> builder)
    {
        builder.ToTable("quick_parts", Schemas.Organization, table =>
        {
            table.HasCheckConstraint(
                "ck_quick_parts_stock", "(stock_quantity IS NULL) = (stock_at IS NULL) AND stock_quantity >= 0");
        });
        builder.Property(row => row.SourceSystem).HasMaxLength(Lengths.Code);
        builder.Property(row => row.OutsideCode).HasMaxLength(Lengths.Name);
        builder.Property(row => row.MakerCode).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Variant).HasMaxLength(Lengths.Name);
        builder.Property(row => row.StockQuantity).IsQuantity();

        // At one store a code of a supplier means one part, and a part has one code.
        builder.HasIndex(row => new { row.TenantId, row.SourceSystem, row.WarehouseId, row.VendorId, row.OutsideCode })
            .IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.SourceSystem, row.WarehouseId, row.VendorId, row.PartId }).IsUnique();
        builder.BelongsToVendor(row => new { row.TenantId, row.VendorId });
        builder.BelongsToPart(row => new { row.TenantId, row.PartId });
        builder.HasOne<Warehouse>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.WarehouseId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<QuoteLine>().WithMany().HasForeignKey(row => new { row.TenantId, row.PartId, row.QuoteLineId })
            .HasPrincipalKey(row => new { row.TenantId, row.PartId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SkuReviewConfiguration : IEntityTypeConfiguration<SkuReview>
{
    public void Configure(EntityTypeBuilder<SkuReview> builder)
    {
        builder.ToTable("sku_reviews", Schemas.Organization, table =>
            table.HasCheckConstraint("ck_sku_reviews_mapped", "state <> 'Mapped' OR part_id IS NOT NULL"));
        builder.Property(row => row.SourceSystem).HasMaxLength(Lengths.Code);
        builder.Property(row => row.OutsideCode).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Sku).HasMaxLength(Lengths.Code);
        builder.Property(row => row.ConfirmedSku).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Reason).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.State).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.SourceSystem, row.VendorId, row.OutsideCode }).IsUnique()
            .AreNullsDistinct(false);
        builder.HasIndex(row => new { row.TenantId, row.State, row.SeenAt });
        builder.BelongsToVendor(row => new { row.TenantId, row.VendorId });
        builder.BelongsToPart(row => new { row.TenantId, row.PartId });
    }
}

internal sealed class DatasetSnapshotConfiguration : IEntityTypeConfiguration<DatasetSnapshot>
{
    public void Configure(EntityTypeBuilder<DatasetSnapshot> builder)
    {
        builder.ToTable("dataset_snapshots", Schemas.Organization);
        builder.Property(row => row.DatasetId).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Content).HasColumnType("jsonb");
        builder.HasIndex(row => new { row.TenantId, row.ConnectorId, row.DatasetId, row.CreatedAt });
        builder.HasIndex(row => row.ExpiresAt);
        builder.BelongsToTenant();
        builder.HasOne<Connector>().WithMany().HasForeignKey(row => new { row.TenantId, row.ConnectorId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class LedgerLineConfiguration : IEntityTypeConfiguration<LedgerLine>
{
    public void Configure(EntityTypeBuilder<LedgerLine> builder)
    {
        builder.ToTable("ledger_lines", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_ledger_lines_accepted", "(state = 'Accepted') = (acceptance_number IS NOT NULL)");
            table.HasCheckConstraint("ck_ledger_lines_problem", "(state IN ('Refused', 'Failed')) = (problem IS NOT NULL)");
            table.HasCheckConstraint("ck_ledger_lines_next", "next_try_at IS NULL OR state = 'Failed'");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.Id });
        builder.Property(row => row.Quantity).IsQuantity();
        builder.Property(row => row.Unit).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.CostCentre).HasMaxLength(Lengths.Code);
        builder.Property(row => row.State).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Problem).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.AcceptanceNumber).HasMaxLength(Lengths.Key);
        builder.Property(row => row.Version).IsConcurrencyToken();

        // One cost goes into a ledger once, whatever connection takes it.
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.CostEntryId }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.CorrectsId }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.CreatedAt });
        builder.HasIndex(row => row.NextTryAt).HasFilter("next_try_at IS NOT NULL");
        builder.BelongsToFacility(row => new { row.TenantId, row.FacilityId });
        builder.HasOne<Connector>().WithMany().HasForeignKey(row => new { row.TenantId, row.ConnectorId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CostEntry>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.CostEntryId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<LedgerLine>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.CorrectsId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
