using System.Collections.Immutable;
using Platform.Core;

namespace PingPong.Core;

public static class Rules
{
    public static Error? Name(string player) =>
        Text.IsName(player, Game.MaxName)
            ? null
            : Errors.Invalid("player", "name", "Player names are 1 to 64 characters: letters, digits, '-', '_' or '.'.");

    public static Error? Message(string? message) =>
        Text.Fits(Game.Normalize(message), Game.MaxMessage)
            ? null
            : Errors.Invalid("message", "too_long", "A message is at most 200 characters.");

    public static Error? Hits(int hits) =>
        hits is >= 1 and <= Game.MaxHits ? null : Errors.Invalid("hits", "range", "Hits must be between 1 and 1000.");

    public static Error? Top(int top) =>
        top is >= 1 and <= Game.MaxTop ? null : Errors.Invalid("top", "range", "Top must be between 1 and 1000.");

    public static Error? Admin(Caller caller) => caller.Holds(Game.Admin) ? null : Errors.Forbidden(Game.Admin);

    public static ImmutableArray<Error> Ping(string player, string? message) => Errors.Check(Name(player), Message(message));

    public static ImmutableArray<Error> Rally(string player, int hits) => Errors.Check(Name(player), Hits(hits));

    public static ImmutableArray<Error> Remove(Caller caller, string player) => Errors.Check(Admin(caller), Name(player));
}
