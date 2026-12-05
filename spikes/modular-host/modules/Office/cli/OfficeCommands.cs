// Owned by the Office module, compiled into the Platform CLI executable (see ShopCommands.cs for why).
using System.Net.Http.Json;
using ConsoleAppFramework;
using Office.Contracts;

namespace Platform.Cli.Commands;

public sealed class OfficeCommands(HttpClient http)
{
    /// <summary>Price an expense from Shop's catalog.</summary>
    /// <param name="sku">Product SKU.</param>
    /// <param name="quantity">-q, How many.</param>
    public async Task<int> Expense([Argument] string sku, int quantity = 1, CancellationToken cancellationToken = default)
    {
        using var response = await http.PostAsJsonAsync(OfficeRoutes.Expenses, new ExpenseRequest(sku, quantity), OfficeJson.Default.ExpenseRequest, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            Console.Error.WriteLine($"error: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(cancellationToken)}");
            return 1;
        }

        var expense = await response.Content.ReadFromJsonAsync(OfficeJson.Default.ExpenseResponse, cancellationToken);
        Console.WriteLine($"{expense!.Quantity} x {expense.Sku} = {expense.Total:0.00}");
        return 0;
    }
}
