using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Platform.Quality;

public sealed record SourceFile(string Path, string Project, SyntaxTree Tree)
{
    public bool IsCore => Project.EndsWith(".Core", StringComparison.Ordinal);

    public bool IsTest => Path.StartsWith("tests/", StringComparison.Ordinal) || Path.Contains("/tests/", StringComparison.Ordinal);

    public bool IsCommandHelp => Tree.GetRoot().DescendantNodes().OfType<AttributeSyntax>().Any(a => a.Name.ToString() == "RegisterCommands")
        || Path.EndsWith("/PlatformCommands.cs", StringComparison.Ordinal);
}

public static class Sources
{
    public static readonly string Root = FindRoot(AppContext.BaseDirectory);

    public static readonly IReadOnlyList<SourceFile> All = [.. Scan()];

    static string FindRoot(string from) =>
        File.Exists(Path.Combine(from, "Platform.slnx")) ? from : FindRoot(System.IO.Directory.GetParent(from)!.FullName);

    static IEnumerable<SourceFile> Scan() =>
        new[] { "src", "modules", "tests" }
            .SelectMany(dir => System.IO.Directory.EnumerateFiles(Path.Combine(Root, dir), "*.cs", SearchOption.AllDirectories))
            .Select(full => Path.GetRelativePath(Root, full).Replace('\\', '/'))
            .Where(path => !path.Contains("/bin/", StringComparison.Ordinal) && !path.Contains("/obj/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .Select(path => new SourceFile(path, ProjectOf(path), Parse(path)));

    static SyntaxTree Parse(string path) =>
        CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(Root, path)), new CSharpParseOptions(LanguageVersion.Preview), path);

    static string ProjectOf(string path) =>
        path.Split('/') is ["modules", var module, "cli", ..] ? module + ".Cli" : ProjectIn(Path.GetDirectoryName(Path.Combine(Root, path))!);

    static string ProjectIn(string dir) => System.IO.Directory.GetFiles(dir, "*.csproj").FirstOrDefault() is { } project
        ? Path.GetFileNameWithoutExtension(project)
        : ProjectIn(System.IO.Directory.GetParent(dir)!.FullName);
}
