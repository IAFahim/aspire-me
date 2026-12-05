using System.Collections.Immutable;
using CsCheck;
using Directory.Core;
using Npgsql;
using Platform.Core;
using Platform.Data;

namespace Directory.Tests;

public sealed class PostgresTests
{
    static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    static async Task<int> Execute(string sql)
    {
        await using var connection = new NpgsqlConnection(Env.App);
        await connection.OpenAsync(Env.Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteNonQueryAsync(Env.Ct);
    }

    static AuditEntry Note(string action, string subject) => new(Guid.CreateVersion7(), DateTimeOffset.UtcNow, "test", action, subject, true);

    static async Task<User> NewUser(Directory.Postgres.DirectoryStore store, string account)
    {
        var user = new User(Guid.CreateVersion7(), account, account, null, "", Dn.Of(account, ""), true, null, DateTimeOffset.UtcNow);
        var added = await store.AddUser(user, new PasswordHash(600_000, [.. new byte[16]], [.. new byte[32]]), Note("user.create", account), Env.Ct);
        Assert.True(added.Ok);
        return user;
    }

    [Fact]
    public async Task App_login_is_not_privileged()
    {
        Assert.SkipWhen(Env.Missing, Env.Why);
        await Env.Migrate();
        var login = await DatabaseLogin.DescribeAsync(Env.App, Env.Ct);
        Assert.False(login.IsPrivileged, login.ToString());
    }

    [Theory]
    [InlineData("CREATE TABLE app_should_not_create (id int)")]
    [InlineData("ALTER TABLE users ADD COLUMN sneaky int")]
    [InlineData("DROP TABLE memberships")]
    [InlineData("CREATE SCHEMA sneaky")]
    [InlineData("CREATE TABLE audit.sneaky (id int)")]
    [InlineData("UPDATE audit.events SET ok = NOT ok")]
    [InlineData("DELETE FROM audit.events")]
    [InlineData("TRUNCATE audit.events")]
    [InlineData("DELETE FROM schema_migrations")]
    [InlineData("CREATE ROLE app_should_not_create")]
    public async Task App_login_cannot_change_schema_or_rewrite_the_audit_log(string sql)
    {
        Assert.SkipWhen(Env.Missing, Env.Why);
        await Env.Migrate();
        var ex = await Assert.ThrowsAsync<PostgresException>(() => Execute(sql));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
    }

    [Fact]
    public async Task App_login_can_add_to_and_read_the_audit_log()
    {
        Assert.SkipWhen(Env.Missing, Env.Why);
        await Env.Migrate();
        var store = Env.Store();
        var subject = Env.Prefix("audit");
        await store.Audit(Note("test.note", subject), Env.Ct);
        Assert.Contains(await store.AuditLog(50, Env.Ct), e => e.Subject == subject);
    }

    [Fact]
    public async Task Lockout_in_sql_follows_the_core_state_machine()
    {
        Assert.SkipWhen(Env.Missing, Env.Why);
        await Env.Migrate();
        var store = Env.Store();
        await CoreProperties.Attempts.SampleAsync(async steps =>
        {
            var user = await NewUser(store, Env.Prefix("l"));
            var state = LockState.Clear;
            var now = Start;
            foreach (var (ok, seconds) in steps)
            {
                now = now.AddSeconds(seconds);
                var attempt = await store.Attempt(user.Id, ok, now, Env.Ct);
                Assert.Equal(!Lockout.IsLocked(state, now), attempt.Counted);
                state = Lockout.Next(state, ok, now);
                Assert.Equal(state, attempt.State);
            }
        }, iter: 25, threads: 4);
    }

    [Fact]
    public async Task Unlock_clears_the_lock_and_the_failures()
    {
        Assert.SkipWhen(Env.Missing, Env.Why);
        await Env.Migrate();
        var store = Env.Store();
        var user = await NewUser(store, Env.Prefix("u"));
        for (var i = 0; i < Lockout.Threshold; i++)
        {
            await store.Attempt(user.Id, false, DateTimeOffset.UtcNow, Env.Ct);
        }

        Assert.NotNull((await store.User(user.Account, Env.Ct))!.LockedUntil);
        var unlocked = await store.Unlock(user.Account, Note("user.unlock", user.Account), Env.Ct);
        Assert.True(unlocked.Ok);
        Assert.Null(unlocked.Value!.LockedUntil);
        Assert.Equal(LockState.Clear, (await store.Credential(user.Account, Env.Ct))!.Lock);
    }

    [Fact]
    public async Task Two_writers_closing_a_loop_at_once_leave_exactly_one_edge()
    {
        Assert.SkipWhen(Env.Missing, Env.Why);
        await Env.Migrate();
        var ops = Env.Ops(Env.Store());
        for (var round = 0; round < 10; round++)
        {
            var a = Env.Prefix("ga");
            var b = Env.Prefix("gb");
            Assert.True((await ops.CreateGroup(Caller.Operator, new NewGroup(a), Env.Ct)).Ok);
            Assert.True((await ops.CreateGroup(Caller.Operator, new NewGroup(b), Env.Ct)).Ok);
            var both = await Task.WhenAll(
                Task.Run(() => ops.AddMember(Caller.Operator, a, new NewMember(Names.GroupKind, b), Env.Ct)),
                Task.Run(() => ops.AddMember(Caller.Operator, b, new NewMember(Names.GroupKind, a), Env.Ct)));
            Assert.Single(both, r => r.Ok);
            Assert.Equal("cycle", Assert.Single(both, r => !r.Ok).Errors.Single().Code);
        }
    }

    [Fact]
    public async Task Changes_write_an_audit_row_in_the_same_transaction_and_failed_sign_ins_are_audited()
    {
        Assert.SkipWhen(Env.Missing, Env.Why);
        await Env.Migrate();
        var store = Env.Store();
        var ops = Env.Ops(store);
        var group = Env.Prefix("g");
        var account = Env.Prefix("a");
        Assert.True((await ops.CreateGroup(Caller.Operator, new NewGroup(group), Env.Ct)).Ok);
        Assert.False((await ops.CreateGroup(Caller.Operator, new NewGroup(group), Env.Ct)).Ok);
        Assert.False(await ops.SignIn(account, "wrong-password", Env.Ct));
        var log = await store.AuditLog(200, Env.Ct);
        Assert.Single(log, e => e.Subject == group && e.Action == "group.create");
        Assert.Contains(log, e => e.Action == Audit.SignIn && e.Subject == account && !e.Ok);
    }

    [Fact]
    public async Task Removing_an_ou_that_still_holds_something_is_refused()
    {
        Assert.SkipWhen(Env.Missing, Env.Why);
        await Env.Migrate();
        var ops = Env.Ops(Env.Store());
        var ou = Env.Prefix("o");
        Assert.True((await ops.CreateOu(Caller.Operator, new NewOu(ou), Env.Ct)).Ok);
        Assert.True((await ops.CreateGroup(Caller.Operator, new NewGroup(Env.Prefix("g"), ou), Env.Ct)).Ok);
        var removed = await ops.RemoveOu(Caller.Operator, ou, Env.Ct);
        Assert.Equal(Fault.Conflict, removed.Errors.Single().Fault);
        ImmutableArray<string> paths = [.. (await ops.Ous(Caller.Operator, Env.Ct)).Value!.Items.Select(o => o.Path)];
        Assert.Contains(ou, paths);
    }
}
