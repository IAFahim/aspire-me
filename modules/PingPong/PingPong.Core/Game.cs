using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Platform.Core;

namespace PingPong.Core;

public static class Game
{
    public const string Module = "pingpong";
    public const string Admin = "pingpong.admin";
    public const int MaxName = 64;
    public const int MaxMessage = 200;
    public const int MaxHits = 1000;
    public const int MaxTop = 1000;
    public const int DefaultTop = 10;

    public static readonly ImmutableArray<ModuleRole> Roles =
        [new(Admin, "Remove players and reset the table.")];

    public static Player Empty(string name) => new(name, 0, null, null);

    public static string? Normalize(string? message) => Text.Trimmed(message);

    public static string Reply(string? message) => message is null ? "pong" : "pong: " + message;

    public static Player Hit(Player player, string? message, DateTimeOffset now) =>
        player with { Count = player.Count + 1, LastMessage = message, LastPingAt = now };

    public static Pong PongOf(Player player) =>
        new(player.Name, Reply(player.LastMessage), player.Count, player.LastPingAt ?? DateTimeOffset.MinValue);

    public static string RallyMessage(int hit, int hits) => "rally " + hit + "/" + hits;

    public static ImmutableArray<LeaderboardEntry> Top(IEnumerable<KeyValuePair<string, long>> counts, int take) =>
        [.. counts
            .OrderByDescending(kv => kv.Value)
            .ThenBy(kv => kv.Key, StringComparer.Ordinal)
            .Take(take)
            .Select((kv, i) => new LeaderboardEntry(i + 1, kv.Key, kv.Value))];
}
