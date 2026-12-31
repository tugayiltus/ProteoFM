using System.Text.Json.Serialization;
using ProteoFM.Modules.Purchasing;

namespace ProteoFM.Modules.Integrations;

/// <summary>Everything that a store can order from one supplier. What an earlier catalogue named and this one does not is gone.</summary>
/// <param name="WarehouseCode">The code of the store.</param>
/// <param name="SupplierCode">The outside code of one of our suppliers.</param>
/// <param name="ValidFrom">A day at the organization. The first and the last day count.</param>
/// <param name="Items">From 1 to 1000, each code once.</param>
public sealed record OutsideCatalog(
    [property: JsonRequired] string WarehouseCode, [property: JsonRequired] string SupplierCode,
    [property: JsonRequired] string Currency, [property: JsonRequired] DateOnly ValidFrom,
    [property: JsonRequired] DateOnly ValidUntil, [property: JsonRequired] IReadOnlyList<OutsideCatalogItem> Items);

/// <param name="Code">The number of the outside system. Orders use it.</param>
/// <param name="Sku">Our number of the part.</param>
/// <param name="Price">The code in it is not read: the code of the line counts.</param>
/// <param name="Name">Helps the person who looks at a wrong number.</param>
/// <param name="MakerCode">The number of the maker.</param>
/// <param name="Variant">What tells it from a similar part.</param>
public sealed record OutsideCatalogItem(
    [property: JsonRequired] string Code, [property: JsonRequired] string Sku, [property: JsonRequired] PurchasePrice Price,
    string? Name = null, string? MakerCode = null, string? Variant = null);

/// <param name="WarehouseCode">The code of the store whose catalogue names the codes.</param>
/// <param name="At">When the outside system counted. An older report changes nothing.</param>
/// <param name="Items">From 1 to 1000, each code once.</param>
public sealed record OutsideStock(
    [property: JsonRequired] string WarehouseCode, [property: JsonRequired] DateTimeOffset At,
    [property: JsonRequired] IReadOnlyList<OutsideStockItem> Items);

/// <param name="Quantity">In the unit of the part.</param>
public sealed record OutsideStockItem([property: JsonRequired] string Code, [property: JsonRequired] decimal Quantity);
