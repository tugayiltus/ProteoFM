using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Purchasing;

namespace ProteoFM.Modules.Integrations;

/// <summary>One entry of an outside system. It says everything about the record, not only what changed.</summary>
/// <param name="Kind">Says which of the contents is there.</param>
/// <param name="Key">The key of the record in the outside system.</param>
/// <param name="Version">From 1 on. A higher number replaces a lower one.</param>
/// <param name="FacilityId">One of the sites of the connection.</param>
/// <param name="Order">For the kind <c>Order</c>.</param>
/// <param name="Catalog">For the kind <c>Catalog</c>.</param>
/// <param name="Stock">For the kind <c>Stock</c>.</param>
public sealed record NewInboxEvent(
    [property: JsonRequired] InboxKind Kind, [property: JsonRequired] string Key, [property: JsonRequired] long Version,
    [property: JsonRequired] Guid FacilityId, OutsideOrder? Order = null, OutsideCatalog? Catalog = null,
    OutsideStock? Stock = null)
{
    internal static readonly JsonSerializerOptions Format =
        new(JsonSerializerOptions.Web) { Converters = { new JsonStringEnumConverter() } };

    internal IntegrationScope Scope => ScopeOf(Kind);

    internal static IntegrationScope ScopeOf(InboxKind kind) => kind switch
    {
        InboxKind.Order => IntegrationScope.SendOrders,
        InboxKind.Catalog or InboxKind.Stock => IntegrationScope.SendParts,
        _ => throw FieldChecks.NotSupported("kind"),
    };

    internal static NewInboxEvent Read(string payload) => JsonSerializer.Deserialize<NewInboxEvent>(payload, Format)!;

    internal string Write() => JsonSerializer.Serialize(this, Format);

    internal static byte[] HashOf(string payload) => SHA256.HashData(Encoding.UTF8.GetBytes(payload));

    /// <summary>Checks what the entry needs to be kept. Whether it fits our records shows when it is applied.</summary>
    internal void Check()
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("key", Key, Lengths.Key);
        if (Version < 1)
        {
            errors["version"] = ["not_supported"];
        }

        object? content = Kind switch
        {
            InboxKind.Order => Order,
            InboxKind.Catalog => Catalog,
            InboxKind.Stock => Stock,
            _ => null,
        };
        if (content is null)
        {
            errors["kind"] = ["not_supported"];
        }

        // The database keeps no text with this sign.
        if (Write().Contains("\\u0000", StringComparison.Ordinal))
        {
            errors["content"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
    }
}

/// <param name="SupplierCode">The outside code of one of our suppliers.</param>
/// <param name="WarehouseCode">The code of the store that receives the goods.</param>
/// <param name="Lines">From 1 to 200.</param>
public sealed record OutsideOrder(
    [property: JsonRequired] string SupplierCode, [property: JsonRequired] string WarehouseCode,
    [property: JsonRequired] string Currency, [property: JsonRequired] string DeliveryAddress,
    [property: JsonRequired] string InvoiceAddress, [property: JsonRequired] IReadOnlyList<OutsideOrderLine> Lines,
    string? Note = null);

/// <param name="Quantity">In the unit of the part, always whole packs.</param>
/// <param name="Sku">Our number of the part. Can be left out when the code is there.</param>
/// <param name="Price">What was agreed. Without it the price of the catalogue of the store counts.</param>
/// <param name="Code">The number of the outside system, from the catalogue of the store.</param>
public sealed record OutsideOrderLine(
    [property: JsonRequired] decimal Quantity, string? Sku = null, PurchasePrice? Price = null, string? Code = null);
