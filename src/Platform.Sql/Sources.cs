using Npgsql;

namespace Platform.Sql;

public static class Sources
{
    public static NpgsqlDataSource Open(string connectionString) =>
        new NpgsqlSlimDataSourceBuilder(connectionString).EnableArrays().Build();
}
