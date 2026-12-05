using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using Platform.Sql;

namespace Platform.Data;

public static class ModuleDatabase
{
    public const string ServerConnectionStringName = "platform-server";

    public const string SecretKey = Logins.SecretKey;

    public const int MaxPoolSize = Logins.MaxPoolSize;

    public static string AppRole(string database) => Logins.AppRole(database);

    public static string OwnerRole(string database) => Logins.OwnerRole(database);

    public static string AppPassword(string secret, string database) => Logins.AppPassword(secret, database);

    public static string? AppConnectionString(IConfiguration configuration, string database)
    {
        var server = configuration.GetConnectionString(ServerConnectionStringName);
        var secret = configuration[SecretKey];
        if (string.IsNullOrWhiteSpace(server) || string.IsNullOrWhiteSpace(secret))
        {
            return null;
        }

        return Logins.AppConnectionString(server, secret, database);
    }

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
    public static IHostApplicationBuilder CheckModuleLogin(this IHostApplicationBuilder builder, string database, string connectionString)
    {
        builder.Services.AddSingleton(new ModuleLogin(database, connectionString));
        builder.Services.TryAddLoginCheck();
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
public sealed record ModuleLogin(string Database, string ConnectionString);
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
            return HealthCheckResult.Unhealthy($"database unreachable: {ex.GetType().Name}");
        }
    }
}
