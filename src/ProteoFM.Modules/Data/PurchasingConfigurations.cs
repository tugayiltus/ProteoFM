using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Purchasing;
using ProteoFM.Modules.Vendors;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Data;

internal static class PurchasingKeys
{
    internal const int MoneyDigits = 16;
    private const int PercentDigits = 5;

    public static void IsMoney(this PropertyBuilder<decimal> property) =>
        property.HasPrecision(MoneyDigits, PurchaseMoney.Places);

    public static void IsMoney(this PropertyBuilder<decimal?> property) =>
        property.HasPrecision(MoneyDigits, PurchaseMoney.Places);

    /// <summary>A price of one pack can be finer than a cent.</summary>
    public static void IsPrice(this PropertyBuilder<decimal> property) =>
        property.HasPrecision(MoneyDigits, StockRules.CostPlaces);

    public static void IsPercent(this PropertyBuilder<decimal> property) =>
        property.HasPrecision(PercentDigits, PurchaseMoney.Places);

    public static void BelongsToTenant<T>(this EntityTypeBuilder<T> builder)
        where T : class, ITenantOwned =>
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);

    public static void BelongsToFacility<T>(this EntityTypeBuilder<T> builder, Expression<Func<T, object?>> key)
        where T : class, ITenantOwned
    {
        builder.BelongsToTenant();
        builder.HasOne<Facility>().WithMany().HasForeignKey(key)
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }

    public static void BelongsToPart<T>(this EntityTypeBuilder<T> builder, Expression<Func<T, object?>> key)
        where T : class =>
        builder.HasOne<Part>().WithMany().HasForeignKey(key)
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
}

internal sealed class PurchaseQueueConfiguration : IEntityTypeConfiguration<PurchaseQueueRecord>
{
    public void Configure(EntityTypeBuilder<PurchaseQueueRecord> builder)
    {
        builder.ToTable("purchase_queues", Schemas.Organization);
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.Id });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.Name }).IsUnique();
        builder.BelongsToFacility(row => new { row.TenantId, row.FacilityId });
    }
}

internal sealed class PurchaseQueueCategoryConfiguration : IEntityTypeConfiguration<PurchaseQueueCategory>
{
    public void Configure(EntityTypeBuilder<PurchaseQueueCategory> builder)
    {
        builder.ToTable("purchase_queue_categories", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.FacilityId, row.CategoryId });
        builder.BelongsToFacility(row => new { row.TenantId, row.FacilityId });
        builder.HasOne<PurchaseQueueRecord>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.QueueId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<RequestCategory>().WithMany().HasForeignKey(row => new { row.TenantId, row.CategoryId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PurchaseQueueMemberConfiguration : IEntityTypeConfiguration<PurchaseQueueMember>
{
    public void Configure(EntityTypeBuilder<PurchaseQueueMember> builder)
    {
        builder.ToTable("purchase_queue_members", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.QueueId, row.MembershipId });
        builder.BelongsToTenant();
        builder.HasOne<PurchaseQueueRecord>().WithMany().HasForeignKey(row => new { row.TenantId, row.QueueId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Membership>().WithMany().HasForeignKey(row => new { row.TenantId, row.MembershipId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PurchaseRequestConfiguration : IEntityTypeConfiguration<PurchaseRequest>
{
    public void Configure(EntityTypeBuilder<PurchaseRequest> builder)
    {
        builder.ToTable("purchase_requests", Schemas.Organization, table =>
        {
            table.HasCheckConstraint("ck_purchase_requests_quantity", "quantity > 0");
            table.HasCheckConstraint(
                "ck_purchase_requests_state",
                "(state = 'Ordered') = (order_id IS NOT NULL) AND (state = 'Cancelled') = (cancel_reason IS NOT NULL)");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.PartId, row.Id });
        builder.Property(row => row.Quantity).IsQuantity();
        builder.Property(row => row.Note).HasMaxLength(Lengths.Comment);
        builder.Property(row => row.CancelReason).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.State).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.WorkOrderId, row.PartId }).HasFilter("work_order_id IS NOT NULL");
        builder.HasIndex(row => new { row.TenantId, row.StockProposalId }).IsUnique()
            .HasFilter("stock_proposal_id IS NOT NULL");
        builder.HasIndex(row => new { row.TenantId, row.CreatedAt });
        builder.BelongsToFacility(row => new { row.TenantId, row.FacilityId });
        builder.BelongsToPart(row => new { row.TenantId, row.PartId });
        builder.HasOne<PurchaseQueueRecord>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.QueueId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Warehouse>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.WarehouseId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockProposal>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.StockProposalId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Vendor>().WithMany().HasForeignKey(row => new { row.TenantId, row.VendorId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PurchaseOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.OrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CatalogVersionConfiguration : IEntityTypeConfiguration<CatalogVersion>
{
    public void Configure(EntityTypeBuilder<CatalogVersion> builder)
    {
        builder.ToTable("supplier_catalog_versions", Schemas.Organization);
        builder.HasAlternateKey(row => new { row.TenantId, row.VendorId, row.Id });
        builder.HasIndex(row => new { row.TenantId, row.VendorId, row.Number }).IsUnique();
        builder.BelongsToVendor(row => new { row.TenantId, row.VendorId });
    }
}

internal sealed class SupplierOfferConfiguration : IEntityTypeConfiguration<SupplierOffer>
{
    public void Configure(EntityTypeBuilder<SupplierOffer> builder)
    {
        builder.ToTable("supplier_offers", Schemas.Organization, table =>
            table.HasCheckConstraint("ck_supplier_offers_days", "valid_from <= valid_until"));
        builder.HasAlternateKey(row => new { row.TenantId, row.VendorId, row.Id });
        builder.Property(row => row.Reference).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Currency).HasMaxLength(StockRules.CurrencyLength);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.BelongsToVendor(row => new { row.TenantId, row.VendorId });
        builder.HasOne<CatalogVersion>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.VendorId, row.CatalogVersionId })
            .HasPrincipalKey(row => new { row.TenantId, row.VendorId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class QuoteLineConfiguration : IEntityTypeConfiguration<QuoteLine>
{
    public void Configure(EntityTypeBuilder<QuoteLine> builder)
    {
        builder.ToTable("quote_lines", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_quote_lines_price",
            "pack_size > 0 AND pack_price >= 0 AND carriage >= 0 AND discount_percent BETWEEN 0 AND 100 "
            + "AND tax_percent BETWEEN 0 AND 100 AND delivery_days >= 0"));
        builder.HasAlternateKey(row => new { row.TenantId, row.PartId, row.Id });
        builder.Property(row => row.VendorCode).HasMaxLength(Lengths.Name);
        builder.Property(row => row.PackSize).IsQuantity();
        builder.Property(row => row.PackPrice).IsPrice();
        builder.Property(row => row.DiscountPercent).IsPercent();
        builder.Property(row => row.TaxPercent).IsPercent();
        builder.Property(row => row.Carriage).IsMoney();
        builder.HasIndex(row => new { row.TenantId, row.OfferId, row.VendorCode }).IsUnique();
        builder.BelongsToTenant();
        builder.BelongsToPart(row => new { row.TenantId, row.PartId });
        builder.HasOne<SupplierOffer>().WithMany().HasForeignKey(row => new { row.TenantId, row.VendorId, row.OfferId })
            .HasPrincipalKey(row => new { row.TenantId, row.VendorId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PurchaseOrderConfiguration : IEntityTypeConfiguration<PurchaseOrder>
{
    public void Configure(EntityTypeBuilder<PurchaseOrder> builder)
    {
        builder.ToTable("purchase_orders", Schemas.Organization, table =>
        {
            table.HasCheckConstraint(
                "ck_purchase_orders_closed",
                "(state = 'Closed') = (closed_at IS NOT NULL) AND (closed_at IS NULL) = (close_reason IS NULL)");
            table.HasCheckConstraint(
                "ck_purchase_orders_sent",
                "(sent_version IS NULL) = (sent_at IS NULL) AND sent_version <= current_version AND (sent_version IS NOT NULL "
                + "OR state NOT IN ('Sent', 'Accepted', 'Declined', 'PartlyReceived', 'Received'))");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.Id });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.HasAlternateKey(row => new { row.TenantId, row.VendorId, row.Id });
        builder.Property(row => row.State).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.CloseReason).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.Year, row.Sequence }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.WarehouseId, row.State });
        builder.BelongsToVendor(row => new { row.TenantId, row.VendorId });
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Warehouse>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.WarehouseId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PurchaseQueueRecord>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.QueueId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PurchaseOrderCounterConfiguration : IEntityTypeConfiguration<PurchaseOrderCounter>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderCounter> builder)
    {
        builder.ToTable("purchase_order_counters", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.Year });
        builder.BelongsToTenant();
    }
}

internal sealed class PurchaseOrderVersionConfiguration : IEntityTypeConfiguration<PurchaseOrderVersion>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderVersion> builder)
    {
        builder.ToTable("purchase_order_versions", Schemas.Organization, table =>
        {
            table.HasCheckConstraint(
                "ck_purchase_order_versions_decision",
                "(submitted_at IS NULL) = (submitted_by IS NULL) AND (decision IS NULL) = (decided_at IS NULL) "
                + "AND (decision IS NULL) = (decided_by IS NULL) AND (decision IS NULL OR submitted_at IS NOT NULL) "
                + "AND (decision IS DISTINCT FROM 'Rejected' OR decision_reason IS NOT NULL)");
            table.HasCheckConstraint(
                "ck_purchase_order_versions_own", "decided_by <> submitted_by AND decided_by <> created_by");
            table.HasCheckConstraint("ck_purchase_order_versions_totals", "gross_total = net_total + tax_total");
        });
        builder.HasKey(row => new { row.TenantId, row.OrderId, row.Number });
        builder.Property(row => row.Currency).HasMaxLength(StockRules.CurrencyLength);
        builder.Property(row => row.DeliveryAddress).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.InvoiceAddress).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Note).HasMaxLength(Lengths.Comment);
        builder.Property(row => row.NetTotal).IsMoney();
        builder.Property(row => row.TaxTotal).IsMoney();
        builder.Property(row => row.GrossTotal).IsMoney();
        builder.Property(row => row.Decision).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.DecisionReason).HasMaxLength(Lengths.Reason);
        builder.BelongsToTenant();
        builder.HasOne<PurchaseOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.OrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PurchaseOrderLineConfiguration : IEntityTypeConfiguration<PurchaseOrderLine>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderLine> builder)
    {
        builder.ToTable("purchase_order_lines", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_purchase_order_lines_price",
            "quantity > 0 AND pack_size > 0 AND pack_price >= 0 AND carriage >= 0 AND discount_percent BETWEEN 0 AND 100 "
            + "AND tax_percent BETWEEN 0 AND 100 AND delivery_days >= 0 AND mod(quantity, pack_size) = 0 "
            + "AND gross = net + tax"));
        builder.HasAlternateKey(row => new { row.TenantId, row.OrderId, row.VersionNumber, row.PartId, row.Id });
        builder.Property(row => row.Sku).HasMaxLength(Lengths.Code);
        builder.Property(row => row.PartName).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Unit).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.VendorCode).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Quantity).IsQuantity();
        builder.Property(row => row.PackSize).IsQuantity();
        builder.Property(row => row.PackPrice).IsPrice();
        builder.Property(row => row.DiscountPercent).IsPercent();
        builder.Property(row => row.TaxPercent).IsPercent();
        builder.Property(row => row.Carriage).IsMoney();
        builder.Property(row => row.Net).IsMoney();
        builder.Property(row => row.Tax).IsMoney();
        builder.Property(row => row.Gross).IsMoney();
        builder.HasIndex(row => new { row.TenantId, row.OrderId, row.VersionNumber, row.Position }).IsUnique();
        builder.BelongsToTenant();
        builder.BelongsToPart(row => new { row.TenantId, row.PartId });
        builder.HasOne<PurchaseOrderVersion>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.OrderId, row.VersionNumber })
            .HasPrincipalKey(row => new { row.TenantId, row.OrderId, row.Number }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PurchaseRequest>().WithMany().HasForeignKey(row => new { row.TenantId, row.PartId, row.RequestId })
            .HasPrincipalKey(row => new { row.TenantId, row.PartId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<QuoteLine>().WithMany().HasForeignKey(row => new { row.TenantId, row.PartId, row.QuoteLineId })
            .HasPrincipalKey(row => new { row.TenantId, row.PartId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PurchaseOrderUpdateConfiguration : IEntityTypeConfiguration<PurchaseOrderUpdate>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderUpdate> builder)
    {
        builder.ToTable("purchase_order_updates", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_purchase_order_updates_reason", "kind <> 'Declined' OR text IS NOT NULL"));
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Source).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Text).HasMaxLength(Lengths.Reason);
        builder.HasIndex(row => new { row.TenantId, row.OrderId, row.RecordedAt });
        builder.BelongsToTenant();
        builder.HasOne<PurchaseOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.VendorId, row.OrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.VendorId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PurchaseOrderVersion>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.OrderId, row.VersionNumber })
            .HasPrincipalKey(row => new { row.TenantId, row.OrderId, row.Number }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PurchaseReceiptConfiguration : IEntityTypeConfiguration<PurchaseReceipt>
{
    public void Configure(EntityTypeBuilder<PurchaseReceipt> builder)
    {
        builder.ToTable("purchase_receipts", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_purchase_receipts_source",
            "(kind = 'Receipt') = (source_id IS NULL) AND (kind = 'Receipt' OR reason IS NOT NULL)"));
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.OrderId, row.VersionNumber, row.Id });
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.DeliveryNote).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Reason).HasMaxLength(Lengths.Reason);
        builder.HasIndex(row => new { row.TenantId, row.SourceId }).IsUnique()
            .HasFilter("kind = 'Reversal'").HasDatabaseName("ux_purchase_receipts_reversal");
        builder.BelongsToTenant();
        builder.HasOne<PurchaseOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.OrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PurchaseOrderVersion>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.OrderId, row.VersionNumber })
            .HasPrincipalKey(row => new { row.TenantId, row.OrderId, row.Number }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PurchaseReceipt>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.OrderId, row.VersionNumber, row.SourceId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.OrderId, row.VersionNumber, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PurchaseReceiptLineConfiguration : IEntityTypeConfiguration<PurchaseReceiptLine>
{
    public void Configure(EntityTypeBuilder<PurchaseReceiptLine> builder)
    {
        builder.ToTable("purchase_receipt_lines", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_purchase_receipt_lines_direction", "quantity <> 0 AND (quantity > 0) = (source_line_id IS NULL)"));
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.OrderLineId, row.Id });
        builder.Property(row => row.Quantity).IsQuantity();
        builder.HasIndex(row => new { row.TenantId, row.MovementId }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.OrderLineId });
        builder.BelongsToTenant();
        builder.HasOne<PurchaseReceipt>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.OrderId, row.VersionNumber, row.ReceiptId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.OrderId, row.VersionNumber, row.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PurchaseOrderLine>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.OrderId, row.VersionNumber, row.PartId, row.OrderLineId })
            .HasPrincipalKey(row => new { row.TenantId, row.OrderId, row.VersionNumber, row.PartId, row.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockMovement>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.PartId, row.MovementId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.PartId, row.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PurchaseReceiptLine>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.OrderLineId, row.SourceLineId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.OrderLineId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}
