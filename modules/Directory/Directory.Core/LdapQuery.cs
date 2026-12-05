using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace Directory.Core;

public abstract record Filter
{
    public abstract bool Matches(Entry entry);

    public abstract int Depth { get; }

    public static IEnumerable<string> Values(Entry entry, string attribute) =>
        entry.Attributes.Where(a => string.Equals(a.Name, attribute, StringComparison.OrdinalIgnoreCase)).SelectMany(a => a.Values);
}

public sealed record AndFilter(ImmutableArray<Filter> Parts) : Filter
{
    public override bool Matches(Entry entry) => Parts.All(p => p.Matches(entry));

    public override int Depth => 1 + Parts.Select(p => p.Depth).DefaultIfEmpty(0).Max();
}

public sealed record OrFilter(ImmutableArray<Filter> Parts) : Filter
{
    public override bool Matches(Entry entry) => Parts.Any(p => p.Matches(entry));

    public override int Depth => 1 + Parts.Select(p => p.Depth).DefaultIfEmpty(0).Max();
}

public sealed record NotFilter(Filter Inner) : Filter
{
    public override bool Matches(Entry entry) => !Inner.Matches(entry);

    public override int Depth => 1 + Inner.Depth;
}

public sealed record EqualFilter(string Attribute, string Value) : Filter
{
    public override bool Matches(Entry entry) => Values(entry, Attribute).Any(v => string.Equals(v, Value, StringComparison.OrdinalIgnoreCase));

    public override int Depth => 1;
}

public sealed record PresentFilter(string Attribute) : Filter
{
    public override bool Matches(Entry entry) => Values(entry, Attribute).Any();

    public override int Depth => 1;
}

public sealed record SubstringFilter(string Attribute, string? Initial, ImmutableArray<string> Middle, string? Final) : Filter
{
    public override bool Matches(Entry entry) => Values(entry, Attribute).Any(Fits);

    public override int Depth => 1;

    string Start => Initial ?? "";

    string End => Final ?? "";

    public bool Fits(string value) =>
        Start.Length + End.Length <= value.Length
            && value.StartsWith(Start, StringComparison.OrdinalIgnoreCase)
            && value.EndsWith(End, StringComparison.OrdinalIgnoreCase)
            && InOrder(value[Start.Length..^End.Length]);

    bool InOrder(string between)
    {
        var at = 0;
        foreach (var part in Middle)
        {
            var found = between.IndexOf(part, at, StringComparison.OrdinalIgnoreCase);
            at = found < 0 ? -1 : found + part.Length;
            if (at < 0)
            {
                return false;
            }
        }

        return true;
    }
}

public enum Scope { Base = 0, One = 1, Sub = 2 }

public sealed record LdapSearch(string Base, Scope Scope, Filter Filter, ImmutableArray<string> Attributes, bool TypesOnly, int SizeLimit);

public sealed record LdapFound(int Code, ImmutableArray<Entry> Entries, string Message);

public static class LdapCodes
{
    public const int Success = 0;
    public const int OperationsError = 1;
    public const int ProtocolError = 2;
    public const int TimeLimitExceeded = 3;
    public const int SizeLimitExceeded = 4;
    public const int AdminLimitExceeded = 11;
    public const int NoSuchObject = 32;
    public const int InvalidCredentials = 49;
    public const int InsufficientAccessRights = 50;
    public const int UnwillingToPerform = 53;
}

public static class LdapQuery
{
    public const int MaxEntries = 500;
    public const int MaxDepth = 8;
    public const int MaxMessageBytes = 16 * 1024;
    public const int MaxConnections = 16;
    public static readonly TimeSpan MaxSearchTime = TimeSpan.FromSeconds(5);

    public static LdapFound Run(ImmutableArray<Entry> all, LdapSearch search)
    {
        var baseDn = Normal(search.Base);
        return search.Filter.Depth > MaxDepth
            ? new LdapFound(LdapCodes.AdminLimitExceeded, [], "The filter nests deeper than " + MaxDepth + " levels.")
            : Known(all, baseDn) ? Found(Pool(all, search.Scope, baseDn), search, baseDn) : new LdapFound(LdapCodes.NoSuchObject, [], "No entry " + search.Base + ".");
    }

    public static readonly Entry RootDse = new("",
    [
        new Attr("objectClass", ["top"]), new Attr("namingContexts", [Names.Domain]), new Attr("defaultNamingContext", [Names.Domain]),
        new Attr("supportedLDAPVersion", ["3"]), new Attr("vendorName", ["plat directory, read only"]),
    ]);

    public static string AccountOf(string bindName)
    {
        var name = bindName.Trim();
        var cn = name.StartsWith("CN=", StringComparison.OrdinalIgnoreCase) ? name[3..].Split(',')[0] : name;
        return Names.Account(cn.Split('@')[0]);
    }

    static ImmutableArray<Entry> Pool(ImmutableArray<Entry> all, Scope scope, string baseDn) =>
        baseDn.Length == 0 && scope == Scope.Base ? [RootDse] : all;

    public static string Normal(string dn) => string.Join(",", dn.Split(',').Select(part => part.Trim()));

    public static string Parent(string dn) => dn.IndexOf(',', StringComparison.Ordinal) is var comma and >= 0 ? dn[(comma + 1)..] : "";

    public static bool InScope(string dn, string baseDn, Scope scope) => scope switch
    {
        Scope.Base => Same(dn, baseDn),
        Scope.One => Same(Parent(dn), baseDn),
        _ => Under(dn, baseDn),
    };

    public static bool Under(string dn, string baseDn) =>
        baseDn.Length == 0 || Same(dn, baseDn) || dn.EndsWith("," + baseDn, StringComparison.OrdinalIgnoreCase);

    public static Entry Project(Entry entry, ImmutableArray<string> attributes, bool typesOnly)
    {
        var kept = entry.Attributes.Where(a => !a.Values.IsEmpty && Wanted(attributes, a.Name));
        return new Entry(entry.Dn, [.. kept.Select(a => typesOnly ? new Attr(a.Name, []) : a)]);
    }

    public static bool Wanted(ImmutableArray<string> attributes, string name) =>
        attributes.IsEmpty || attributes.Contains("*") || attributes.Contains(name, StringComparer.OrdinalIgnoreCase);

    static LdapFound Found(ImmutableArray<Entry> all, LdapSearch search, string baseDn)
    {
        var limit = search.SizeLimit > 0 ? Math.Min(search.SizeLimit, MaxEntries) : MaxEntries;
        var matches = all.Where(e => InScope(e.Dn, baseDn, search.Scope) && search.Filter.Matches(e)).Take(limit + 1).ToList();
        var entries = matches.Take(limit).Select(e => Project(e, search.Attributes, search.TypesOnly)).ToImmutableArray();
        return matches.Count > limit
            ? new LdapFound(LdapCodes.SizeLimitExceeded, entries, "More than " + limit + " entries match.")
            : new LdapFound(LdapCodes.Success, entries, "");
    }

    static bool Known(ImmutableArray<Entry> all, string baseDn) => baseDn.Length == 0 || all.Any(e => Same(e.Dn, baseDn));

    static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
