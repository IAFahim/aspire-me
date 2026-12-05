using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Platform.Cli;

/// <summary>
/// The one HTTP client every module's commands use. Typed by the module's source-generated JSON metadata (Native AOT:
/// no reflection), and turns RFC 9457 problem responses into <see cref="ApiException"/> with the field errors.
/// </summary>
public sealed class PlatApi(HttpClient http)
{
    public async Task<T> GetAsync<T>(string path, JsonTypeInfo<T> response, CancellationToken ct)
    {
        using var message = await http.GetAsync(path, ct);
        return await ReadAsync(message, response, ct);
    }

    /// <summary>Null on 404.</summary>
    public async Task<T?> FindAsync<T>(string path, JsonTypeInfo<T> response, CancellationToken ct) where T : class
    {
        using var message = await http.GetAsync(path, ct);
        return message.StatusCode == HttpStatusCode.NotFound ? null : await ReadAsync(message, response, ct);
    }

    public async Task<TResponse> PostAsync<TRequest, TResponse>(
        string path, TRequest body, JsonTypeInfo<TRequest> request, JsonTypeInfo<TResponse> response, CancellationToken ct)
    {
        using var message = await http.PostAsJsonAsync(path, body, request, ct);
        return await ReadAsync(message, response, ct);
    }

    public async Task<TResponse> PutAsync<TRequest, TResponse>(
        string path, TRequest body, JsonTypeInfo<TRequest> request, JsonTypeInfo<TResponse> response, CancellationToken ct)
    {
        using var message = await http.PutAsJsonAsync(path, body, request, ct);
        return await ReadAsync(message, response, ct);
    }

    /// <summary>POST with no body, for actions like approve or return.</summary>
    public async Task<TResponse> PostAsync<TResponse>(string path, JsonTypeInfo<TResponse> response, CancellationToken ct)
    {
        using var message = await http.PostAsync(path, content: null, ct);
        return await ReadAsync(message, response, ct);
    }

    public async Task SendAsync(HttpMethod method, string path, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path);
        using var message = await http.SendAsync(request, ct);
        await EnsureSuccessAsync(message, ct);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage message, JsonTypeInfo<T> typeInfo, CancellationToken ct)
    {
        await EnsureSuccessAsync(message, ct);
        return await message.Content.ReadFromJsonAsync(typeInfo, ct)
               ?? throw new ApiException(message.StatusCode, "The API returned an empty body.");
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage message, CancellationToken ct)
    {
        if (!message.IsSuccessStatusCode)
        {
            throw new ApiException(message.StatusCode, await DescribeProblemAsync(message, ct));
        }
    }

    /// <summary>One line from a problem body: the field errors, else the detail, else the title.</summary>
    private static async Task<string> DescribeProblemAsync(HttpResponseMessage message, CancellationToken ct)
    {
        var fallback = $"{(int)message.StatusCode} {message.ReasonPhrase}";
        try
        {
            using var doc = JsonDocument.Parse(await message.Content.ReadAsStringAsync(ct));
            var root = doc.RootElement;
            if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Object)
            {
                return string.Join("; ", errors.EnumerateObject().SelectMany(e => e.Value.EnumerateArray().Select(v => $"{e.Name}: {v.GetString()}")));
            }

            var title = root.TryGetProperty("title", out var t) ? t.GetString() : null;
            var detail = root.TryGetProperty("detail", out var d) ? d.GetString() : null;
            if (!string.IsNullOrEmpty(title) || !string.IsNullOrEmpty(detail))
            {
                return string.Join(". ", new[] { title, detail }.Where(s => !string.IsNullOrEmpty(s)));
            }
        }
        catch (JsonException)
        {
        }

        return fallback;
    }
}

public sealed class ApiException(HttpStatusCode statusCode, string message) : Exception(message)
{
    public HttpStatusCode StatusCode { get; } = statusCode;
}
