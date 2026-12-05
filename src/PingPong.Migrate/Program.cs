using System.Diagnostics;
using Npgsql;

// One-shot migrate step. Applies db/migrations/*.sql in file-name order, each once, each in its
// own transaction, recorded in schema_migrations. A Postgres advisory lock makes a second
// concurrent run wait instead of applying the same file twice. Exits 0 on success.
//
// Connection string: ConnectionStrings__pingpong-db (what Aspire injects) or the first argument.

const string ConnectionStringVariable = "ConnectionStrings__pingpong-db";
const long AdvisoryLockKey = 0x50494E47504F4E47; // "PINGPONG"

var connectionString = args.FirstOrDefault() ?? Environment.GetEnvironmentVariable(ConnectionStringVariable);
if (string.IsNullOrWhiteSpace(connectionString))
{
    Console.Error.WriteLine($"migrate: set {ConnectionStringVariable} or pass the connection string as the first argument.");
    return 2;
}

var directory = Path.Combine(AppContext.BaseDirectory, "migrations");
var files = Directory.GetFiles(directory, "*.sql").Order(StringComparer.Ordinal).ToList();
Console.WriteLine($"migrate: {files.Count} migration files in {directory}");

// GSS (Kerberos) off unless asked for: the slim .NET images lack libgssapi and Npgsql logs an error per connection.
var csb = new NpgsqlConnectionStringBuilder(connectionString);
if (!connectionString.Contains("Gss Encryption Mode", StringComparison.OrdinalIgnoreCase))
{
    csb.GssEncryptionMode = GssEncryptionMode.Disable;
}

await using var dataSource = NpgsqlDataSource.Create(csb.ConnectionString);
await using var connection = await OpenWithRetryAsync(dataSource);

await Execute(connection, $"SELECT pg_advisory_lock({AdvisoryLockKey})");
try
{
    await Execute(connection, """
        CREATE TABLE IF NOT EXISTS schema_migrations (
            name       text        PRIMARY KEY,
            applied_at timestamptz NOT NULL DEFAULT now()
        )
        """);

    var applied = new HashSet<string>(StringComparer.Ordinal);
    await using (var cmd = new NpgsqlCommand("SELECT name FROM schema_migrations", connection))
    await using (var reader = await cmd.ExecuteReaderAsync())
    {
        while (await reader.ReadAsync())
        {
            applied.Add(reader.GetString(0));
        }
    }

    var appliedNow = 0;
    foreach (var file in files)
    {
        var name = Path.GetFileName(file);
        if (applied.Contains(name))
        {
            continue;
        }

        var stopwatch = Stopwatch.StartNew();
        await using var tx = await connection.BeginTransactionAsync();
        await using (var cmd = new NpgsqlCommand(await File.ReadAllTextAsync(file), connection, tx))
        {
            await cmd.ExecuteNonQueryAsync();
        }

        await using (var cmd = new NpgsqlCommand("INSERT INTO schema_migrations(name) VALUES (@name)", connection, tx))
        {
            cmd.Parameters.AddWithValue("name", name);
            await cmd.ExecuteNonQueryAsync();
        }

        await tx.CommitAsync();
        appliedNow++;
        Console.WriteLine($"migrate: applied {name} in {stopwatch.ElapsedMilliseconds} ms");
    }

    Console.WriteLine($"migrate: done, {appliedNow} applied, {files.Count - appliedNow} already up to date");
    return 0;
}
finally
{
    await Execute(connection, $"SELECT pg_advisory_unlock({AdvisoryLockKey})");
}

static async Task Execute(NpgsqlConnection connection, string sql)
{
    await using var cmd = new NpgsqlCommand(sql, connection);
    await cmd.ExecuteNonQueryAsync();
}

// The database container can report "started" a moment before it accepts connections.
static async Task<NpgsqlConnection> OpenWithRetryAsync(NpgsqlDataSource dataSource)
{
    for (var attempt = 1; ; attempt++)
    {
        try
        {
            return await dataSource.OpenConnectionAsync();
        }
        catch (NpgsqlException ex) when (attempt < 30)
        {
            Console.WriteLine($"migrate: database not ready ({ex.Message}), retry {attempt}/30");
            await Task.Delay(TimeSpan.FromSeconds(1));
        }
    }
}
