using System.Reflection;

namespace Platform.Migrate;

/// <summary>One database and its migration files, in the order they apply.</summary>
public sealed record DatabaseMigrations(string Database, IReadOnlyList<Migration> Files);

/// <summary>A migration file: its bare name (what schema_migrations records) and its SQL.</summary>
public sealed record Migration(string Name, string Sql);

/// <summary>
/// Every migration embedded in this binary, grouped by database. <c>platform</c> (Orleans clustering) comes first, then
/// <c>pingpong</c> (the reference module), then every other module database by name. A module's database is its folder
/// name under modules/ in lower case, which is also its route, CLI verb and web route.
/// </summary>
public static class MigrationSet
{
    public const string PlatformDatabase = "platform";

    public static IReadOnlyList<DatabaseMigrations> Load(Assembly? assembly = null)
    {
        assembly ??= typeof(MigrationSet).Assembly;
        var byDatabase = new Dictionary<string, List<Migration>>(StringComparer.Ordinal);
        foreach (var resource in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".sql", StringComparison.Ordinal)))
        {
            var database = DatabaseOf(resource);
            using var stream = assembly.GetManifestResourceStream(resource)!;
            using var reader = new StreamReader(stream);
            var name = resource[(resource.LastIndexOf('/') + 1)..];
            if (!byDatabase.TryGetValue(database, out var files))
            {
                byDatabase[database] = files = [];
            }

            if (files.Any(f => f.Name == name))
            {
                throw new InvalidOperationException($"Database '{database}' has two migrations named {name}.");
            }

            files.Add(new Migration(name, reader.ReadToEnd()));
        }

        return byDatabase
            .OrderBy(d => d.Key switch { PlatformDatabase => 0, "pingpong" => 1, _ => 2 })
            .ThenBy(d => d.Key, StringComparer.Ordinal)
            .Select(d => new DatabaseMigrations(d.Key, d.Value.OrderBy(f => f.Name, StringComparer.Ordinal).ToList()))
            .ToList();
    }

    /// <summary>"platform/x.sql" → platform; "modules/Office/db/migrations/x.sql" → office.</summary>
    public static string DatabaseOf(string resource)
    {
        var parts = resource.Split('/');
        var database = parts switch
        {
            [PlatformDatabase, _] => PlatformDatabase,
            ["modules", var module, "db", "migrations", _] => module.ToLowerInvariant(),
            _ => throw new InvalidOperationException($"Unexpected migration resource '{resource}'."),
        };

        // Database names are spliced into DDL (CREATE DATABASE, role names), so only plain identifiers are allowed.
        if (database.Length is 0 or > 40 || !database.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9') || !char.IsAsciiLetter(database[0]))
        {
            throw new InvalidOperationException($"Module folder for '{resource}' must be letters and digits only.");
        }

        return database;
    }
}
