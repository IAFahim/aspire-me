using System.Collections.Immutable;
using Directory.Core;
using Npgsql;
using NpgsqlTypes;
using Platform.Core;

namespace Directory.Postgres;

public sealed partial class DirectoryStore
{
    const string MemberRows = """
        SELECT m.group_id, g.name, g.ou, u.id, 'user', u.account, u.ou FROM memberships m JOIN groups g ON g.id = m.group_id JOIN users u ON u.id = m.member_user
        UNION ALL
        SELECT m.group_id, g.name, g.ou, s.id, 'group', s.name, s.ou FROM memberships m JOIN groups g ON g.id = m.group_id JOIN groups s ON s.id = m.member_group
        """;

    public async Task<ImmutableArray<Group>> Groups(CancellationToken ct)
    {
        await using var command = source.CreateCommand("SELECT " + GroupColumns + " FROM groups ORDER BY created_at, id");
        return await command.List(ReadGroup, ct);
    }

    public async Task<Group?> Group(string name, CancellationToken ct)
    {
        await using var command = source.CreateCommand("SELECT " + GroupColumns + " FROM groups WHERE name = @name");
        return await command.Text("name", name).One(ReadGroup, ct);
    }

    public async Task<ImmutableArray<Member>> Members(Guid group, CancellationToken ct)
    {
        await using var command = source.CreateCommand("SELECT * FROM (" + MemberRows + ") m WHERE m.group_id = @group ORDER BY 5 DESC, 6");
        return [.. (await command.Id("group", group).List(ReadGroupMember, ct)).Select(m => m.Member)];
    }

    public async Task<ImmutableArray<GroupMember>> AllMembers(CancellationToken ct)
    {
        await using var command = source.CreateCommand("SELECT * FROM (" + MemberRows + ") m ORDER BY 2, 5 DESC, 6");
        return await command.List(ReadGroupMember, ct);
    }

    public Task<Result<Group>> AddGroup(Group group, AuditEntry audit, CancellationToken ct) => Audited(audit, async (connection, tx) =>
    {
        await using var command = new NpgsqlCommand(
            "INSERT INTO groups (id, name, ou, description, created_at) VALUES (@id, @name, @ou, @description, @at)", connection, tx);
        await command.Id("id", group.Id).Text("name", group.Name).Text("ou", group.Ou).Text("description", group.Description).At("at", group.CreatedAt)
            .ExecuteNonQueryAsync(ct);
        return (Result<Group>)group;
    }, ct);

    public Task<Result<Done>> AddMember(Guid group, Member member, Func<ImmutableArray<Edge>, Error?> check, AuditEntry audit, CancellationToken ct) =>
        Audited(audit, async (connection, tx) =>
        {
            await using (var lockCommand = new NpgsqlCommand("SELECT pg_advisory_xact_lock(@key)", connection, tx))
            {
                await lockCommand.With("key", NpgsqlDbType.Bigint, MembershipLock).ExecuteNonQueryAsync(ct);
            }

            return check(await Upward(connection, tx, group, ct)) is { } refused ? refused : await InsertMember(connection, tx, group, member, audit.At, ct);
        }, ct);

    public Task<Result<Done>> RemoveMember(Guid group, Guid member, AuditEntry audit, CancellationToken ct) => Audited(audit, async (connection, tx) =>
    {
        await using var command = new NpgsqlCommand("DELETE FROM memberships WHERE group_id = @group AND member_id = @member", connection, tx);
        var removed = await command.Id("group", group).Id("member", member).ExecuteNonQueryAsync(ct);
        return removed == 1 ? new Done() : (Result<Done>)Errors.NotFound("member", "Not a member of that group.");
    }, ct);

    public async Task<ImmutableArray<Edge>> Upward(Guid start, CancellationToken ct)
    {
        await using var connection = await source.OpenConnectionAsync(ct);
        return await Upward(connection, null, start, ct);
    }

    public async Task<ImmutableArray<Grant>> Grants(ImmutableArray<Guid> groups, CancellationToken ct)
    {
        await using var command = source.CreateCommand("SELECT group_id, role FROM grants WHERE group_id = ANY(@groups) ORDER BY role");
        return await command.With("groups", NpgsqlDbType.Array | NpgsqlDbType.Uuid, groups.ToArray()).List(r => new Grant(r.GetGuid(0), r.GetString(1)), ct);
    }

    public Task<Result<Done>> Grant(Guid group, string role, AuditEntry audit, CancellationToken ct) => Audited(audit, async (connection, tx) =>
    {
        await using var command = new NpgsqlCommand(
            "INSERT INTO grants (group_id, role, created_at) VALUES (@group, @role, @at) ON CONFLICT DO NOTHING", connection, tx);
        await command.Id("group", group).Text("role", role).At("at", audit.At).ExecuteNonQueryAsync(ct);
        return (Result<Done>)new Done();
    }, ct);

    public Task<Result<Done>> Revoke(Guid group, string role, AuditEntry audit, CancellationToken ct) => Audited(audit, async (connection, tx) =>
    {
        await using var command = new NpgsqlCommand("DELETE FROM grants WHERE group_id = @group AND role = @role", connection, tx);
        var removed = await command.Id("group", group).Text("role", role).ExecuteNonQueryAsync(ct);
        return removed == 1 ? new Done() : (Result<Done>)Errors.NotFound("role", "That group does not hold that role.");
    }, ct);

    static async Task<ImmutableArray<Edge>> Upward(NpgsqlConnection connection, NpgsqlTransaction? tx, Guid start, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("""
            WITH RECURSIVE up (member_id, group_id) AS (
                SELECT member_id, group_id FROM memberships WHERE member_id = @start
                UNION
                SELECT m.member_id, m.group_id FROM memberships m JOIN up ON m.member_id = up.group_id)
            SELECT up.member_id, up.group_id, g.name FROM up JOIN groups g ON g.id = up.group_id
            """, connection, tx);
        return await command.Id("start", start).List(r => new Edge(r.GetGuid(0), r.GetGuid(1), r.GetString(2)), ct);
    }

    static async Task<Result<Done>> InsertMember(NpgsqlConnection connection, NpgsqlTransaction tx, Guid group, Member member, DateTimeOffset at, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO memberships (group_id, member_user, member_group, created_at)
            VALUES (@group, CASE WHEN @kind = 'user' THEN @member END, CASE WHEN @kind = 'group' THEN @member END, @at)
            ON CONFLICT DO NOTHING
            """, connection, tx);
        await command.Id("group", group).Id("member", member.Id).Text("kind", member.Kind).At("at", at).ExecuteNonQueryAsync(ct);
        return new Done();
    }

    static Group ReadGroup(NpgsqlDataReader r) =>
        new(r.GetGuid(0), r.GetString(1), r.GetString(2), Dn.Of(r.GetString(1), r.GetString(2)), r.GetString(3), r.Time(4));

    static GroupMember ReadGroupMember(NpgsqlDataReader r) =>
        new(r.GetString(1), Dn.Of(r.GetString(1), r.GetString(2)), new Member(r.GetGuid(3), r.GetString(4), r.GetString(5), Dn.Of(r.GetString(5), r.GetString(6))));
}
