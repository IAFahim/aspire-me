namespace PingPong.Contracts;

/// <summary>
/// HTTP routes shared by the module, the CLI and (by hand, in modules/PingPong/web) the web app, so a renamed route
/// breaks the build. <see cref="Module"/> is the module's one name: route prefix, database, CLI verb, web route.
/// </summary>
public static class Routes
{
    public const string Module = "pingpong";
    public const string Prefix = "/api/" + Module;

    public const string Players = Prefix + "/players";
    public static string Player(string player) => $"{Players}/{Uri.EscapeDataString(player)}";
    public static string Ping(string player) => $"{Player(player)}/ping";
    public static string Rally(string player) => $"{Player(player)}/rally";

    public const string OpsInfo = Prefix + "/ops/info";
    public const string OpsResetAll = Prefix + "/ops/reset-all";
}
