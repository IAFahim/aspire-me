namespace PingPong.Contracts;

/// <summary>HTTP routes shared by the API and every client, so a renamed route breaks the build.</summary>
public static class Routes
{
    public const string Players = "/players";
    public static string Player(string player) => $"/players/{Uri.EscapeDataString(player)}";
    public static string Ping(string player) => $"{Player(player)}/ping";
    public static string Rally(string player) => $"{Player(player)}/rally";

    public const string OpsInfo = "/ops/info";
    public const string OpsResetAll = "/ops/reset-all";

    /// <summary>Header that carries the admin key for <c>/ops/*</c> endpoints.</summary>
    public const string AdminKeyHeader = "X-Admin-Key";
}
