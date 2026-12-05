using Platform.Sql;

namespace Platform.Migrate;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        const string ConnectionStringVariable = "ConnectionStrings__platform-admin";

        var connectionString = args.FirstOrDefault() ?? Environment.GetEnvironmentVariable(ConnectionStringVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            Console.Error.WriteLine($"migrate: set {ConnectionStringVariable} or pass the admin connection string as the first argument.");
            return 2;
        }

        var secret = Environment.GetEnvironmentVariable(Logins.SecretKey);
        if (string.IsNullOrWhiteSpace(secret) || secret.Length < 16)
        {
            Console.Error.WriteLine($"migrate: set {Logins.SecretKey} (16 characters or more); the host derives every database login from it.");
            return 2;
        }

        var databases = MigrationSet.Load();
        Console.WriteLine($"migrate: {databases.Count} databases: {string.Join(", ", databases.Select(d => $"{d.Database} ({d.Files.Count} files)"))}");
        return await new Migrator(connectionString, secret, Console.Out).RunAsync(databases);
    }
}
