using Npgsql;
using Platform.Data;
using Platform.Migrate;

namespace Platform.Tests;

public sealed class MigrateTests
{
    private static readonly string? Admin = Environment.GetEnvironmentVariable("PLATFORM_TEST_ADMIN");
    private static readonly string? Secret = Environment.GetEnvironmentVariable(ModuleDatabase.SecretKey);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_second_run_applies_nothing_and_succeeds()
    {
        Assert.SkipWhen(string.IsNullOrEmpty(Admin) || string.IsNullOrEmpty(Secret), "PLATFORM_TEST_ADMIN or PLATFORM_DB_SECRET is not set");
        var log = new StringWriter();
        Assert.Equal(0, await new Migrator(Admin!, Secret!, log).RunAsync(MigrationSet.Load(), Ct));
        Assert.Equal(0, await new Migrator(Admin!, Secret!, log).RunAsync(MigrationSet.Load(), Ct));
        Assert.EndsWith("0 files applied", log.ToString().TrimEnd().Split('\n')[^1]);
    }

    [Fact]
    public async Task Each_app_login_reaches_its_own_database_and_no_other()
    {
        Assert.SkipWhen(string.IsNullOrEmpty(Admin) || string.IsNullOrEmpty(Secret), "PLATFORM_TEST_ADMIN or PLATFORM_DB_SECRET is not set");
        Assert.Equal(0, await new Migrator(Admin!, Secret!, TextWriter.Null).RunAsync(MigrationSet.Load(), Ct));
        var databases = MigrationSet.Load().Select(d => d.Database).ToList();

        foreach (var login in databases)
        {
            foreach (var target in databases)
            {
                var cs = new NpgsqlConnectionStringBuilder(Admin)
                {
                    Database = target,
                    Username = ModuleDatabase.AppRole(login),
                    Password = ModuleDatabase.AppPassword(Secret!, login),
                    Pooling = false,
                    GssEncryptionMode = GssEncryptionMode.Disable,
                }.ConnectionString;

                if (login == target)
                {
                    var described = await DatabaseLogin.DescribeAsync(cs, Ct);
                    Assert.False(described.IsPrivileged, $"{described.Name}: {described.Describe()}");
                }
                else
                {
                    var ex = await Assert.ThrowsAsync<PostgresException>(() => DatabaseLogin.DescribeAsync(cs, Ct));
                    Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
                }
            }
        }
    }

    [Fact]
    public async Task A_migration_that_revokes_keeps_its_revoke_on_every_later_run()
    {
        Assert.SkipWhen(string.IsNullOrEmpty(Admin) || string.IsNullOrEmpty(Secret), "PLATFORM_TEST_ADMIN or PLATFORM_DB_SECRET is not set");
        const string database = "grantcheck";
        DatabaseMigrations[] set =
        [
            new(database, [new("0001_ledger.sql", "CREATE TABLE ledger (id int PRIMARY KEY); CREATE TABLE notes (id int PRIMARY KEY); REVOKE DELETE ON ledger FROM grantcheck_app;")]),
        ];

        Assert.Equal(0, await new Migrator(Admin!, Secret!, TextWriter.Null).RunAsync(set, Ct));
        Assert.Equal(0, await new Migrator(Admin!, Secret!, TextWriter.Null).RunAsync(set, Ct));

        await using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(Admin) { Database = database, Pooling = false }.ConnectionString);
        await connection.OpenAsync(Ct);
        const string sql = "SELECT has_table_privilege('grantcheck_app', 'ledger', 'DELETE'), has_table_privilege('grantcheck_app', 'ledger', 'INSERT'), has_table_privilege('grantcheck_app', 'notes', 'DELETE')";
        await using var cmd = new NpgsqlCommand(sql, connection);
        await using var reader = await cmd.ExecuteReaderAsync(Ct);
        Assert.True(await reader.ReadAsync(Ct));
        Assert.Equal((false, true, true), (reader.GetBoolean(0), reader.GetBoolean(1), reader.GetBoolean(2)));
    }
}
