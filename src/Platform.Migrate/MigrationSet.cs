using System.Reflection;

namespace Platform.Migrate;

public sealed record DatabaseMigrations(string Database, IReadOnlyList<Migration> Files);

public sealed record Migration(string Name, string Sql);

public static class MigrationSet
{
    public const string PlatformDatabase = "platform";

    public static IReadOnlyList<DatabaseMigrations> Load(Assembly? assembly = null) => Group(Read(assembly ?? typeof(MigrationSet).Assembly));

    public static IReadOnlyList<DatabaseMigrations> Group(IEnumerable<(string Database, Migration File)> files) =>
        [.. files.GroupBy(f => f.Database)
            .OrderBy(g => Rank(g.Key))
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new DatabaseMigrations(g.Key, Unique(g.Key, g.Select(f => f.File))))];

    public static string DatabaseOf(string resource) =>
        IsDatabaseName(FolderOf(resource)) ? FolderOf(resource) : throw new InvalidOperationException($"Module folder for '{resource}' must be letters and digits only.");

    public static bool IsDatabaseName(string name) =>
        name.Length is > 0 and <= 40 && char.IsAsciiLetterLower(name[0]) && name.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c));

    static IEnumerable<(string, Migration)> Read(Assembly assembly) =>
        assembly.GetManifestResourceNames()
            .Where(n => n.EndsWith(".sql", StringComparison.Ordinal))
            .Select(n => (DatabaseOf(n), new Migration(n[(n.LastIndexOf('/') + 1)..], Text(assembly, n))));

    static string Text(Assembly assembly, string resource)
    {
        using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
        return reader.ReadToEnd();
    }

    static List<Migration> Unique(string database, IEnumerable<Migration> files)
    {
        var ordered = files.OrderBy(f => f.Name, StringComparer.Ordinal).ToList();
        return ordered.GroupBy(f => f.Name).FirstOrDefault(g => g.Count() > 1) is { } twice
            ? throw new InvalidOperationException($"Database '{database}' has two migrations named {twice.Key}.")
            : ordered;
    }

    static int Rank(string database) => database switch
    {
        PlatformDatabase => 0,
        "pingpong" => 1,
        _ => 2,
    };

    static string FolderOf(string resource) => resource.Split('/') switch
    {
        [PlatformDatabase, _] => PlatformDatabase,
        ["modules", var module, "db", "migrations", _] => module.ToLowerInvariant(),
        _ => throw new InvalidOperationException($"Unexpected migration resource '{resource}'."),
    };
}
