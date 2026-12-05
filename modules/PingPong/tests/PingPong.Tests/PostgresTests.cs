using Microsoft.Extensions.Configuration;
using Npgsql;
using Platform.Data;

namespace PingPong.Tests;

/// <summary>
/// Runs against a real, migrated Postgres as the app login, the way the host connects in production.
/// Skipped unless PLATFORM_TEST_SERVER (host and port) and PLATFORM_DB_SECRET are set; CI's postgres-smoke job sets
/// them after the migrate step. The login is derived exactly as the host derives it.
/// </summary>
public sealed class PostgresTests
{
    private const string Variable = "PLATFORM_TEST_SERVER";
    private static readonly string? AppDb = ModuleDatabase.AppConnectionString(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            [$"ConnectionStrings:{ModuleDatabase.ServerConnectionStringName}"] = Environment.GetEnvironmentVariable(Variable),
            [ModuleDatabase.SecretKey] = Environment.GetEnvironmentVariable(ModuleDatabase.SecretKey),
        }).Build(), "pingpong");

    [Fact]
    public async Task Two_overlapping_first_writes_leave_one_row_and_the_second_fails()
    {
        Assert.SkipWhen(string.IsNullOrEmpty(AppDb), $"{Variable} is not set");
        var grain = new GrainKey($"test-{Guid.NewGuid():N}", Random.Shared.NextInt64());
        try
        {
            await using var first = await OpenAsync();
            await using var tx = await first.BeginTransactionAsync(TestContext.Current.CancellationToken);
            Assert.Equal(1, await WriteFirstStateAsync(first, grain, tx));

            // The second first-write starts while the first is still uncommitted, as a duplicate activation would.
            var second = Task.Run(async () =>
            {
                await using var connection = await OpenAsync();
                return await WriteFirstStateAsync(connection, grain, null);
            });
            await Task.Delay(500, TestContext.Current.CancellationToken);
            await tx.CommitAsync(TestContext.Current.CancellationToken);
            var secondError = await Record.ExceptionAsync(() => second);

            Assert.Equal(1L, await CountRowsAsync(grain));
            var postgresError = Assert.IsType<PostgresException>(secondError);
            Assert.Equal(PostgresErrorCodes.UniqueViolation, postgresError.SqlState);
        }
        finally
        {
            await ExecuteAsync($"DELETE FROM OrleansStorage WHERE ServiceId = '{grain.ServiceId}'");
        }
    }

    [Fact]
    public async Task App_login_is_not_privileged()
    {
        Assert.SkipWhen(string.IsNullOrEmpty(AppDb), $"{Variable} is not set");
        var login = await DatabaseLogin.DescribeAsync(AppDb!, TestContext.Current.CancellationToken);
        Assert.False(login.IsPrivileged, $"{login.Name} should only read and write data: {login}");
    }

    [Theory]
    [InlineData("CREATE TABLE app_should_not_create (id int)")]
    [InlineData("DROP TABLE OrleansStorage")]
    [InlineData("UPDATE OrleansQuery SET QueryText = QueryText WHERE QueryKey = 'WriteToStorageKey'")]
    [InlineData("DELETE FROM schema_migrations")]
    [InlineData("CREATE ROLE app_should_not_create")]
    public async Task App_login_cannot_change_schema_roles_or_the_sql_orleans_runs(string sql)
    {
        Assert.SkipWhen(string.IsNullOrEmpty(AppDb), $"{Variable} is not set");
        var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(sql));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
    }

    private sealed record GrainKey(string ServiceId, long N0);

    private static async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(AppDb);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        return connection;
    }

    // Exactly what Orleans sends for a grain's first write: WriteToStorage with a NULL expected version.
    private static async Task<int?> WriteFirstStateAsync(NpgsqlConnection connection, GrainKey grain, NpgsqlTransaction? tx)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT * FROM WriteToStorage(@hash, @n0, 0, 7, 'test-grain', NULL, @service, NULL, '\\x01'::bytea)", connection, tx);
        cmd.Parameters.AddWithValue("hash", (int)(grain.N0 & 0x7fffffff));
        cmd.Parameters.AddWithValue("n0", grain.N0);
        cmd.Parameters.AddWithValue("service", grain.ServiceId);
        var result = await cmd.ExecuteScalarAsync();
        return result is DBNull or null ? null : (int)result;
    }

    private static async Task<long> CountRowsAsync(GrainKey grain)
    {
        await using var connection = await OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT count(*) FROM OrleansStorage WHERE ServiceId = @service", connection);
        cmd.Parameters.AddWithValue("service", grain.ServiceId);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task ExecuteAsync(string sql)
    {
        await using var connection = await OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, connection);
        await cmd.ExecuteNonQueryAsync();
    }
}
