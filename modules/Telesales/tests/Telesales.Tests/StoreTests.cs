using Npgsql;
using Platform.Core;
using Platform.Data;
using Telesales.Core;

namespace Telesales.Tests;

public sealed class StoreTests
{
    static CancellationToken Ct => Local.Ct;

    [Fact]
    public async Task Each_write_sends_one_hint_and_a_logged_call_sends_exactly_one()
    {
        var run = Callers.Run();
        var changes = new ChangeLog();
        var ops = await Local.Ops(changes: changes);
        var campaign = (await ops.AddCampaign(Caller.Operator, new CampaignRequest(run + "hints"), Ct)).Value!;
        var lead = (await ops.AddLead(Caller.Operator, new LeadRequest(campaign.Id, "Ann", null, "555 0100"), Ct)).Value!;
        var me = Callers.Agent(run + "ann");
        await ops.Next(me, null, campaign.Id, Ct);
        var before = changes.Seen.Count;
        await ops.Log(me, null, new CallRequest(lead.Id, "callback", 12, "call after lunch", DateTimeOffset.UtcNow.AddHours(2)), Ct);
        await ops.Log(me, null, new CallRequest(lead.Id, "won", 12), Ct);

        Assert.Equal(
            [("telesales", "campaigns", campaign.Id.ToString()), ("telesales", "leads", lead.Id.ToString()), ("telesales", "leads", lead.Id.ToString()), ("telesales", "calls", lead.Id.ToString())],
            changes.Seen);
        Assert.Equal(3, before);
    }

    [Fact]
    public async Task A_due_callback_comes_before_new_leads_and_a_held_lead_comes_back()
    {
        var run = Callers.Run();
        var clock = new SetClock(new DateTimeOffset(2032, 1, 5, 9, 0, 0, TimeSpan.Zero));
        var ops = await Local.Ops(clock, new SeqIds());
        var campaign = (await ops.AddCampaign(Caller.Operator, new CampaignRequest(run + "order"), Ct)).Value!;
        var first = (await ops.AddLead(Caller.Operator, new LeadRequest(campaign.Id, "First", null, "555 0101"), Ct)).Value!;
        var second = (await ops.AddLead(Caller.Operator, new LeadRequest(campaign.Id, "Second", null, "555 0102"), Ct)).Value!;
        var ann = Callers.Agent(run + "ann");
        var bob = Callers.Agent(run + "bob");

        Assert.Equal(first.Id, (await ops.Next(ann, null, campaign.Id, Ct)).Value!.Id);
        Assert.Equal(first.Id, (await ops.Next(ann, null, campaign.Id, Ct)).Value!.Id);
        await ops.Log(ann, null, new CallRequest(first.Id, "callback", 30, null, clock.Now.AddMinutes(30)), Ct);
        Assert.Equal(second.Id, (await ops.Next(bob, null, campaign.Id, Ct)).Value!.Id);
        Assert.Equal(Fault.NotFound, (await ops.Next(ann, null, campaign.Id, Ct)).Errors.Single().Fault);

        clock.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal(second.Id, (await ops.Next(ann, null, campaign.Id, Ct)).Value!.Id);
        Assert.Equal(Fault.Conflict, (await ops.Log(bob, null, new CallRequest(second.Id, "won", 5), Ct)).Errors.Single().Fault);
        clock.Advance(TimeSpan.FromMinutes(20));
        Assert.Equal(first.Id, (await ops.Next(bob, null, campaign.Id, Ct)).Value!.Id);
    }

    [Fact]
    public async Task The_panel_counts_the_days_calls_from_the_database()
    {
        var run = Callers.Run();
        var day = new DateTimeOffset(2033, 7, 1, 0, 0, 0, TimeSpan.Zero).AddDays(Random.Shared.Next(0, 3000));
        var clock = new SetClock(day.AddHours(8));
        var ops = await Local.Ops(clock);
        var campaign = (await ops.AddCampaign(Caller.Operator, new CampaignRequest(run + "panel"), Ct)).Value!;
        var agent = Callers.Agent(run + "ann");
        foreach (var outcome in new[] { "no-answer", "connected", "won", "won" })
        {
            var lead = (await ops.AddLead(Caller.Operator, new LeadRequest(campaign.Id, "L", null, "555 0100"), Ct)).Value!;
            await ops.Next(agent, null, campaign.Id, Ct);
            Assert.True((await ops.Log(agent, null, new CallRequest(lead.Id, outcome, 60), Ct)).Ok);
            clock.Advance(TimeSpan.FromHours(1));
        }

        var panel = (await ops.Panel(Caller.Operator, DateOnly.FromDateTime(day.UtcDateTime), Ct)).Value!;
        var mine = panel.Agents.Single(a => a.Agent == agent.Account);
        Assert.Equal((4L, 3L, 2L, 240L, 0.6667), (mine.Calls, mine.Connects, mine.Wins, mine.TalkSeconds, mine.Conversion));
        Assert.Equal([1L, 1L, 1L, 1L], panel.PerHour.Skip(8).Take(4));
    }

    [Fact]
    public async Task The_app_login_is_not_privileged()
    {
        await Db.Ready();
        var login = await DatabaseLogin.DescribeAsync(Db.App, Ct);
        Assert.False(login.IsPrivileged, login.Describe());
        Assert.Equal("telesales_app", login.Name);
    }

    [Theory]
    [InlineData("CREATE TABLE app_should_not_create (id int)")]
    [InlineData("DROP TABLE leads")]
    [InlineData("ALTER TABLE leads ADD COLUMN sneaky text")]
    [InlineData("CREATE INDEX sneaky ON calls (notes)")]
    [InlineData("DROP TRIGGER acting_audit_append_only ON acting_audit")]
    [InlineData("TRUNCATE calls")]
    [InlineData("CREATE ROLE app_should_not_create")]
    [InlineData("DELETE FROM schema_migrations")]
    [InlineData("UPDATE acting_audit SET actor = 'someone-else'")]
    [InlineData("DELETE FROM acting_audit")]
    public async Task The_app_login_cannot_change_schema_roles_migrations_or_the_audit(string sql)
    {
        var ex = await Assert.ThrowsAsync<PostgresException>(() => Execute(sql));
        Assert.Contains(ex.SqlState, new[] { PostgresErrorCodes.InsufficientPrivilege });
    }

    [Theory]
    [InlineData("INSERT INTO calls (id, lead_id, agent, outcome, duration_seconds, created_at) SELECT gen_random_uuid(), id, 'x', 'connected', -1, now() FROM leads LIMIT 1")]
    [InlineData("INSERT INTO calls (id, lead_id, agent, outcome, duration_seconds, created_at) SELECT gen_random_uuid(), id, 'x', 'maybe', 1, now() FROM leads LIMIT 1")]
    [InlineData("INSERT INTO calls (id, lead_id, agent, outcome, duration_seconds, created_at) SELECT gen_random_uuid(), id, 'x', 'callback', 1, now() FROM leads LIMIT 1")]
    [InlineData("UPDATE leads SET status = 'bogus' WHERE id = (SELECT id FROM leads LIMIT 1)")]
    [InlineData("UPDATE leads SET held_by = 'x' WHERE id = (SELECT id FROM leads LIMIT 1)")]
    public async Task The_database_refuses_rows_that_break_the_rules(string sql)
    {
        var ops = await Local.Ops();
        var campaign = (await ops.AddCampaign(Caller.Operator, new CampaignRequest(Callers.Run() + "checks"), Ct)).Value!;
        Assert.True((await ops.AddLead(Caller.Operator, new LeadRequest(campaign.Id, "Ann", null, "555 0100"), Ct)).Ok);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => Execute(sql));
        Assert.Equal(PostgresErrorCodes.CheckViolation, ex.SqlState);
    }

    [Fact]
    public async Task The_queue_has_a_partial_index()
    {
        var definition = await Db.Scalar("SELECT count(*) FROM pg_indexes WHERE indexname = 'ix_leads_queue' AND indexdef LIKE '%WHERE%status%'");
        Assert.Equal(1, definition);
    }

    static async Task Execute(string sql)
    {
        await Db.Ready();
        await using var connection = new NpgsqlConnection(Db.App);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Ct);
    }
}
