using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Office.Contracts;
using Platform.Modules;
using Shop.Contracts;

namespace Office.Module;

public sealed class OfficeModule : IModule
{
    public static string Name => "office";

    public static void AddServices(IHostApplicationBuilder builder)
    {
        builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.TypeInfoResolverChain.Add(OfficeJson.Default));
        builder.Services.AddSingleton<ExpenseDesk>();
    }

    public static void MapEndpoints(IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("/expenses", async Task<Results<Ok<ExpenseResponse>, ValidationProblem>> (ExpenseRequest request, ExpenseDesk desk, CancellationToken ct) =>
            await desk.PriceAsync(request, ct) is { } expense
                ? TypedResults.Ok(expense)
                : TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["sku"] = [$"Shop has no product '{request.Sku}'."] }));
}

/// <summary>Office logic. Its dependency on Shop is the facade interface only, so if Shop is switched off in this
/// process the host refuses to start (container validated on build) instead of failing on the first request.</summary>
internal sealed class ExpenseDesk(IShopCatalog shop)
{
    public async ValueTask<ExpenseResponse?> PriceAsync(ExpenseRequest request, CancellationToken ct) =>
        await shop.FindAsync(request.Sku, ct) is { } product
            ? new ExpenseResponse(product.Sku, request.Quantity, product.Price * request.Quantity)
            : null;
}
