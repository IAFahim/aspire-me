using System.Diagnostics;
using Npgsql;

// One-shot migrate step, and the only thing that ever connects with the Postgres admin login.
//
//  1. Roles (idempotent): pingpong_owner (NOLOGIN) owns the database and every object in it;
//     pingpong_app (LOGIN) is what the host connects as. Objects an older version created as the
//     admin are handed to pingpong_owner.
//  2. As pingpong_owner: applies db/migrations/*.sql in file-name order, each once, each in its own
//     transaction, recorded in schema_migrations.
//  3. Grants pingpong_app read/write on the data and nothing else: no DDL, no writes to the SQL text
//     Orleans runs (OrleansQuery), no writes to schema_migrations.
//
// A Postgres advisory lock makes a second concurrent run wait instead of applying the same file twice.
// Exits 0 on success.
//
// Admin connection string: ConnectionStrings__pingpong-admin-db (what Aspire injects) or the first argument.
// App password: PINGPONG_APP_PASSWORD. Required the first time (to create pingpong_app); when set later it
// resets the password, so rotating it is "change the value, run migrate, restart the host".

const string ConnectionStringVariable = "ConnectionStrings__pingpong-admin-db";
const string AppPasswordVariable = "PINGPONG_APP_PASSWORD";
const string OwnerRole = "pingpong_owner";
const string AppRole = "pingpong_app";
const long AdvisoryLockKey = 0x50494E47504F4E47; // "PINGPONG"

var connectionString = args.FirstOrDefault() ?? Environment.GetEnvironmentVariable(ConnectionStringVariable);
if (string.IsNullOrWhiteSpace(connectionString))
{
    Console.Error.WriteLine($"migrate: set {ConnectionStringVariable} or pass the admin connection string as the first argument.");
    return 2;
}

var appPassword = Environment.GetEnvironmentVariable(AppPasswordVariable);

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
    if (!await EnsureRolesAsync(connection, appPassword))
    {
        Console.Error.WriteLine($"migrate: role {AppRole} does not exist yet; set {AppPasswordVariable} to create it.");
        return 2;
    }

    // Everything from here on is created by, and owned by, the owner role rather than the admin login.
    await Execute(connection, $"SET ROLE {OwnerRole}");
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
        try
        {
            await using var cmd = new NpgsqlCommand(await File.ReadAllTextAsync(file), connection, tx);
            await cmd.ExecuteNonQueryAsync();
        }
        catch (PostgresException ex)
        {
            Console.Error.WriteLine($"migrate: {name} failed, nothing from it was applied: {ex.MessageText}");
            return 1;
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

    await GrantAppAsync(connection);
    Console.WriteLine($"migrate: done, {appliedNow} applied, {files.Count - appliedNow} already up to date");
    return 0;
}
finally
{
    await Execute(connection, "RESET ROLE");
    await Execute(connection, $"SELECT pg_advisory_unlock({AdvisoryLockKey})");
}

// Creates the roles, hands the database (and, from Postgres 15, its public schema) to the owner role, and
// moves anything the admin login still owns in the public schema over to it. Safe to run every time.
static async Task<bool> EnsureRolesAsync(NpgsqlConnection connection, string? appPassword)
{
    // The password goes in as a bound parameter and is quoted by Postgres itself (format %L), never spliced into SQL here.
    await using (var cmd = new NpgsqlCommand("SELECT set_config('pingpong.app_password', @password, false)", connection))
    {
        cmd.Parameters.AddWithValue("password", appPassword ?? "");
        await cmd.ExecuteNonQueryAsync();
    }

    try
    {
        await using (var check = new NpgsqlCommand($"SELECT EXISTS (SELECT FROM pg_roles WHERE rolname = '{AppRole}')", connection))
        {
            if (!(bool)(await check.ExecuteScalarAsync())! && string.IsNullOrEmpty(appPassword))
            {
                return false;
            }
        }

        await Execute(connection, $$"""
            DO $$
            BEGIN
                IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = '{{OwnerRole}}') THEN
                    CREATE ROLE {{OwnerRole}} NOLOGIN;
                END IF;
                IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = '{{AppRole}}') THEN
                    CREATE ROLE {{AppRole}} LOGIN;
                END IF;
                -- Spelled out so a hand-made role of the same name cannot keep extra powers.
                ALTER ROLE {{AppRole}} WITH LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS NOINHERIT;
                IF current_setting('pingpong.app_password') <> '' THEN
                    EXECUTE format('ALTER ROLE {{AppRole}} WITH PASSWORD %L', current_setting('pingpong.app_password'));
                END IF;
            END
            $$
            """);
    }
    finally
    {
        await Execute(connection, "RESET pingpong.app_password");
    }

    // Lets the admin SET ROLE to the owner. Needed on managed Postgres, where the admin is not a superuser.
    await Execute(connection, $"GRANT {OwnerRole} TO CURRENT_USER");

    await Execute(connection, $$"""
        DO $$
        DECLARE
            obj record;
        BEGIN
            EXECUTE format('ALTER DATABASE %I OWNER TO {{OwnerRole}}', current_database());
            -- New databases let every role connect; only the app (and the owner, by owning it) may.
            EXECUTE format('REVOKE ALL ON DATABASE %I FROM PUBLIC', current_database());
            EXECUTE format('GRANT CONNECT ON DATABASE %I TO {{AppRole}}', current_database());
            -- Already the default from Postgres 15; repeated so the app can never create objects.
            REVOKE CREATE ON SCHEMA public FROM PUBLIC;

            -- Tables first: moving a table also moves the sequences it owns. Extension members stay as they are.
            FOR obj IN
                SELECT c.oid::regclass AS name, c.relkind
                FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
                WHERE n.nspname = 'public' AND c.relkind IN ('r', 'p', 'v', 'm', 'f')
                  AND c.relowner <> '{{OwnerRole}}'::regrole
                  AND NOT EXISTS (SELECT FROM pg_depend d WHERE d.classid = 'pg_class'::regclass AND d.objid = c.oid AND d.deptype = 'e')
            LOOP
                EXECUTE format('ALTER %s %s OWNER TO {{OwnerRole}}',
                    CASE obj.relkind WHEN 'v' THEN 'VIEW' WHEN 'm' THEN 'MATERIALIZED VIEW' WHEN 'f' THEN 'FOREIGN TABLE' ELSE 'TABLE' END,
                    obj.name);
            END LOOP;

            FOR obj IN
                SELECT c.oid::regclass AS name
                FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
                WHERE n.nspname = 'public' AND c.relkind = 'S' AND c.relowner <> '{{OwnerRole}}'::regrole
                  AND NOT EXISTS (SELECT FROM pg_depend d WHERE d.classid = 'pg_class'::regclass AND d.objid = c.oid AND d.deptype = 'e')
            LOOP
                EXECUTE format('ALTER SEQUENCE %s OWNER TO {{OwnerRole}}', obj.name);
            END LOOP;

            FOR obj IN
                SELECT p.oid::regprocedure AS signature, p.prokind
                FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
                WHERE n.nspname = 'public' AND p.proowner <> '{{OwnerRole}}'::regrole
                  AND NOT EXISTS (SELECT FROM pg_depend d WHERE d.classid = 'pg_proc'::regclass AND d.objid = p.oid AND d.deptype = 'e')
            LOOP
                EXECUTE format('ALTER %s %s OWNER TO {{OwnerRole}}',
                    CASE obj.prokind WHEN 'p' THEN 'PROCEDURE' WHEN 'a' THEN 'AGGREGATE' ELSE 'FUNCTION' END,
                    obj.signature);
            END LOOP;
        END
        $$
        """);

    return true;
}

// Re-applied on every run, so tables added by later migrations are covered without a grant line in each file.
static async Task GrantAppAsync(NpgsqlConnection connection)
{
    await Execute(connection, $"""
        GRANT USAGE ON SCHEMA public TO {AppRole};
        GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO {AppRole};
        GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO {AppRole};
        GRANT EXECUTE ON ALL FUNCTIONS IN SCHEMA public TO {AppRole};
        -- OrleansQuery holds the SQL text the silo executes, so the app may read it but never change it.
        REVOKE INSERT, UPDATE, DELETE ON OrleansQuery, schema_migrations FROM {AppRole};
        """);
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
