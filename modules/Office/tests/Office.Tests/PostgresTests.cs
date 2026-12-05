using Npgsql;
using Platform.Data;

namespace Office.Tests;

public sealed class PostgresTests
{
    static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_app_login_is_not_privileged()
    {
        Assert.SkipWhen(Db.Missing, Db.Why);
        var login = await DatabaseLogin.DescribeAsync(Db.App!, Ct);
        Assert.Equal("office_app", login.Name);
        Assert.False(login.IsPrivileged, login.Describe());
    }

    [Theory]
    [InlineData("CREATE TABLE app_should_not_create (id int)")]
    [InlineData("DROP TABLE assignments")]
    [InlineData("ALTER TABLE people ADD COLUMN salary int")]
    [InlineData("DROP INDEX assignments_one_open_per_asset")]
    [InlineData("TRUNCATE leaves")]
    [InlineData("DELETE FROM schema_migrations")]
    [InlineData("DELETE FROM people")]
    [InlineData("DELETE FROM leaves")]
    [InlineData("DELETE FROM assets")]
    [InlineData("DELETE FROM assignments")]
    [InlineData("CREATE ROLE app_should_not_create")]
    [InlineData("GRANT office_owner TO office_app")]
    [InlineData("ALTER TABLE assignments DISABLE TRIGGER ALL")]
    public async Task The_app_login_cannot_change_schema_roles_or_grants(string sql)
    {
        Assert.SkipWhen(Db.Missing, Db.Why);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => Execute(sql));
        Assert.Contains(ex.SqlState, new[] { PostgresErrorCodes.InsufficientPrivilege, "42501" });
    }

    [Fact]
    public async Task The_database_itself_refuses_a_second_open_assignment()
    {
        Assert.SkipWhen(Db.Missing, Db.Why);
        var (asset, account) = await Seed();
        await Execute($"INSERT INTO assignments (id, asset_id, account, assigned_at) VALUES ('{Guid.CreateVersion7()}', '{asset}', '{account}', now())");
        var ex = await Assert.ThrowsAsync<PostgresException>(() =>
            Execute($"INSERT INTO assignments (id, asset_id, account, assigned_at) VALUES ('{Guid.CreateVersion7()}', '{asset}', '{account}', now())"));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, ex.SqlState);
        Assert.Equal("assignments_one_open_per_asset", ex.ConstraintName);
        await Execute($"UPDATE assignments SET returned_at = now() WHERE asset_id = '{asset}'");
        await Execute($"INSERT INTO assignments (id, asset_id, account, assigned_at) VALUES ('{Guid.CreateVersion7()}', '{asset}', '{account}', now())");
    }

    [Theory]
    [InlineData("'2027-01-02', '2027-01-01', 'holiday', 'pending', NULL, NULL")]
    [InlineData("'2027-01-01', '2028-01-02', 'holiday', 'pending', NULL, NULL")]
    [InlineData("'2027-01-01', '2027-01-01', 'nap', 'pending', NULL, NULL")]
    [InlineData("'2027-01-01', '2027-01-01', 'sick', 'approved', NULL, NULL")]
    [InlineData("'2027-01-01', '2027-01-01', 'sick', 'pending', 'boss', now()")]
    public async Task The_database_itself_checks_leave(string values)
    {
        Assert.SkipWhen(Db.Missing, Db.Why);
        var (_, account) = await Seed();
        var ex = await Assert.ThrowsAsync<PostgresException>(() => Execute(
            $"INSERT INTO leaves (id, account, from_date, to_date, kind, status, decided_by, decided_at, created_at) VALUES ('{Guid.CreateVersion7()}', '{account}', {values}, now())"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, ex.SqlState);
    }

    [Theory]
    [InlineData("bad name", "Ann", "ops", "a@example.org")]
    [InlineData("ann", " Ann", "ops", "a@example.org")]
    [InlineData("ann", "Ann", "", "a@example.org")]
    [InlineData("ann", "Ann", "ops", "not-an-email")]
    public async Task The_database_itself_checks_people(string account, string name, string team, string email)
    {
        Assert.SkipWhen(Db.Missing, Db.Why);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => Execute(
            $"INSERT INTO people (id, account, display_name, team, email, created_at) VALUES ('{Guid.CreateVersion7()}', '{account}', '{name}', '{team}', '{email}', now())"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, ex.SqlState);
    }

    static async Task<(Guid Asset, string Account)> Seed()
    {
        var account = Local.Prefix() + "db";
        var asset = Guid.CreateVersion7();
        await Execute($"INSERT INTO people (id, account, display_name, team, email, created_at) VALUES ('{Guid.CreateVersion7()}', '{account}', 'Db Test', 'ops', 'db@example.org', now())");
        await Execute($"INSERT INTO assets (id, tag, kind, created_at) VALUES ('{asset}', '{account}', 'laptop', now())");
        return (asset, account);
    }

    static async Task Execute(string sql)
    {
        await using var connection = new NpgsqlConnection(Db.App);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Ct);
    }
}
