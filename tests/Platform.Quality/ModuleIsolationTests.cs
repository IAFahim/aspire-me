using System.Text.RegularExpressions;

namespace Platform.Quality;

public sealed partial class ModuleIsolationTests
{
    static readonly string Modules = Path.Combine(Sources.Root, "modules");

    public static TheoryData<string> Projects() =>
        [.. System.IO.Directory.EnumerateFiles(Modules, "*.csproj", SearchOption.AllDirectories)
            .Where(p => !p.Contains("/bin/", StringComparison.Ordinal) && !p.Contains("/obj/", StringComparison.Ordinal))
            .Select(p => Path.GetRelativePath(Sources.Root, p).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)];

    [Theory]
    [MemberData(nameof(Projects))]
    public void A_module_project_references_no_other_module(string project)
    {
        var own = project.Split('/')[1];
        var full = Path.Combine(Sources.Root, project);
        var others = Reference().Matches(File.ReadAllText(full))
            .Select(m => Path.GetRelativePath(Sources.Root, Path.GetFullPath(Path.Combine(Path.GetDirectoryName(full)!, m.Groups["path"].Value.Replace('\\', '/')))).Replace('\\', '/'))
            .Where(path => path.Split('/') is ["modules", var module, ..] && module != own)
            .ToList();
        Assert.Empty(others);
    }

    [Fact]
    public void Office_and_directory_meet_only_where_the_program_is_composed()
    {
        var meeting = Sources.All
            .Where(f => !f.IsTest)
            .Where(f => f.Tree.GetRoot().ToString() is var text && text.Contains("using Office.", StringComparison.Ordinal) && text.Contains("using Directory.", StringComparison.Ordinal))
            .Select(f => f.Project)
            .Distinct()
            .ToList();
        Assert.Subset(new HashSet<string> { "Platform.Host", "Platform.Cli" }, meeting.ToHashSet());
    }

    [GeneratedRegex("<ProjectReference\\s+Include=\"(?<path>[^\"]+)\"", RegexOptions.ExplicitCapture)]
    private static partial Regex Reference();
}
