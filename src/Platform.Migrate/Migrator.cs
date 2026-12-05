using System.Diagnostics;
using Npgsql;
using Platform.Data;

namespace Platform.Migrate;

/// <summary>
/// Brings every database to the embedded migrations. For each database, in order:
/// <list type="number">
/// <item>CREATE DATABASE if missing (alone, outside a transaction: Postgres requires it).</item>
/// <item>Roles: <c>&lt;db&gt;_owner</c> (NOLOGIN) owns the database and everything in it; <c>&lt;db&gt;_app</c> (LOGIN,
/// password derived from <see cref="ModuleDatabase.SecretKey"/>) is what the host connects as. Only the app may connect.</item>
/// <item>As the owner role: each pending file in its own transaction, recorded by bare file name in that database's
/// schema_migrations.</item>
/// <item>The app gets read/write on data and nothing else: no DDL, no writes to schema_migrations or to the SQL text
/// Orleans runs (OrleansQuery).</item>
/// </list>
/// One advisory lock, taken on the admin's <c>postgres</c> connection, covers the whole run: a second migrate waits.
/// </summary>
public sealed class Migrator(string adminConnectionString, string secret, TextWriter log)
{
    private const long AdvisoryLockKey = 0x504C4154464F524D; // "PLATFORM"

    public async Task<int> RunAsync(IReadOnlyList<DatabaseMigrations> databases, CancellationToken ct = default)
    {
        await using var server = await OpenWithRetryAsync(For(PostgresDatabase), ct);
        await Execute(server, $"SELECT pg_advisory_lock({AdvisoryLockKey})", ct);
        try
        {
            var applied = 0;
            foreach (var database in databases)
            {
                await EnsureDatabaseAsync(server, database.Database, ct);
                await using var connection = await OpenWithRetryAsync(For(database.Database), ct);
                await TransferOwnershipAsync(connection, database.Database, ct);
                applied += await ApplyAsync(connection, database, ct);
                await GrantAppAsync(connection, database.Database, ct);
            }

            log.WriteLine($"migrate: done, {databases.Count} databases, {applied} files applied");
            return 0;
        }
        catch (MigrationFailed ex)
        {
            log.WriteLine($"migrate: {ex.Message}");
            return 1;
        }
        finally
        {
            await Execute(server, $"SELECT pg_advisory_unlock({AdvisoryLockKey})", CancellationToken.None);
        }
    }

    private const string PostgresDatabase = "postgres";

    private string For(string database)
    {
        var builder = new NpgsqlConnectionStringBuilder(adminConnectionString) { Database = database, Pooling = false };
        // GSS (Kerberos) off unless asked for: the slim .NET images lack libgssapi and Npgsql logs an error per connection.
        if (!adminConnectionString.Contains("Gss Encryption Mode", StringComparison.OrdinalIgnoreCase))
        {
            builder.GssEncryptionMode = GssEncryptionMode.Disable;
        }

        return builder.ConnectionString;
    }

    private async Task EnsureDatabaseAsync(NpgsqlConnection server, string database, CancellationToken ct)
    {
        var owner = ModuleDatabase.OwnerRole(database);
        var app = ModuleDatabase.AppRole(database);

        // The password goes in as a bound parameter and Postgres quotes it itself (format %L): never spliced here.
        await using (var cmd = new NpgsqlCommand("SELECT set_config('platform.app_password', @password, false)", server))
        {
            cmd.Parameters.AddWithValue("password", ModuleDatabase.AppPassword(secret, database));
            await cmd.ExecuteNonQueryAsync(ct);
        }

        try
        {
            await Execute(server, $$"""
                DO $$
                BEGIN
                    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = '{{owner}}') THEN
                        CREATE ROLE {{owner}} NOLOGIN;
                    END IF;
                    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = '{{app}}') THEN
                        CREATE ROLE {{app}} LOGIN;
                    END IF;
                    -- Spelled out so a hand-made role of the same name cannot keep extra powers.
                    ALTER ROLE {{app}} WITH LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS NOINHERIT;
                    EXECUTE format('ALTER ROLE {{app}} WITH PASSWORD %L', current_setting('platform.app_password'));
                END
                $$
                """, ct);
        }
        finally
        {
            await Execute(server, "RESET platform.app_password", ct);
        }

        // Lets the admin SET ROLE to the owner. Needed on managed Postgres, where the admin is not a superuser.
        await Execute(server, $"GRANT {owner} TO CURRENT_USER", ct);

        await using (var exists = new NpgsqlCommand("SELECT EXISTS (SELECT FROM pg_database WHERE datname = @name)", server))
        {
            exists.Parameters.AddWithValue("name", database);
            if (!(bool)(await exists.ExecuteScalarAsync(ct))!)
            {
                await Execute(server, $"CREATE DATABASE {database} OWNER {owner}", ct);
                log.WriteLine($"migrate: created database {database}");
            }
        }

        await Execute(server, $"""
            ALTER DATABASE {database} OWNER TO {owner};
            REVOKE ALL ON DATABASE {database} FROM PUBLIC;
            GRANT CONNECT ON DATABASE {database} TO {app};
            """, ct);
    }

    /// <summary>Anything the admin login (or an older version of this tool) created is handed to the owner role.</summary>
    private static async Task TransferOwnershipAsync(NpgsqlConnection connection, string database, CancellationToken ct)
    {
        var owner = ModuleDatabase.OwnerRole(database);
        await Execute(connection, $$"""
            -- Already the default from Postgres 15; repeated so the app can never create objects.
            REVOKE CREATE ON SCHEMA public FROM PUBLIC;
            ALTER SCHEMA public OWNER TO {{owner}};
            DO $$
            DECLARE
                obj record;
            BEGIN
                -- Tables first: moving a table also moves the sequences it owns. Extension members stay as they are.
                FOR obj IN
                    SELECT c.oid::regclass AS name, c.relkind
                    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
                    WHERE n.nspname = 'public' AND c.relkind IN ('r', 'p', 'v', 'm', 'f')
                      AND c.relowner <> '{{owner}}'::regrole
                      AND NOT EXISTS (SELECT FROM pg_depend d WHERE d.classid = 'pg_class'::regclass AND d.objid = c.oid AND d.deptype = 'e')
                LOOP
                    EXECUTE format('ALTER %s %s OWNER TO {{owner}}',
                        CASE obj.relkind WHEN 'v' THEN 'VIEW' WHEN 'm' THEN 'MATERIALIZED VIEW' WHEN 'f' THEN 'FOREIGN TABLE' ELSE 'TABLE' END,
                        obj.name);
                END LOOP;

                FOR obj IN
                    SELECT c.oid::regclass AS name
                    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
                    WHERE n.nspname = 'public' AND c.relkind = 'S' AND c.relowner <> '{{owner}}'::regrole
                      AND NOT EXISTS (SELECT FROM pg_depend d WHERE d.classid = 'pg_class'::regclass AND d.objid = c.oid AND d.deptype = 'e')
                LOOP
                    EXECUTE format('ALTER SEQUENCE %s OWNER TO {{owner}}', obj.name);
                END LOOP;

                FOR obj IN
                    SELECT p.oid::regprocedure AS signature, p.prokind
                    FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
                    WHERE n.nspname = 'public' AND p.proowner <> '{{owner}}'::regrole
                      AND NOT EXISTS (SELECT FROM pg_depend d WHERE d.classid = 'pg_proc'::regclass AND d.objid = p.oid AND d.deptype = 'e')
                LOOP
                    EXECUTE format('ALTER %s %s OWNER TO {{owner}}',
                        CASE obj.prokind WHEN 'p' THEN 'PROCEDURE' WHEN 'a' THEN 'AGGREGATE' ELSE 'FUNCTION' END,
                        obj.signature);
                END LOOP;
            END
            $$
            """, ct);
    }

    private async Task<int> ApplyAsync(NpgsqlConnection connection, DatabaseMigrations database, CancellationToken ct)
    {
        // Everything from here on is created by, and owned by, the owner role rather than the admin login.
        await Execute(connection, $"SET ROLE {ModuleDatabase.OwnerRole(database.Database)}", ct);
        try
        {
            await Execute(connection, """
                CREATE TABLE IF NOT EXISTS schema_migrations (
                    name       text        PRIMARY KEY,
                    applied_at timestamptz NOT NULL DEFAULT now()
                )
                """, ct);

            var done = new HashSet<string>(StringComparer.Ordinal);
            await using (var cmd = new NpgsqlCommand("SELECT name FROM schema_migrations", connection))
            await using (var reader = await cmd.ExecuteReaderAsync(ct))
            {
                while (await reader.ReadAsync(ct))
                {
                    done.Add(reader.GetString(0));
                }
            }

            var applied = 0;
            foreach (var file in database.Files.Where(f => !done.Contains(f.Name)))
            {
                var stopwatch = Stopwatch.StartNew();
                await using var tx = await connection.BeginTransactionAsync(ct);
                try
                {
                    await using var cmd = new NpgsqlCommand(file.Sql, connection, tx);
                    await cmd.ExecuteNonQueryAsync(ct);
                }
                catch (PostgresException ex)
                {
                    throw new MigrationFailed($"{database.Database}/{file.Name} failed, nothing from it was applied: {ex.MessageText}");
                }

                await using (var cmd = new NpgsqlCommand("INSERT INTO schema_migrations(name) VALUES (@name)", connection, tx))
                {
                    cmd.Parameters.AddWithValue("name", file.Name);
                    await cmd.ExecuteNonQueryAsync(ct);
                }

                await tx.CommitAsync(ct);
                applied++;
                log.WriteLine($"migrate: {database.Database}: applied {file.Name} in {stopwatch.ElapsedMilliseconds} ms");
            }

            log.WriteLine($"migrate: {database.Database}: {applied} applied, {database.Files.Count - applied} already up to date");
            return applied;
        }
        finally
        {
            await Execute(connection, "RESET ROLE", CancellationToken.None);
        }
    }

    /// <summary>Re-applied every run, so tables added by later migrations are covered without a grant line in each file.</summary>
    private static async Task GrantAppAsync(NpgsqlConnection connection, string database, CancellationToken ct)
    {
        var app = ModuleDatabase.AppRole(database);
        await Execute(connection, $$"""
            GRANT USAGE ON SCHEMA public TO {{app}};
            GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO {{app}};
            GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO {{app}};
            GRANT EXECUTE ON ALL FUNCTIONS IN SCHEMA public TO {{app}};
            REVOKE INSERT, UPDATE, DELETE ON schema_migrations FROM {{app}};
            DO $$
            BEGIN
                -- OrleansQuery holds the SQL text the silo executes: the app may read it, never change it.
                IF to_regclass('public.orleansquery') IS NOT NULL THEN
                    REVOKE INSERT, UPDATE, DELETE ON OrleansQuery FROM {{app}};
                END IF;
            END
            $$;
            """, ct);
    }

    private static async Task Execute(NpgsqlConnection connection, string sql, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(sql, connection);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    // The database container can report "started" a moment before it accepts connections.
    private async Task<NpgsqlConnection> OpenWithRetryAsync(string connectionString, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            var connection = new NpgsqlConnection(connectionString);
            try
            {
                await connection.OpenAsync(ct);
                return connection;
            }
            catch (NpgsqlException ex) when (attempt < 30 && ex is not PostgresException { SqlState: "28P01" or "3D000" })
            {
                await connection.DisposeAsync();
                log.WriteLine($"migrate: database not ready ({ex.Message}), retry {attempt}/30");
                await Task.Delay(TimeSpan.FromSeconds(1), ct);
            }
        }
    }

    private sealed class MigrationFailed(string message) : Exception(message);
}
