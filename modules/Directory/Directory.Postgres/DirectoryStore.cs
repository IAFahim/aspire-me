using System.Collections.Immutable;
using System.Globalization;
using Directory.Core;
using Npgsql;
using NpgsqlTypes;
using Platform.Core;

namespace Directory.Postgres;

public sealed partial class DirectoryStore(NpgsqlDataSource source, Func<CancellationToken, Task>? identityChanged = null) : IDirectoryStore
{
    const string UserColumns = "id, account, display_name, mail, ou, enabled, locked_until, created_at";
    const string GroupColumns = "id, name, ou, description, created_at";
    const string ComputerColumns = "id, name, os, ou, joined_at, last_logon, last_user";
    const long MembershipLock = 0x4449524D454D42;

    static readonly string Window = ((int)Lockout.Window.TotalSeconds).ToString(CultureInfo.InvariantCulture) + " seconds";
    static readonly string Duration = ((int)Lockout.Duration.TotalSeconds).ToString(CultureInfo.InvariantCulture) + " seconds";

    public NpgsqlDataSource Source => source;

    public async Task<ImmutableArray<OrgUnit>> Ous(CancellationToken ct)
    {
        await using var command = source.CreateCommand("SELECT id, path, parent, description, created_at FROM ous ORDER BY created_at, id");
        return await command.List(ReadOu, ct);
    }

    public Task<Result<OrgUnit>> AddOu(OrgUnit ou, AuditEntry audit, CancellationToken ct) => Audited(audit, async (connection, tx) =>
    {
        await using var command = new NpgsqlCommand(
            "INSERT INTO ous (id, path, parent, description, created_at) VALUES (@id, @path, @parent, @description, @at)", connection, tx);
        await command.Id("id", ou.Id).Text("path", ou.Path).Text("parent", ou.Parent).Text("description", ou.Description).At("at", ou.CreatedAt).ExecuteNonQueryAsync(ct);
        return (Result<OrgUnit>)ou;
    }, ct);

    public Task<Result<Done>> RemoveOu(string path, AuditEntry audit, CancellationToken ct) => Audited(audit, async (connection, tx) =>
    {
        await using var command = new NpgsqlCommand("""
            DELETE FROM ous o WHERE o.path = @path AND o.path <> ''
              AND NOT EXISTS (SELECT FROM ous c WHERE c.parent = o.path)
              AND NOT EXISTS (SELECT FROM users u WHERE u.ou = o.path)
              AND NOT EXISTS (SELECT FROM groups g WHERE g.ou = o.path)
              AND NOT EXISTS (SELECT FROM computers m WHERE m.ou = o.path)
              AND NOT EXISTS (SELECT FROM policy_links l WHERE l.ou = o.path)
            """, connection, tx);
        var removed = await command.Text("path", path).ExecuteNonQueryAsync(ct);
        return removed == 1 ? new Done() : await WhyNotRemoved(connection, tx, path, ct);
    }, ct, NotEmpty);

    public async Task<ImmutableArray<User>> Users(string? ou, CancellationToken ct)
    {
        await using var command = source.CreateCommand("SELECT " + UserColumns + " FROM users WHERE @ou::text IS NULL OR ou = @ou ORDER BY created_at, id");
        return await command.Text("ou", ou).List(ReadUser, ct);
    }

    public async Task<User?> User(string account, CancellationToken ct)
    {
        await using var command = source.CreateCommand("SELECT " + UserColumns + " FROM users WHERE account = @account");
        return await command.Text("account", account).One(ReadUser, ct);
    }

    public Task<Result<User>> AddUser(User user, PasswordHash hash, AuditEntry audit, CancellationToken ct) => Audited(audit, async (connection, tx) =>
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO users (id, account, display_name, mail, ou, enabled, password_iterations, password_salt, password_hash, created_at)
            VALUES (@id, @account, @name, @mail, @ou, true, @iterations, @salt, @hash, @at)
            """, connection, tx);
        await command.Id("id", user.Id).Text("account", user.Account).Text("name", user.DisplayName).Text("mail", user.Mail).Text("ou", user.Ou)
            .With("iterations", NpgsqlDbType.Integer, hash.Iterations).With("salt", NpgsqlDbType.Bytea, hash.Salt.ToArray())
            .With("hash", NpgsqlDbType.Bytea, hash.Hash.ToArray()).At("at", user.CreatedAt).ExecuteNonQueryAsync(ct);
        return (Result<User>)user;
    }, ct);

    public Task<Result<Done>> SetPassword(string account, PasswordHash hash, AuditEntry audit, CancellationToken ct) => Audited(audit, async (connection, tx) =>
    {
        await using var command = new NpgsqlCommand(
            "UPDATE users SET password_iterations = @iterations, password_salt = @salt, password_hash = @hash WHERE account = @account", connection, tx);
        var changed = await command.Text("account", account).With("iterations", NpgsqlDbType.Integer, hash.Iterations)
            .With("salt", NpgsqlDbType.Bytea, hash.Salt.ToArray()).With("hash", NpgsqlDbType.Bytea, hash.Hash.ToArray()).ExecuteNonQueryAsync(ct);
        return changed == 1 ? new Done() : (Result<Done>)NoUser;
    }, ct);

    public Task<Result<User>> SetEnabled(string account, bool enabled, AuditEntry audit, CancellationToken ct) =>
        UpdateUser("UPDATE users SET enabled = @enabled WHERE account = @account RETURNING " + UserColumns, account, enabled, audit, ct);

    public Task<Result<User>> Unlock(string account, AuditEntry audit, CancellationToken ct) =>
        UpdateUser("UPDATE users SET failures = 0, first_failure = NULL, locked_until = NULL WHERE account = @account RETURNING " + UserColumns,
            account, true, audit, ct);

    public async Task<Credential?> Credential(string account, CancellationToken ct)
    {
        await using var command = source.CreateCommand("""
            SELECT id, account, enabled, password_iterations, password_salt, password_hash, failures, first_failure, locked_until
            FROM users WHERE account = @account
            """);
        return await command.Text("account", account).One(ReadCredential, ct);
    }

    public async Task<Attempt> Attempt(Guid user, bool ok, DateTimeOffset now, CancellationToken ct)
    {
        await using var command = source.CreateCommand($"""
            WITH changed AS (
                UPDATE users SET
                    failures = CASE WHEN @ok THEN 0 WHEN first_failure > @now - interval '{Window}' THEN failures + 1 ELSE 1 END,
                    first_failure = CASE WHEN @ok THEN NULL WHEN first_failure > @now - interval '{Window}' THEN first_failure ELSE @now END,
                    locked_until = CASE
                        WHEN @ok THEN NULL
                        WHEN (CASE WHEN first_failure > @now - interval '{Window}' THEN failures + 1 ELSE 1 END) >= {Lockout.Threshold} THEN @now + interval '{Duration}'
                        ELSE locked_until END
                WHERE id = @id AND NOT coalesce(locked_until > @now, false)
                RETURNING failures, first_failure, locked_until)
            SELECT true, failures, first_failure, locked_until FROM changed
            UNION ALL
            SELECT false, failures, first_failure, locked_until FROM users WHERE id = @id AND NOT EXISTS (SELECT FROM changed)
            """);
        var read = await command.Id("id", user).With("ok", NpgsqlDbType.Boolean, ok).At("now", now).One(ReadAttempt, ct);
        return read ?? new Attempt(false, LockState.Clear);
    }

    public async Task Audit(AuditEntry entry, CancellationToken ct)
    {
        await using var connection = await source.OpenConnectionAsync(ct);
        await InsertAudit(connection, null, entry, ct);
    }

    public async Task<ImmutableArray<AuditEntry>> AuditLog(int limit, CancellationToken ct)
    {
        await using var command = source.CreateCommand("SELECT id, at, actor, action, subject, ok FROM audit.events ORDER BY at DESC, id DESC LIMIT @limit");
        return await command.With("limit", NpgsqlDbType.Integer, limit).List(ReadAudit, ct);
    }

    static readonly Error NoUser = Errors.NotFound("account", "No user with that account name.");

    static readonly Error NotEmpty = Errors.Conflict("path", "not_empty", "The OU still holds OUs, users, groups, computers or policy links. Move or remove them first.");

    async Task<Result<User>> UpdateUser(string sql, string account, bool enabled, AuditEntry audit, CancellationToken ct) => await Audited(audit, async (connection, tx) =>
    {
        await using var command = new NpgsqlCommand(sql, connection, tx);
        var user = await command.Text("account", account).With("enabled", NpgsqlDbType.Boolean, enabled).One(ReadUser, ct);
        return user is null ? NoUser : (Result<User>)user;
    }, ct);

    static async Task<Result<Done>> WhyNotRemoved(NpgsqlConnection connection, NpgsqlTransaction tx, string path, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("SELECT EXISTS (SELECT FROM ous WHERE path = @path)", connection, tx);
        var exists = (bool)(await command.Text("path", path).ExecuteScalarAsync(ct))!;
        return exists ? NotEmpty : Errors.NotFound("path", "No OU at that path.");
    }

    async Task<Result<T>> Audited<T>(AuditEntry audit, Func<NpgsqlConnection, NpgsqlTransaction, Task<Result<T>>> body, CancellationToken ct, Error? onForeignKey = null)
    {
        try
        {
            var result = await Committed(audit, body, ct);
            await Invalidate(result.Ok, ct);
            return result;
        }
        catch (PostgresException ex) when (Mapped(ex, onForeignKey) is { } error)
        {
            return error;
        }
    }

    async Task<Result<T>> Committed<T>(AuditEntry audit, Func<NpgsqlConnection, NpgsqlTransaction, Task<Result<T>>> body, CancellationToken ct)
    {
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(ct);
        var result = await body(connection, tx);
        if (result.Ok)
        {
            await InsertAudit(connection, tx, audit, ct);
            await tx.CommitAsync(ct);
        }

        return result;
    }

    async Task Invalidate(bool changed, CancellationToken ct)
    {
        if (changed && identityChanged is not null)
        {
            await identityChanged(ct);
        }
    }

    static Error? Mapped(PostgresException ex, Error? onForeignKey) =>
        ex.SqlState == PostgresErrorCodes.ForeignKeyViolation && onForeignKey is not null ? onForeignKey : Faults.Of(ex);

    static async Task InsertAudit(NpgsqlConnection connection, NpgsqlTransaction? tx, AuditEntry entry, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(
            "INSERT INTO audit.events (id, at, actor, action, subject, ok) VALUES (@id, @at, @actor, @action, @subject, @ok)", connection, tx);
        await command.Id("id", entry.Id).At("at", entry.At).Text("actor", entry.Actor).Text("action", entry.Action).Text("subject", entry.Subject)
            .With("ok", NpgsqlDbType.Boolean, entry.Ok).ExecuteNonQueryAsync(ct);
    }

    static OrgUnit ReadOu(NpgsqlDataReader r)
    {
        var path = r.GetString(1);
        return new OrgUnit(r.GetGuid(0), path, Paths.Leaf(path), r.MaybeText(2) ?? "", Dn.OfOu(path), r.GetString(3), r.Time(4));
    }

    static User ReadUser(NpgsqlDataReader r) => new(
        r.GetGuid(0), r.GetString(1), r.GetString(2), r.MaybeText(3), r.GetString(4), Dn.Of(r.GetString(1), r.GetString(4)),
        r.GetBoolean(5), r.Maybe<DateTimeOffset>(6), r.Time(7));

    static Credential ReadCredential(NpgsqlDataReader r) => new(
        r.GetGuid(0), r.GetString(1), r.GetBoolean(2),
        new PasswordHash(r.GetInt32(3), [.. r.GetFieldValue<byte[]>(4)], [.. r.GetFieldValue<byte[]>(5)]),
        new LockState(r.GetInt32(6), r.Maybe<DateTimeOffset>(7), r.Maybe<DateTimeOffset>(8)));

    static Attempt ReadAttempt(NpgsqlDataReader r) =>
        new(r.GetBoolean(0), new LockState(r.GetInt32(1), r.Maybe<DateTimeOffset>(2), r.Maybe<DateTimeOffset>(3)));

    static AuditEntry ReadAudit(NpgsqlDataReader r) => new(r.GetGuid(0), r.Time(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetBoolean(5));
}
