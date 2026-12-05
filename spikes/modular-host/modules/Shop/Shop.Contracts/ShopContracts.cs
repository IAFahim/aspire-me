using System.Text.Json;
using System.Text.Json.Serialization;

namespace Shop.Contracts;

public sealed record ProductResponse(string Sku, string Name, decimal Price);

public sealed record ProductListResponse(IReadOnlyList<ProductResponse> Products);

/// <summary>
/// The only way another module may ask Shop something synchronously. In-process today; when Shop moves to its own
/// process this gets an HTTP implementation and callers do not change.
/// </summary>
public interface IShopCatalog
{
    ValueTask<ProductResponse?> FindAsync(string sku, CancellationToken cancellationToken = default);
}

public static class ShopRoutes
{
    public const string Products = "/shop/products";
    public static string Product(string sku) => $"/shop/products/{Uri.EscapeDataString(sku)}";
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(ProductResponse))]
[JsonSerializable(typeof(ProductListResponse))]
public sealed partial class ShopJson : JsonSerializerContext;
