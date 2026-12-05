using System.Collections.Frozen;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Platform.Modules;
using Shop.Contracts;

namespace Shop.Module;

public sealed class ShopModule : IModule
{
    public static string Name => "shop";

    public static void AddServices(IHostApplicationBuilder builder)
    {
        builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.TypeInfoResolverChain.Add(ShopJson.Default));
        builder.Services.AddSingleton<Catalog>();
        // The facade is the public face; Catalog itself is internal and invisible to other modules.
        builder.Services.AddSingleton<IShopCatalog>(sp => sp.GetRequiredService<Catalog>());
    }

    public static void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/products", (Catalog catalog) => TypedResults.Ok(new ProductListResponse(catalog.All)));
        endpoints.MapGet("/products/{sku}", async Task<Results<Ok<ProductResponse>, NotFound>> (string sku, Catalog catalog, CancellationToken ct) =>
            await catalog.FindAsync(sku, ct) is { } product ? TypedResults.Ok(product) : TypedResults.NotFound());
    }
}

/// <summary>Stand-in for Shop's own data (its own database in the real design).</summary>
internal sealed class Catalog : IShopCatalog
{
    private readonly FrozenDictionary<string, ProductResponse> _products = new ProductResponse[]
    {
        new("paddle", "Table tennis paddle", 24.90m),
        new("ball-6", "Six balls", 4.50m),
    }.ToFrozenDictionary(p => p.Sku, StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<ProductResponse> All => [.. _products.Values];

    public ValueTask<ProductResponse?> FindAsync(string sku, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(_products.GetValueOrDefault(sku));
}
