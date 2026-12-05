using System.Collections.Immutable;
using Npgsql;
using Office.Core;

namespace Office.Postgres;

public sealed class OfficeStore(NpgsqlDataSource source) : IOfficeStore
{
    const string PersonColumns = "id, account, display_name, team, email, created_at";
    const string LeaveColumns = "id, account, from_date, to_date, kind, note, status, decided_by, decided_at, created_at";
    const string AssetSelect = """
        SELECT a.id, a.tag, a.kind, s.account, s.assigned_at, a.created_at
        FROM assets a LEFT JOIN assignments s ON s.asset_id = a.id AND s.returned_at IS NULL
        """;

    public async Task<bool> AddPerson(Person person, CancellationToken ct) =>
        await Execute("INSERT INTO people (" + PersonColumns + ") VALUES ($1, $2, $3, $4, $5, $6) ON CONFLICT (account) DO NOTHING", ct,
            person.Id, person.Account, person.DisplayName, person.Team, person.Email, person.CreatedAt) == 1;

    public async Task<Person?> FindPerson(string account, CancellationToken ct) =>
        (await Query("SELECT " + PersonColumns + " FROM people WHERE account = $1", Rows.Person, ct, account)).FirstOrDefault();

    public Task SavePerson(Person person, CancellationToken ct) =>
        Execute("UPDATE people SET display_name = $2, team = $3, email = $4 WHERE account = $1", ct, person.Account, person.DisplayName, person.Team, person.Email);

    public Task<ImmutableArray<Person>> People(string? team, CancellationToken ct) =>
        Query("SELECT " + PersonColumns + " FROM people WHERE ($1::text IS NULL OR team = $1) ORDER BY created_at, id", Rows.Person, ct, team);

    public Task AddLeave(Leave leave, CancellationToken ct) =>
        Execute("INSERT INTO leaves (" + LeaveColumns + ") VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9, $10)", ct,
            leave.Id, leave.Account, leave.From, leave.To, leave.Kind, leave.Note, leave.Status, leave.DecidedBy, leave.DecidedAt, leave.CreatedAt);

    public async Task<Leave?> FindLeave(Guid id, CancellationToken ct) =>
        (await Query("SELECT " + LeaveColumns + " FROM leaves WHERE id = $1", Rows.Leave, ct, id)).FirstOrDefault();

    public async Task<bool> DecideLeave(Leave decided, CancellationToken ct) =>
        await Execute("UPDATE leaves SET status = $2, decided_by = $3, decided_at = $4 WHERE id = $1 AND status = 'pending'", ct,
            decided.Id, decided.Status, decided.DecidedBy, decided.DecidedAt) == 1;

    public Task<ImmutableArray<Leave>> Leaves(string? account, string? status, CancellationToken ct) =>
        Query("SELECT " + LeaveColumns + " FROM leaves WHERE ($1::text IS NULL OR account = $1) AND ($2::text IS NULL OR status = $2) ORDER BY created_at, id",
            Rows.Leave, ct, account, status);

    public Task<ImmutableArray<Away>> Away(DateOnly first, DateOnly last, CancellationToken ct) =>
        Query("""
            SELECT l.account, p.display_name, l.from_date, l.to_date, l.kind
            FROM leaves l JOIN people p ON p.account = l.account
            WHERE l.status = 'approved' AND l.from_date <= $2 AND l.to_date >= $1
            ORDER BY l.created_at, l.id
            """, Rows.Away, ct, first, last);

    public async Task<bool> AddAsset(Asset asset, CancellationToken ct) =>
        await Execute("INSERT INTO assets (id, tag, kind, created_at) VALUES ($1, $2, $3, $4) ON CONFLICT (tag) DO NOTHING", ct,
            asset.Id, asset.Tag, asset.Kind, asset.CreatedAt) == 1;

    public async Task<Asset?> FindAsset(string tag, CancellationToken ct) =>
        (await Query(AssetSelect + " WHERE a.tag = $1", Rows.Asset, ct, tag)).FirstOrDefault();

    public Task<ImmutableArray<Asset>> Assets(CancellationToken ct) =>
        Query(AssetSelect + " ORDER BY a.created_at, a.id", Rows.Asset, ct);

    public async Task<bool> Assign(Asset asset, Assignment assignment, CancellationToken ct) =>
        await Execute("""
            INSERT INTO assignments (id, asset_id, account, assigned_at) VALUES ($1, $2, $3, $4)
            ON CONFLICT (asset_id) WHERE returned_at IS NULL DO NOTHING
            """, ct, assignment.Id, asset.Id, assignment.Account, assignment.AssignedAt) == 1;

    public async Task<bool> Return(Asset asset, DateTimeOffset at, CancellationToken ct) =>
        await Execute("UPDATE assignments SET returned_at = GREATEST($2, assigned_at) WHERE asset_id = $1 AND returned_at IS NULL", ct, asset.Id, at) == 1;

    public Task<ImmutableArray<Assignment>> History(Asset asset, CancellationToken ct) =>
        Query("""
            SELECT s.id, a.tag, s.account, s.assigned_at, s.returned_at
            FROM assignments s JOIN assets a ON a.id = s.asset_id
            WHERE s.asset_id = $1 ORDER BY s.assigned_at, s.id
            """, Rows.Assignment, ct, asset.Id);

    async Task<int> Execute(string sql, CancellationToken ct, params object?[] values)
    {
        await using var command = Command(sql, values);
        return await command.ExecuteNonQueryAsync(ct);
    }

    async Task<ImmutableArray<T>> Query<T>(string sql, Func<NpgsqlDataReader, T> row, CancellationToken ct, params object?[] values)
    {
        await using var command = Command(sql, values);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = ImmutableArray.CreateBuilder<T>();
        while (await reader.ReadAsync(ct))
        {
            rows.Add(row(reader));
        }

        return rows.ToImmutable();
    }

    NpgsqlCommand Command(string sql, object?[] values)
    {
        var command = source.CreateCommand(sql);
        foreach (var value in values)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = value ?? DBNull.Value });
        }

        return command;
    }
}

static class Rows
{
    public static Person Person(NpgsqlDataReader r) =>
        new(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetFieldValue<DateTimeOffset>(5));

    public static Leave Leave(NpgsqlDataReader r) => new(
        r.GetGuid(0), r.GetString(1), r.GetFieldValue<DateOnly>(2), r.GetFieldValue<DateOnly>(3), r.GetString(4), Text(r, 5),
        r.GetString(6), Text(r, 7), Time(r, 8), r.GetFieldValue<DateTimeOffset>(9));

    public static Away Away(NpgsqlDataReader r) =>
        new(r.GetString(0), r.GetString(1), PersonFile.Initials(r.GetString(1)), r.GetFieldValue<DateOnly>(2), r.GetFieldValue<DateOnly>(3), r.GetString(4));

    public static Asset Asset(NpgsqlDataReader r) =>
        new(r.GetGuid(0), r.GetString(1), r.GetString(2), Text(r, 3), Time(r, 4), r.GetFieldValue<DateTimeOffset>(5));

    public static Assignment Assignment(NpgsqlDataReader r) =>
        new(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetFieldValue<DateTimeOffset>(3), Time(r, 4));

    static string? Text(NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    static DateTimeOffset? Time(NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetFieldValue<DateTimeOffset>(i);
}
