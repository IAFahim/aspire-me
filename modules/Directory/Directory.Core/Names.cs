using System;
using System.Collections.Immutable;
using System.Linq;
using Platform.Core;

namespace Directory.Core;

public static class Names
{
    public const string Module = "directory";
    public const string Admin = "directory.admin";
    public const string Domain = "DC=plat,DC=local";
    public const string DomainName = "plat.local";
    public const string UserKind = "user";
    public const string GroupKind = "group";
    public const string ComputerKind = "computer";

    public static readonly ImmutableArray<ModuleRole> Roles =
        [new(Admin, "Create and change OUs, users, groups, role grants, policies and computers.")];

    public static string Account(string? value) => Clean(value).ToLowerInvariant();

    public static string Computer(string? value) => Clean(value).ToUpperInvariant();

    public static string Path(string? value) => Clean(value).Trim('/').ToLowerInvariant();

    public static string Kind(string? value) => Clean(value).ToLowerInvariant();

    public static string Clean(string? value) => value is null ? "" : value.Trim();

    public static string? Optional(string? value) => Text.Trimmed(value);
}

public static class Paths
{
    public static ImmutableArray<string> Segments(string path) =>
        path.Length == 0 ? [] : [.. path.Split('/')];

    public static int Depth(string path) => Segments(path).Length;

    public static string Leaf(string path) => path.Length == 0 ? "" : Segments(path)[^1];

    public static string Parent(string path) => string.Join("/", Segments(path).SkipLast(1));

    public static ImmutableArray<string> Chain(string path) =>
        [.. Enumerable.Range(0, Depth(path) + 1).Select(n => string.Join("/", Segments(path).Take(n)))];

    public static string Label(string path) => path.Length == 0 ? "(domain)" : path;

    public static bool Within(string path, string ancestor) =>
        ancestor.Length == 0 || path == ancestor || path.StartsWith(ancestor + "/", StringComparison.Ordinal);
}

public static class Dn
{
    public static string OfOu(string path) =>
        string.Concat(Segments(path).Reverse().Select(s => "OU=" + s + ",")) + Names.Domain;

    public static string Of(string name, string ou) => "CN=" + name + "," + OfOu(ou);

    static ImmutableArray<string> Segments(string path) => Paths.Segments(path);
}
