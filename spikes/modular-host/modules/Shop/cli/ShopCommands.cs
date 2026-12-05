// Owned by the Shop module, compiled into the one Platform CLI executable by a Compile glob in Platform.Cli.csproj.
// This is how a module owns its commands despite ConsoleAppFramework's CAF014 (no command classes from another
// assembly): the source lives here, the class is compiled into the executable. HTTP only; Shop.Contracts only.
using System.Net.Http.Json;
using Shop.Contracts;

namespace Platform.Cli.Commands;

public sealed class ShopCommands(HttpClient http)
{
    /// <summary>List products.</summary>
    public async Task<int> List(CancellationToken cancellationToken = default)
    {
        var list = await http.GetFromJsonAsync(ShopRoutes.Products, ShopJson.Default.ProductListResponse, cancellationToken);
        foreach (var p in list?.Products ?? [])
        {
            Console.WriteLine($"{p.Sku,-8} {p.Price,8:0.00}  {p.Name}");
        }

        return 0;
    }
}
