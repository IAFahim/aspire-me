using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace Directory.Core;

public static class Policies
{
    public const string Default = "default";

    public static ImmutableArray<Link> Nearest(string ou, IEnumerable<Link> links) =>
        [.. links.Where(l => Paths.Chain(ou).Contains(l.Ou))
            .OrderByDescending(l => Paths.Depth(l.Ou))
            .ThenBy(l => l.LinkedAt)
            .ThenBy(l => l.Id)];

    public static Effective Merge(string kind, string name, string ou, IEnumerable<Link> links)
    {
        var chain = Nearest(ou, links);
        return new Effective(kind, name, ou,
            Value(chain, s => s.MinPasswordLength),
            Value(chain, s => s.ScreenLockMinutes),
            Value(chain, s => s.UsbStorage),
            Reference(chain, s => s.Wallpaper),
            Value(chain, s => s.Apps));
    }

    public static int MinPasswordLength(Effective effective) =>
        effective.MinPasswordLength is { } min ? min.Value : Rules.DefaultMinPasswordLength;

    public static string Source<T>(Sourced<T>? setting) =>
        setting is null ? Default : "policy " + setting.Policy + " at " + Paths.Label(setting.Ou);

    static Sourced<T>? Value<T>(ImmutableArray<Link> chain, Func<PolicySettings, T?> pick) where T : struct =>
        chain.Where(l => pick(l.Settings).HasValue).Select(l => new Sourced<T>(pick(l.Settings).GetValueOrDefault(), l.Ou, l.Policy)).FirstOrDefault();

    static Sourced<T>? Reference<T>(ImmutableArray<Link> chain, Func<PolicySettings, T?> pick) where T : class =>
        chain.Where(l => pick(l.Settings) is not null).Select(l => new Sourced<T>(pick(l.Settings)!, l.Ou, l.Policy)).FirstOrDefault();
}
