using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Platform.Data;

/// <summary>
/// Every module database follows one rule set (docs/ARCHITECTURE.md section 5, docs/services/PLAN.md section 4):
/// database <c>&lt;m&gt;</c>, login <c>&lt;m&gt;_app</c> whose password is derived from one platform secret, pool max 4,
/// min 0. The host is given the server address and the secret, never the admin login.
/// </summary>
public static class ModuleDatabase
{
    /// <summary>Server address only (host and port). Aspire and Compose fill it in.</summary>
    public const string ServerConnectionStringName = "platform-server";

    /// <summary>The one secret every module login's password is derived from. Migrate and host must agree.</summary>
    public const string SecretKey = "PLATFORM_DB_SECRET";

    /// <summary>Most connections one module may hold. Postgres max_connections is sized from this (about 4 x databases + 10).</summary>
    public const int MaxPoolSize = 4;

    public static string AppRole(string database) => $"{database}_app";

    public static string OwnerRole(string database) => $"{database}_owner";

    /// <summary>HMAC-SHA256(secret, "login:" + database), hex. Deterministic, so nothing per module has to be stored.</summary>
    public static string AppPassword(string secret, string database) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes("login:" + database)));

    /// <summary>The app connection string for <paramref name="database"/>, or null when Postgres is not configured.</summary>
    public static string? AppConnectionString(IConfiguration configuration, string database)
    {
        var server = configuration.GetConnectionString(ServerConnectionStringName);
        var secret = configuration[SecretKey];
        if (string.IsNullOrWhiteSpace(server) || string.IsNullOrWhiteSpace(secret))
        {
            return null;
        }

        var builder = new NpgsqlConnectionStringBuilder(server)
        {
            Database = database,
            Username = AppRole(database),
            Password = AppPassword(secret, database),
            MaxPoolSize = MaxPoolSize,
            MinPoolSize = 0,
        };

        // GSS (Kerberos) is tried by default and logs "Cannot load library libgssapi_krb5" on every connection in
        // the slim .NET images. Off unless the server string asks for it.
        if (!server.Contains("Gss Encryption Mode", StringComparison.OrdinalIgnoreCase))
        {
            builder.GssEncryptionMode = GssEncryptionMode.Disable;
        }

        return builder.ConnectionString;
    }

    /// <summary>
    /// Registers the module's own database type, an <c>internal sealed</c> class no other module can name, built over
    /// an <see cref="NpgsqlDataSource"/> on the module's database. There is no key string another module could type.
    /// Outside Development the host refuses to start if the login could change the schema or other roles.
    /// </summary>
    public static IHostApplicationBuilder UseModuleDatabase<TDb>(
        this IHostApplicationBuilder builder, string database, Func<NpgsqlDataSource, TDb> create) where TDb : class
    {
        var connectionString = AppConnectionString(builder.Configuration, database)
            ?? throw new InvalidOperationException(
                $"Module database '{database}' needs Postgres: set ConnectionStrings__{ServerConnectionStringName} " +
                $"(host and port) and {SecretKey}, and run Platform.Migrate first. Under Aspire both are set for you.");

        builder.CheckModuleLogin(database, connectionString);
        builder.Services.AddSingleton(_ => create(NpgsqlDataSource.Create(connectionString)));
        return builder;
    }

    /// <summary>Records a login the startup check should verify, for databases a module reaches some other way (Orleans).</summary>
    public static IHostApplicationBuilder CheckModuleLogin(this IHostApplicationBuilder builder, string database, string connectionString)
    {
        builder.Services.AddSingleton(new ModuleLogin(database, connectionString));
        builder.Services.TryAddLoginCheck();
        // /health turns unhealthy while this database is unreachable, and healthy again when it is back.
        builder.Services.AddHealthChecks().AddCheck($"db-{database}", new PostgresHealthCheck(connectionString), tags: ["db"]);
        return builder;
    }

    private static void TryAddLoginCheck(this IServiceCollection services)
    {
        if (!services.Any(s => s.ImplementationType == typeof(LeastPrivilegeCheck)))
        {
            services.AddHostedService<LeastPrivilegeCheck>();
        }
    }
}

/// <summary>A database and the connection string the host uses for it.</summary>
public sealed record ModuleLogin(string Database, string ConnectionString);

/// <summary>What a Postgres login may do, as far as the startup check cares.</summary>
public sealed record DatabaseLogin(string Name, bool IsSuperuser, bool CanCreateRoles, bool CanCreateDatabases, bool OwnsDatabase)
{
    public bool IsPrivileged => IsSuperuser || CanCreateRoles || CanCreateDatabases || OwnsDatabase;

    public static async Task<DatabaseLogin> DescribeAsync(string connectionString, CancellationToken ct = default)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            SELECT r.rolname, r.rolsuper, r.rolcreaterole, r.rolcreatedb, pg_has_role(current_user, d.datdba, 'USAGE')
            FROM pg_roles r, pg_database d
            WHERE r.rolname = current_user AND d.datname = current_database()
            """, connection);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        await reader.ReadAsync(ct);
        return new DatabaseLogin(reader.GetString(0), reader.GetBoolean(1), reader.GetBoolean(2), reader.GetBoolean(3), reader.GetBoolean(4));
    }

    public string Describe()
    {
        var powers = new[]
        {
            IsSuperuser ? "is a superuser" : null,
            CanCreateRoles ? "can create roles" : null,
            CanCreateDatabases ? "can create databases" : null,
            OwnsDatabase ? "owns the database" : null,
        }.Where(p => p is not null);
        return string.Join(" and ", powers);
    }
}

/// <summary>
/// Refuses to run a module as a login that could change the schema or other roles. Only Platform.Migrate uses the
/// admin login. Costs one query per database at startup, so it runs where it matters: outside Development.
/// </summary>
internal sealed class LeastPrivilegeCheck(
    IEnumerable<ModuleLogin> logins, IHostEnvironment environment, IConfiguration configuration, ILogger<LeastPrivilegeCheck> logger)
    : IHostedService
{
    public const string OverrideKey = "Platform:AllowPrivilegedDatabaseLogin";

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (environment.IsDevelopment() || bool.TryParse(configuration[OverrideKey], out var allowed) && allowed)
        {
            return;
        }

        foreach (var login in logins.DistinctBy(l => l.Database))
        {
            var described = await DatabaseLogin.DescribeAsync(login.ConnectionString, cancellationToken);
            if (described.IsPrivileged)
            {
                throw new InvalidOperationException(
                    $"Refusing to start in '{environment.EnvironmentName}': database '{login.Database}' is reached as Postgres role " +
                    $"'{described.Name}', which {described.Describe()}. Use the {ModuleDatabase.AppRole(login.Database)} login Platform.Migrate creates, " +
                    $"or set {OverrideKey.Replace(":", "__")}=true to accept the risk for this run.");
            }

            logger.LogInformation("Database {Database}: connected as least-privilege role {Role}", login.Database, described.Name);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>One round trip, two seconds at most. Opens its own connection, so a full module pool cannot hide an outage.</summary>
internal sealed class PostgresHealthCheck(string connectionString) : IHealthCheck
{
    private readonly string _connectionString = new NpgsqlConnectionStringBuilder(connectionString)
    {
        Pooling = false,
        Timeout = 2,
        CommandTimeout = 2,
    }.ConnectionString;

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var cmd = new NpgsqlCommand("SELECT 1", connection);
            await cmd.ExecuteScalarAsync(cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (Exception ex) when (ex is NpgsqlException or TimeoutException or OperationCanceledException)
        {
            // The message only: no connection string, no password.
            return HealthCheckResult.Unhealthy($"database unreachable: {ex.GetType().Name}");
        }
    }
}
