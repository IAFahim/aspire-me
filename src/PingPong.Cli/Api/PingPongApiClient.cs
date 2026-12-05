using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using PingPong.Contracts;

namespace PingPong.Cli.Api;

/// <summary>Typed HTTP client for the PingPong API. Lives in the CLI until a second consumer appears.</summary>
public sealed class PingPongApiClient(HttpClient http, string? adminKey = null)
{
    public async Task<PongResponse> PingAsync(string player, string? message, CancellationToken ct = default)
    {
        using var response = await http.PostAsJsonAsync(Routes.Ping(player), new PingRequest(message), ContractsJson.Default.PingRequest, ct);
        return await ReadAsync(response, ContractsJson.Default.PongResponse, ct);
    }

    public async Task<RallyResponse> RallyAsync(string player, int hits, CancellationToken ct = default)
    {
        using var response = await http.PostAsJsonAsync(Routes.Rally(player), new RallyRequest(hits), ContractsJson.Default.RallyRequest, ct);
        return await ReadAsync(response, ContractsJson.Default.RallyResponse, ct);
    }

    /// <summary>Returns null when the player has never pinged.</summary>
    public async Task<PlayerResponse?> GetPlayerAsync(string player, CancellationToken ct = default)
    {
        using var response = await http.GetAsync(Routes.Player(player), ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        return await ReadAsync(response, ContractsJson.Default.PlayerResponse, ct);
    }

    public async Task<LeaderboardResponse> LeaderboardAsync(int top, CancellationToken ct = default)
    {
        using var response = await http.GetAsync($"{Routes.Players}?top={top}", ct);
        return await ReadAsync(response, ContractsJson.Default.LeaderboardResponse, ct);
    }

    public async Task ResetPlayerAsync(string player, CancellationToken ct = default)
    {
        using var response = await http.DeleteAsync(Routes.Player(player), ct);
        await EnsureSuccessAsync(response, ct);
    }

    public async Task<ServerInfoResponse> ServerInfoAsync(CancellationToken ct = default)
    {
        using var request = AdminRequest(HttpMethod.Get, Routes.OpsInfo);
        using var response = await http.SendAsync(request, ct);
        return await ReadAsync(response, ContractsJson.Default.ServerInfoResponse, ct);
    }

    public async Task<ResetAllResponse> ResetAllAsync(CancellationToken ct = default)
    {
        using var request = AdminRequest(HttpMethod.Post, Routes.OpsResetAll);
        using var response = await http.SendAsync(request, ct);
        return await ReadAsync(response, ContractsJson.Default.ResetAllResponse, ct);
    }

    private HttpRequestMessage AdminRequest(HttpMethod method, string route)
    {
        var request = new HttpRequestMessage(method, route);
        if (adminKey is not null)
        {
            request.Headers.Add(Routes.AdminKeyHeader, adminKey);
        }

        return request;
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, JsonTypeInfo<T> typeInfo, CancellationToken ct)
    {
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync(typeInfo, ct)
               ?? throw new ApiException(response.StatusCode, "The API returned an empty body.");
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        throw new ApiException(response.StatusCode, await DescribeProblemAsync(response, ct));
    }

    /// <summary>Reads an RFC 9457 problem body into one line: detail, or the validation errors, or the title.</summary>
    private static async Task<string> DescribeProblemAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var fallback = $"{(int)response.StatusCode} {response.ReasonPhrase}";
        try
        {
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var root = doc.RootElement;
            if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Object)
            {
                return string.Join("; ", errors.EnumerateObject().SelectMany(e => e.Value.EnumerateArray().Select(v => v.GetString())));
            }

            if (root.TryGetProperty("detail", out var detail) && detail.GetString() is { Length: > 0 } d)
            {
                return d;
            }

            if (root.TryGetProperty("title", out var title) && title.GetString() is { Length: > 0 } t)
            {
                return $"{(int)response.StatusCode} {t}";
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
