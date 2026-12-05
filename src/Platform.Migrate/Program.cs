using Platform.Data;

namespace Platform.Migrate;

// One-shot migrate step, and the only thing that ever connects with the Postgres admin login. Creates every database
// (platform, then one per module), its owner and app roles, applies the embedded migrations, grants the app, exits 0.
//
// Admin connection string: ConnectionStrings__platform-admin (what Aspire injects) or the first argument. Any database
// in it is ignored: migrate connects to "postgres" and to each module database in turn.
// PLATFORM_DB_SECRET: every module's app password is derived from it. Rotating it is "change the value, run
// migrate, restart the host".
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

        var secret = Environment.GetEnvironmentVariable(ModuleDatabase.SecretKey);
        if (string.IsNullOrWhiteSpace(secret) || secret.Length < 16)
        {
            Console.Error.WriteLine($"migrate: set {ModuleDatabase.SecretKey} (16 characters or more); the host derives every database login from it.");
            return 2;
        }

        var databases = MigrationSet.Load();
        Console.WriteLine($"migrate: {databases.Count} databases: {string.Join(", ", databases.Select(d => $"{d.Database} ({d.Files.Count} files)"))}");
        return await new Migrator(connectionString, secret, Console.Out).RunAsync(databases);
    }
}
