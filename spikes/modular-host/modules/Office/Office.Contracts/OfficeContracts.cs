using System.Text.Json;
using System.Text.Json.Serialization;

namespace Office.Contracts;

public sealed record ExpenseRequest(string Sku, int Quantity);

public sealed record ExpenseResponse(string Sku, int Quantity, decimal Total);

public static class OfficeRoutes
{
    public const string Expenses = "/office/expenses";
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(ExpenseRequest))]
[JsonSerializable(typeof(ExpenseResponse))]
public sealed partial class OfficeJson : JsonSerializerContext;
