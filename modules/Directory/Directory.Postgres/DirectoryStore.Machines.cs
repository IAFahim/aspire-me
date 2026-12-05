using System.Collections.Immutable;
using Directory.Core;
using Npgsql;
using NpgsqlTypes;
using Platform.Core;

namespace Directory.Postgres;

public sealed record TokenRow(string Account, string Label, DateTimeOffset Expires);

public sealed partial class DirectoryStore
{
    const string PolicyQuery = """
        SELECT p.id, p.name, p.min_password_length, p.screen_lock_minutes, p.usb_storage, p.wallpaper, p.apps, p.created_at,
               coalesce(array_agg(l.ou ORDER BY l.created_at, l.id) FILTER (WHERE l.id IS NOT NULL), '{}')
        FROM policies p LEFT JOIN policy_links l ON l.policy_id = p.id
        WHERE @name::text IS NULL OR p.name = @name
        GROUP BY p.id ORDER BY p.created_at, p.id
        """;

    public async Task<ImmutableArray<Computer>> Computers(CancellationToken ct)
    {
        await using var command = source.CreateCommand("SELECT " + ComputerColumns + " FROM computers ORDER BY joined_at, id");
        return await command.List(ReadComputer, ct);
    }

    public async Task<Machine?> Machine(string name, CancellationToken ct)
    {
        await using var command = source.CreateCommand("SELECT " + ComputerColumns + ", secret_digest FROM computers WHERE name = @name");
        return await command.Text("name", name).One(r => new Machine(ReadComputer(r), r.GetString(7)), ct);
    }

    public Task<Result<Computer>> AddComputer(Computer computer, string secretDigest, AuditEntry audit, CancellationToken ct) => Audited(audit, async (connection, tx) =>
    {
        await using var command = new NpgsqlCommand(
            "INSERT INTO computers (id, name, os, ou, secret_digest, joined_at) VALUES (@id, @name, @os, @ou, @digest, @at)", connection, tx);
        await command.Id("id", computer.Id).Text("name", computer.Name).Text("os", computer.Os).Text("ou", computer.Ou).Text("digest", secretDigest)
            .At("at", computer.JoinedAt).ExecuteNonQueryAsync(ct);
        return (Result<Computer>)computer;
    }, ct);

    public async Task RecordLogon(Guid computer, string account, DateTimeOffset at, CancellationToken ct)
    {
        await using var command = source.CreateCommand("UPDATE computers SET last_logon = @at, last_user = @account WHERE id = @id");
        await command.Id("id", computer).Text("account", account).At("at", at).ExecuteNonQueryAsync(ct);
    }

    public async Task<ImmutableArray<Policy>> Policies(CancellationToken ct)
    {
        await using var command = source.CreateCommand(PolicyQuery);
        return await command.Text("name", null).List(ReadPolicy, ct);
    }

    public Task<Result<Policy>> PutPolicy(Policy policy, AuditEntry audit, CancellationToken ct) => Audited(audit, async (connection, tx) =>
    {
        await using (var upsert = new NpgsqlCommand("""
            INSERT INTO policies (id, name, min_password_length, screen_lock_minutes, usb_storage, wallpaper, apps, created_at, updated_at)
            VALUES (@id, @name, @min, @lock, @usb, @wallpaper, @apps, @at, @at)
            ON CONFLICT (name) DO UPDATE SET min_password_length = excluded.min_password_length, screen_lock_minutes = excluded.screen_lock_minutes,
                usb_storage = excluded.usb_storage, wallpaper = excluded.wallpaper, apps = excluded.apps, updated_at = excluded.updated_at
            """, connection, tx))
        {
            await Settings(upsert.Id("id", policy.Id).Text("name", policy.Name).At("at", policy.CreatedAt), policy.Settings).ExecuteNonQueryAsync(ct);
        }

        await using var read = new NpgsqlCommand(PolicyQuery, connection, tx);
        return (Result<Policy>)(await read.Text("name", policy.Name).One(ReadPolicy, ct))!;
    }, ct);

    public Task<Result<Done>> Link(string policy, string ou, Guid id, DateTimeOffset at, AuditEntry audit, CancellationToken ct) => Audited(audit, async (connection, tx) =>
    {
        await using var command = new NpgsqlCommand("""
            WITH p AS (SELECT id FROM policies WHERE name = @name),
                 linked AS (INSERT INTO policy_links (id, policy_id, ou, created_at) SELECT @id, p.id, @ou, @at FROM p ON CONFLICT (policy_id, ou) DO NOTHING)
            SELECT EXISTS (SELECT FROM p)
            """, connection, tx);
        var known = (bool)(await command.Text("name", policy).Text("ou", ou).Id("id", id).At("at", at).ExecuteScalarAsync(ct))!;
        return known ? new Done() : (Result<Done>)Errors.NotFound("policy", "No policy named " + policy + ".");
    }, ct);

    public Task<Result<Done>> Unlink(string policy, string ou, AuditEntry audit, CancellationToken ct) => Audited(audit, async (connection, tx) =>
    {
        await using var command = new NpgsqlCommand(
            "DELETE FROM policy_links l USING policies p WHERE p.id = l.policy_id AND p.name = @name AND l.ou = @ou", connection, tx);
        var removed = await command.Text("name", policy).Text("ou", ou).ExecuteNonQueryAsync(ct);
        return removed == 1 ? new Done() : (Result<Done>)Errors.NotFound("policy", "That policy is not linked to that OU.");
    }, ct);

    public async Task<ImmutableArray<Link>> Links(ImmutableArray<string> ous, CancellationToken ct)
    {
        await using var command = source.CreateCommand("""
            SELECT l.id, l.ou, p.name, p.min_password_length, p.screen_lock_minutes, p.usb_storage, p.wallpaper, p.apps, l.created_at
            FROM policy_links l JOIN policies p ON p.id = l.policy_id
            WHERE l.ou = ANY(@ous)
            """);
        return await command.With("ous", NpgsqlDbType.Array | NpgsqlDbType.Text, ous.ToArray()).List(ReadLink, ct);
    }

    public async Task<TokenRow?> FindToken(string digest, CancellationToken ct)
    {
        await using var command = source.CreateCommand("""
            SELECT t.account, t.label, t.expires_at FROM agent_tokens t JOIN users u ON u.account = t.account WHERE t.digest = @digest AND u.enabled
            """);
        return await command.Text("digest", digest).One(r => new TokenRow(r.GetString(0), r.GetString(1), r.Time(2)), ct);
    }

    public Task<Result<Done>> IssueToken(string digest, TokenRow token, AuditEntry audit, CancellationToken ct) => Audited(audit, async (connection, tx) =>
    {
        await using var command = new NpgsqlCommand(
            "INSERT INTO agent_tokens (digest, account, label, expires_at, created_at) VALUES (@digest, @account, @label, @expires, @at)", connection, tx);
        await command.Text("digest", digest).Text("account", token.Account).Text("label", token.Label).At("expires", token.Expires).At("at", audit.At)
            .ExecuteNonQueryAsync(ct);
        return (Result<Done>)new Done();
    }, ct);

    public async Task<int> RevokeTokens(string account, string label, AuditEntry audit, CancellationToken ct)
    {
        var removed = await Audited(audit, async (connection, tx) =>
        {
            await using var command = new NpgsqlCommand("DELETE FROM agent_tokens WHERE account = @account AND label = @label", connection, tx);
            return (Result<int>)await command.Text("account", account).Text("label", label).ExecuteNonQueryAsync(ct);
        }, ct);
        return removed.Value;
    }

    static NpgsqlCommand Settings(NpgsqlCommand command, PolicySettings settings) => command
        .With("min", NpgsqlDbType.Integer, settings.MinPasswordLength)
        .With("lock", NpgsqlDbType.Integer, settings.ScreenLockMinutes)
        .With("usb", NpgsqlDbType.Boolean, settings.UsbStorage)
        .Text("wallpaper", settings.Wallpaper)
        .With("apps", NpgsqlDbType.Array | NpgsqlDbType.Text, settings.Apps?.ToArray());

    static Computer ReadComputer(NpgsqlDataReader r) => new(
        r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), Dn.Of(r.GetString(1), r.GetString(3)), r.Time(4), r.Maybe<DateTimeOffset>(5), r.MaybeText(6));

    static PolicySettings ReadSettings(NpgsqlDataReader r, int at) => new(
        r.Maybe<int>(at), r.Maybe<int>(at + 1), r.Maybe<bool>(at + 2), r.MaybeText(at + 3),
        r.IsDBNull(at + 4) ? null : [.. r.GetFieldValue<string[]>(at + 4)]);

    static Policy ReadPolicy(NpgsqlDataReader r) =>
        new(r.GetGuid(0), r.GetString(1), ReadSettings(r, 2), [.. r.GetFieldValue<string[]>(8)], r.Time(7));

    static Link ReadLink(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetString(1), r.GetString(2), ReadSettings(r, 3), r.Time(8));
}
