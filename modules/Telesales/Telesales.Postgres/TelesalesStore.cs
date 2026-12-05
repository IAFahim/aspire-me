using System.Collections.Immutable;
using Npgsql;
using NpgsqlTypes;
using Telesales.Core;

namespace Telesales.Postgres;

public sealed class TelesalesStore(NpgsqlDataSource source) : ITelesalesStore
{
    public NpgsqlDataSource Source => source;

    public Task<ImmutableArray<Campaign>> Campaigns(CancellationToken ct) => List(Sql.Campaigns, Rows.Campaign, ct);

    public Task<Campaign?> Campaign(Guid id, CancellationToken ct) => One(Sql.Campaign, Rows.Campaign, ct, P.Id("id", id));

    public async Task<Saved<Campaign>> AddCampaign(Campaign campaign, CancellationToken ct)
    {
        try
        {
            var added = await One(Sql.AddCampaign, Rows.Campaign, ct,
                P.Id("id", campaign.Id), P.Text("name", campaign.Name), P.Flag("active", campaign.Active), P.Time("at", campaign.CreatedAt));
            return new(added, false);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return new(null, true);
        }
    }

    public async Task<Saved<Campaign>> SetCampaign(Guid id, string name, bool active, CancellationToken ct)
    {
        try
        {
            return new(await One(Sql.SetCampaign, Rows.Campaign, ct, P.Id("id", id), P.Text("name", name), P.Flag("active", active)), false);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return new(null, true);
        }
    }

    public Task<ImmutableArray<Lead>> Leads(LeadFilter filter, CancellationToken ct) => List(Sql.Leads, Rows.Lead, ct,
        P.Id("campaign", filter.Campaign), P.Text("status", filter.Status is { } status ? Kinds.Name(status) : null),
        P.Id("after", filter.After), P.Number("limit", filter.Limit));

    public Task<Lead?> Lead(Guid id, CancellationToken ct) => One(Sql.Lead, Rows.Lead, ct, P.Id("id", id));

    public Task<Lead?> AddLead(Lead lead, CancellationToken ct) => One(Sql.AddLead, Rows.Lead, ct,
        P.Id("id", lead.Id), P.Id("campaign", lead.Campaign), P.Text("name", lead.Name), P.Text("company", lead.Company),
        P.Text("phone", lead.Phone), P.Time("at", lead.CreatedAt));

    public Task<Lead?> EditLead(Guid id, string name, string? company, string phone, CancellationToken ct) => One(Sql.EditLead, Rows.Lead, ct,
        P.Id("id", id), P.Text("name", name), P.Text("company", company), P.Text("phone", phone));

    public async Task<Lead?> Next(string agent, Guid? campaign, DateTimeOffset now, DateTimeOffset until, CancellationToken ct)
    {
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var batch = new NpgsqlBatch(connection);
        batch.BatchCommands.Add(Command(Sql.LockAgent, P.Text("agent", agent)));
        batch.BatchCommands.Add(Command(Sql.Next, P.Text("agent", agent), P.Id("campaign", campaign), P.Time("now", now), P.Time("until", until)));
        await using var reader = await batch.ExecuteReaderAsync(ct);
        await reader.NextResultAsync(ct);
        return await reader.ReadAsync(ct) ? Rows.Lead(reader) : null;
    }

    public Task<Lead?> Held(string agent, DateTimeOffset now, CancellationToken ct) =>
        One(Sql.Held, Rows.Lead, ct, P.Text("agent", agent), P.Time("now", now));

    public Task<Lead?> Log(Call call, LeadStatus status, CancellationToken ct) => One(Sql.Log, Rows.Lead, ct,
        P.Id("id", call.Id), P.Id("lead", call.Lead), P.Text("agent", call.Agent), P.Text("outcome", Kinds.Name(call.Outcome)),
        P.Number("seconds", call.Seconds), P.Text("notes", call.Notes), P.Time("callback", call.CallbackAt),
        P.Text("status", Kinds.Name(status)), P.Time("at", call.At));

    public Task<ImmutableArray<Call>> Calls(CallFilter filter, CancellationToken ct) => List(Sql.Calls, Rows.Call, ct,
        P.Id("lead", filter.Lead), P.Text("agent", filter.Agent), P.Time("from", filter.From), P.Time("to", filter.To),
        P.Id("after", filter.After), P.Number("limit", filter.Limit));

    public Task<ImmutableArray<Call>> History(Guid lead, int take, CancellationToken ct) =>
        List(Sql.History, Rows.Call, ct, P.Id("lead", lead), P.Number("take", take));

    public async Task<PanelData> Panel(DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var calls = await List(Sql.PanelCalls, Rows.PanelCall, ct, P.Time("from", from), P.Time("to", to));
        var due = await One(Sql.CallbacksDue, r => (object)r.GetInt64(0), ct, P.Time("to", to));
        return new PanelData(calls, (long)due!);
    }

    public async Task Audit(AuditEntry entry, CancellationToken ct)
    {
        await using var command = source.CreateCommand(Sql.Audit);
        command.Parameters.AddRange(new[] { P.Id("id", entry.Id), P.Text("actor", entry.Actor), P.Text("agent", entry.AsAgent),
            P.Text("action", entry.Action), P.Text("subject", entry.Subject), P.Time("at", entry.At) });
        await command.ExecuteNonQueryAsync(ct);
    }

    public Task<ImmutableArray<AuditEntry>> AuditEntries(Page page, CancellationToken ct) =>
        List(Sql.AuditEntries, Rows.Audit, ct, P.Id("after", page.After), P.Number("limit", page.Limit));

    static NpgsqlBatchCommand Command(string sql, params NpgsqlParameter[] parameters)
    {
        var command = new NpgsqlBatchCommand(sql);
        command.Parameters.AddRange(parameters);
        return command;
    }

    async Task<ImmutableArray<T>> List<T>(string sql, Func<NpgsqlDataReader, T> read, CancellationToken ct, params NpgsqlParameter[] parameters)
    {
        await using var command = source.CreateCommand(sql);
        command.Parameters.AddRange(parameters);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = ImmutableArray.CreateBuilder<T>();
        while (await reader.ReadAsync(ct))
        {
            rows.Add(read(reader));
        }

        return rows.ToImmutable();
    }

    async Task<T?> One<T>(string sql, Func<NpgsqlDataReader, T> read, CancellationToken ct, params NpgsqlParameter[] parameters) where T : class
    {
        var rows = await List(sql, read, ct, parameters);
        return rows.IsEmpty ? null : rows[0];
    }
}

static class P
{
    public static NpgsqlParameter Id(string name, Guid? value) => Make(name, NpgsqlDbType.Uuid, value);

    public static NpgsqlParameter Text(string name, string? value) => Make(name, NpgsqlDbType.Text, value);

    public static NpgsqlParameter Time(string name, DateTimeOffset? value) => Make(name, NpgsqlDbType.TimestampTz, value?.ToUniversalTime());

    public static NpgsqlParameter Number(string name, int value) => Make(name, NpgsqlDbType.Integer, value);

    public static NpgsqlParameter Flag(string name, bool value) => Make(name, NpgsqlDbType.Boolean, value);

    static NpgsqlParameter Make(string name, NpgsqlDbType type, object? value) => new(name, type) { Value = value ?? DBNull.Value };
}

static class Rows
{
    public static Campaign Campaign(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetString(1), r.GetBoolean(2), r.GetFieldValue<DateTimeOffset>(3));

    public static Lead Lead(NpgsqlDataReader r) => new(
        r.GetGuid(0), r.GetGuid(1), r.GetString(2), Text(r, 3), r.GetString(4), Kinds.ParseStatus(r.GetString(5))!.Value,
        Time(r, 6), Text(r, 7), Time(r, 8), Time(r, 9), r.GetFieldValue<DateTimeOffset>(10));

    public static Call Call(NpgsqlDataReader r) => new(
        r.GetGuid(0), r.GetGuid(1), r.GetString(2), Kinds.ParseOutcome(r.GetString(3))!.Value, r.GetInt32(4), Text(r, 5), Time(r, 6),
        r.GetFieldValue<DateTimeOffset>(7));

    public static CallRow PanelCall(NpgsqlDataReader r) =>
        new(r.GetString(0), Kinds.ParseOutcome(r.GetString(1))!.Value, r.GetFieldValue<DateTimeOffset>(2), r.GetInt32(3));

    public static AuditEntry Audit(NpgsqlDataReader r) =>
        new(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), Text(r, 4), r.GetFieldValue<DateTimeOffset>(5));

    static string? Text(NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    static DateTimeOffset? Time(NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetFieldValue<DateTimeOffset>(i);
}
