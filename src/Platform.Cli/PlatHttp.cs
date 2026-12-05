using System.Collections.Immutable;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Platform.Core;

namespace Platform.Cli;

public sealed class PlatHttp(HttpClient http)
{
    public HttpClient Client => http;

    public static PlatHttp Create(CliSettings settings)
    {
        var client = new HttpClient { BaseAddress = settings.Url, Timeout = TimeSpan.FromSeconds(30) };
        if (settings.Token is not null)
        {
            client.DefaultRequestHeaders.Authorization = new("Bearer", settings.Token);
        }

        return new PlatHttp(client);
    }

    public async Task<Result<T>> Get<T>(string path, JsonTypeInfo<T> type, CancellationToken ct)
    {
        using var first = await http.GetAsync(path, ct);
        if (first.StatusCode != HttpStatusCode.ServiceUnavailable)
        {
            return await Read(first, type, ct);
        }

        using var second = await http.GetAsync(path, ct);
        return await Read(second, type, ct);
    }

    public async Task<Result<T>> Post<TBody, T>(string path, TBody body, JsonTypeInfo<TBody> bodyType, JsonTypeInfo<T> type, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync(path, body, bodyType, ct);
        return await Read(response, type, ct);
    }

    public async Task<Result<T>> Put<TBody, T>(string path, TBody body, JsonTypeInfo<TBody> bodyType, JsonTypeInfo<T> type, CancellationToken ct)
    {
        using var response = await http.PutAsJsonAsync(path, body, bodyType, ct);
        return await Read(response, type, ct);
    }

    public async Task<Result<T>> Post<T>(string path, JsonTypeInfo<T> type, CancellationToken ct)
    {
        using var response = await http.PostAsync(path, null, ct);
        return await Read(response, type, ct);
    }

    public async Task<Result<Done>> Delete(string path, CancellationToken ct)
    {
        using var response = await http.DeleteAsync(path, ct);
        return response.IsSuccessStatusCode ? new Done() : await Problem(response, ct);
    }

    public static string Segment(string value) => Uri.EscapeDataString(value);

    public static string Query(string name, string? value) => value is null ? "" : "?" + name + "=" + Uri.EscapeDataString(value);

    static async Task<Result<T>> Read<T>(HttpResponseMessage response, JsonTypeInfo<T> type, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
        {
            return await Problem(response, ct);
        }

        return response.StatusCode == HttpStatusCode.NoContent
            ? new Result<T>(default, [])
            : (await response.Content.ReadFromJsonAsync(type, ct))!;
    }

    public static async Task<ImmutableArray<Error>> Problem(HttpResponseMessage response, CancellationToken ct)
    {
        var fault = FaultOf(response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(ct);
        return Problems.Parse(body, fault, (int)response.StatusCode, response.ReasonPhrase ?? "");
    }

    public static Fault FaultOf(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized => Fault.Forbidden,
        HttpStatusCode.NotFound => Fault.NotFound,
        HttpStatusCode.Conflict => Fault.Conflict,
        _ => Fault.Invalid,
    };
}

public static class Problems
{
    public static ImmutableArray<Error> Parse(string body, Fault fault, int status, string reason)
    {
        var fallback = new Error(fault, "", "http_" + status, reason);
        try
        {
            using var doc = JsonDocument.Parse(body);
            return FromDocument(doc.RootElement, fault, fallback);
        }
        catch (JsonException)
        {
            return [fallback];
        }
    }

    static ImmutableArray<Error> FromDocument(JsonElement root, Fault fault, Error fallback)
    {
        var errors = Fields(root, fault).ToImmutableArray();
        return errors.IsEmpty ? [Titled(root, fallback)] : errors;
    }

    static IEnumerable<Error> Fields(JsonElement root, Fault fault)
    {
        if (!root.TryGetProperty("errors", out var errors) || errors.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

        return errors.EnumerateObject().SelectMany(field => Messages(root, field, fault));
    }

    static IEnumerable<Error> Messages(JsonElement root, JsonProperty field, Fault fault) =>
        field.Value.EnumerateArray().Select((message, i) => new Error(fault, field.Name, Code(root, field.Name, i), message.GetString() ?? ""));

    static string Code(JsonElement root, string field, int index) =>
        root.TryGetProperty("codes", out var codes) && codes.TryGetProperty(field, out var list) && list.GetArrayLength() > index
            ? list[index].GetString() ?? "" : "";

    static Error Titled(JsonElement root, Error fallback) =>
        root.TryGetProperty("title", out var title) && title.GetString() is { Length: > 0 } text
            ? fallback with { Message = Detail(root, text) }
            : fallback;

    static string Detail(JsonElement root, string title) =>
        root.TryGetProperty("detail", out var detail) && detail.GetString() is { Length: > 0 } more ? title + ". " + more : title;
}
