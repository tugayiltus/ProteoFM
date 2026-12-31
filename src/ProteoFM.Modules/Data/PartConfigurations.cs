using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Data;

internal static class StockColumns
{
    private const int Digits = 14;

    public static void IsQuantity<T>(this PropertyBuilder<T> property) =>
        property.HasPrecision(Digits, StockRules.Places);

    public static void IsCost(this PropertyBuilder<decimal?> property) => property.HasPrecision(Digits, StockRules.CostPlaces);
}

internal sealed class PartConfiguration : IEntityTypeConfiguration<Part>
{
    public void Configure(EntityTypeBuilder<Part> builder)
    {
        builder.ToTable("parts", Schemas.Organization, table =>
        {
            table.HasCheckConstraint(
                "ck_parts_levels",
                "minimum_stock >= 0 AND maximum_stock > 0 AND reorder_point >= 0 AND lead_time_days >= 0 "
                + "AND minimum_stock <= maximum_stock AND reorder_point <= maximum_stock "
                + "AND (reorder_point IS NULL OR maximum_stock IS NOT NULL)");
            table.HasCheckConstraint(
                "ck_parts_cost", "unit_cost >= 0 AND (unit_cost IS NULL) = (currency IS NULL)");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Sku).HasMaxLength(Lengths.Code);
        builder.Property(row => row.NormalizedSku).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Category).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Barcode).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Unit).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Properties).IsJsonList();
        builder.Property(row => row.SupplierCode).HasMaxLength(Lengths.Name);
        builder.Property(row => row.SupplierName).HasMaxLength(Lengths.Name);
        builder.Property(row => row.MinimumStock).IsQuantity();
        builder.Property(row => row.MaximumStock).IsQuantity();
        builder.Property(row => row.ReorderPoint).IsQuantity();
        builder.Property(row => row.UnitCost).IsCost();
        builder.Property(row => row.Currency).HasMaxLength(StockRules.CurrencyLength);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.NormalizedSku }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.Barcode }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PartEquivalentConfiguration : IEntityTypeConfiguration<PartEquivalent>
{
    public void Configure(EntityTypeBuilder<PartEquivalent> builder)
    {
        builder.ToTable("part_equivalents", Schemas.Organization, table =>
            table.HasCheckConstraint("ck_part_equivalents_other", "part_id <> equivalent_id"));
        builder.HasKey(row => new { row.TenantId, row.PartId, row.EquivalentId });
        builder.Property(row => row.Reason).HasMaxLength(Lengths.Reason);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Part>().WithMany().HasForeignKey(row => new { row.TenantId, row.PartId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Part>().WithMany().HasForeignKey(row => new { row.TenantId, row.EquivalentId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PartAssetConfiguration : IEntityTypeConfiguration<PartAsset>
{
    public void Configure(EntityTypeBuilder<PartAsset> builder)
    {
        builder.ToTable("part_assets", Schemas.Organization);
        builder.HasKey(row => new { row.TenantId, row.PartId, row.AssetId });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Part>().WithMany().HasForeignKey(row => new { row.TenantId, row.PartId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.TenantId, row.AssetId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class WarehouseConfiguration : IEntityTypeConfiguration<Warehouse>
{
    public void Configure(EntityTypeBuilder<Warehouse> builder)
    {
        builder.ToTable("warehouses", Schemas.Organization);
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.Id });
        builder.Property(row => row.Code).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.FacilityId, row.Code }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Facility>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class BinConfiguration : IEntityTypeConfiguration<Bin>
{
    public void Configure(EntityTypeBuilder<Bin> builder)
    {
        builder.ToTable("bins", Schemas.Organization);
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.WarehouseId, row.Id });
        builder.Property(row => row.Code).HasMaxLength(Lengths.Code);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.WarehouseId, row.Code }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Warehouse>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.WarehouseId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StockBalanceConfiguration : IEntityTypeConfiguration<StockBalance>
{
    public void Configure(EntityTypeBuilder<StockBalance> builder)
    {
        builder.ToTable("stock_balances", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_stock_balances_enough", "reserved >= 0 AND on_hand >= reserved"));
        builder.HasIndex(row => new { row.TenantId, row.PartId, row.BinId }).IsUnique();

        // The bin alone already makes it unique. The ledger and the reservations refer to all four, so none of them
        // can name another warehouse or site than the balance does.
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.WarehouseId, row.BinId, row.PartId });
        builder.Property(row => row.OnHand).IsQuantity();
        builder.Property(row => row.Reserved).IsQuantity();
        builder.HasIndex(row => row.CheckDueAt).HasFilter("check_due_at IS NOT NULL");
        builder.HasIndex(row => new { row.TenantId, row.WarehouseId, row.PartId });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Part>().WithMany().HasForeignKey(row => new { row.TenantId, row.PartId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Bin>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.WarehouseId, row.BinId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.WarehouseId, row.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StockSourceConfiguration : IEntityTypeConfiguration<StockSource>
{
    public void Configure(EntityTypeBuilder<StockSource> builder)
    {
        builder.ToTable("stock_sources", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_stock_sources_owner",
            "num_nonnulls(warehouse_id, part_id) = 1 AND (warehouse_id IS NULL) = (facility_id IS NULL)"));
        builder.Property(row => row.Name).HasMaxLength(Lengths.Name);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.WarehouseId }).IsUnique().HasFilter("warehouse_id IS NOT NULL");
        builder.HasIndex(row => new { row.TenantId, row.PartId }).IsUnique().HasFilter("part_id IS NOT NULL");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Warehouse>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.WarehouseId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Part>().WithMany().HasForeignKey(row => new { row.TenantId, row.PartId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> builder)
    {
        builder.ToTable("stock_movements", Schemas.Organization, table =>
        {
            table.HasCheckConstraint(
                "ck_stock_movements_direction",
                "CASE WHEN kind IN ('Issue', 'TransferOut', 'SupplierReturn', 'Reversal') THEN quantity < 0 "
                + "WHEN kind = 'Count' THEN quantity <> 0 ELSE quantity > 0 END");
            table.HasCheckConstraint(
                "ck_stock_movements_relation",
                "(kind IN ('TransferOut', 'TransferIn')) = (transfer_id IS NOT NULL) "
                + "AND (kind = 'Return') = (returns_id IS NOT NULL) "
                + "AND (kind IN ('Issue', 'Return')) = (work_order_id IS NOT NULL) "
                + "AND (kind <> 'Count' OR reason IS NOT NULL)");
            table.HasCheckConstraint("ck_stock_movements_after", "on_hand_after >= 0");
        });
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.PartId, row.Id });
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Quantity).IsQuantity();
        builder.Property(row => row.OnHandAfter).IsQuantity();
        builder.Property(row => row.Reason).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.UnitCost).IsCost();
        builder.Property(row => row.Currency).HasMaxLength(StockRules.CurrencyLength);
        builder.HasIndex(row => new { row.TenantId, row.TransferId, row.Kind }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.MovedAt });
        builder.HasIndex(row => new { row.TenantId, row.WarehouseId, row.PartId, row.MovedAt });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockBalance>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.WarehouseId, row.BinId, row.PartId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.WarehouseId, row.BinId, row.PartId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockMovement>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.PartId, row.ReturnsId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.PartId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PartNeedConfiguration : IEntityTypeConfiguration<PartNeed>
{
    public void Configure(EntityTypeBuilder<PartNeed> builder)
    {
        builder.ToTable("part_needs", Schemas.Organization, table =>
            table.HasCheckConstraint("ck_part_needs_quantity", "quantity >= 0 AND spare_quantity >= 0"));
        builder.HasKey(row => new { row.TenantId, row.WorkOrderId, row.PartId });
        builder.Property(row => row.Quantity).IsQuantity();
        builder.Property(row => row.SpareQuantity).IsQuantity();
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Part>().WithMany().HasForeignKey(row => new { row.TenantId, row.PartId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StockReservationConfiguration : IEntityTypeConfiguration<StockReservation>
{
    public void Configure(EntityTypeBuilder<StockReservation> builder)
    {
        builder.ToTable("stock_reservations", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_stock_reservations_remaining",
            "quantity > 0 AND remaining BETWEEN 0 AND quantity AND (remaining = 0) = (closed_at IS NOT NULL)"));
        builder.Property(row => row.Quantity).IsQuantity();
        builder.Property(row => row.Remaining).IsQuantity();
        builder.HasIndex(row => new { row.TenantId, row.WarehouseId }).HasFilter("closed_at IS NULL");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockBalance>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.WarehouseId, row.BinId, row.PartId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.WarehouseId, row.BinId, row.PartId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.WorkOrderId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SerialUseConfiguration : IEntityTypeConfiguration<SerialUse>
{
    public void Configure(EntityTypeBuilder<SerialUse> builder)
    {
        builder.ToTable("serial_uses", Schemas.Organization);
        builder.Property(row => row.Serial).HasMaxLength(Lengths.Name);
        builder.HasIndex(row => new { row.TenantId, row.PartId, row.Serial }).IsUnique().HasFilter("return_id IS NULL");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockMovement>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.PartId, row.IssueId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.PartId, row.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockMovement>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.FacilityId, row.PartId, row.ReturnId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.PartId, row.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StockProposalConfiguration : IEntityTypeConfiguration<StockProposal>
{
    public void Configure(EntityTypeBuilder<StockProposal> builder)
    {
        builder.ToTable("stock_proposals", Schemas.Organization, table => table.HasCheckConstraint(
            "ck_stock_proposals_decision",
            "quantity > 0 AND (state = 'Open') = (decided_at IS NULL) AND (decided_at IS NULL) = (decided_by IS NULL) "
            + "AND (state <> 'Dismissed' OR reason IS NOT NULL)"));
        builder.HasAlternateKey(row => new { row.TenantId, row.Id });
        builder.HasAlternateKey(row => new { row.TenantId, row.FacilityId, row.Id });
        builder.Property(row => row.State).HasConversion<string>().HasMaxLength(Lengths.Code);
        builder.Property(row => row.Quantity).IsQuantity();
        builder.Property(row => row.OnHand).IsQuantity();
        builder.Property(row => row.Reserved).IsQuantity();
        builder.Property(row => row.OpenOrders).IsQuantity();
        builder.Property(row => row.Target).IsQuantity();
        builder.Property(row => row.Reason).HasMaxLength(Lengths.Reason);
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.PartId, row.WarehouseId }).IsUnique()
            .HasFilter("state = 'Open'");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Part>().WithMany().HasForeignKey(row => new { row.TenantId, row.PartId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Warehouse>().WithMany().HasForeignKey(row => new { row.TenantId, row.FacilityId, row.WarehouseId })
            .HasPrincipalKey(row => new { row.TenantId, row.FacilityId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
