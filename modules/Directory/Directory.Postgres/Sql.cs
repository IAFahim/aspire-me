using System.Collections.Frozen;
using System.Collections.Immutable;
using Npgsql;
using NpgsqlTypes;
using Platform.Core;

namespace Directory.Postgres;

internal static class Sql
{
    public static NpgsqlCommand With(this NpgsqlCommand command, string name, NpgsqlDbType type, object? value)
    {
        command.Parameters.Add(new NpgsqlParameter(name, type) { Value = value ?? DBNull.Value });
        return command;
    }

    public static NpgsqlCommand Text(this NpgsqlCommand command, string name, string? value) => command.With(name, NpgsqlDbType.Text, value);

    public static NpgsqlCommand Id(this NpgsqlCommand command, string name, Guid value) => command.With(name, NpgsqlDbType.Uuid, value);

    public static NpgsqlCommand At(this NpgsqlCommand command, string name, DateTimeOffset value) => command.With(name, NpgsqlDbType.TimestampTz, value.ToUniversalTime());

    public static async Task<ImmutableArray<T>> List<T>(this NpgsqlCommand command, Func<NpgsqlDataReader, T> read, CancellationToken ct)
    {
        await using var reader = await command.ExecuteReaderAsync(ct);
        var items = ImmutableArray.CreateBuilder<T>();
        while (await reader.ReadAsync(ct))
        {
            items.Add(read(reader));
        }

        return items.ToImmutable();
    }

    public static async Task<T?> One<T>(this NpgsqlCommand command, Func<NpgsqlDataReader, T> read, CancellationToken ct) where T : class =>
        (await command.List(read, ct)) is [var first, ..] ? first : null;

    public static T? Maybe<T>(this NpgsqlDataReader reader, int column) where T : struct =>
        reader.IsDBNull(column) ? null : reader.GetFieldValue<T>(column);

    public static string? MaybeText(this NpgsqlDataReader reader, int column) =>
        reader.IsDBNull(column) ? null : reader.GetString(column);

    public static DateTimeOffset Time(this NpgsqlDataReader reader, int column) => reader.GetFieldValue<DateTimeOffset>(column);
}

internal static class Faults
{
    static readonly Error MissingOu = Errors.NotFound("ou", "No OU at that path. Create it first.");

    static readonly FrozenDictionary<string, Error> Known = new Dictionary<string, Error>
    {
        ["ous_path_key"] = Errors.Conflict("path", "exists", "An OU at that path exists."),
        ["ous_parent_fkey"] = Errors.NotFound("path", "The parent OU does not exist. Create it first."),
        ["users_account_key"] = Errors.Conflict("account", "exists", "An account with that name exists."),
        ["users_ou_fkey"] = MissingOu,
        ["groups_name_key"] = Errors.Conflict("name", "exists", "A group with that name exists."),
        ["groups_ou_fkey"] = MissingOu,
        ["computers_name_key"] = Errors.Conflict("computer", "exists", "A computer with that name has joined. Pick another name."),
        ["computers_ou_fkey"] = MissingOu,
        ["policy_links_ou_fkey"] = MissingOu,
        ["memberships_group_id_fkey"] = Errors.NotFound("group", "That group no longer exists."),
        ["memberships_member_user_fkey"] = Errors.NotFound("member", "That user no longer exists."),
        ["memberships_member_group_fkey"] = Errors.NotFound("member", "That group no longer exists."),
        ["grants_group_id_fkey"] = Errors.NotFound("group", "That group no longer exists."),
    }.ToFrozenDictionary(StringComparer.Ordinal);

    public static Error? Of(PostgresException ex) =>
        ex.ConstraintName is { } name && Known.TryGetValue(name, out var error) ? error : null;
}
