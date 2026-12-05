using System.Security.Cryptography;
using System.Text;
using Npgsql;

namespace Platform.Sql;

public static class Logins
{
    public const string SecretKey = "PLATFORM_DB_SECRET";
    public const int MaxPoolSize = 4;

    public static string AppRole(string database) => database + "_app";

    public static string OwnerRole(string database) => database + "_owner";

    public static string AppPassword(string secret, string database) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes("login:" + database)));

    public static string AppConnectionString(string server, string secret, string database) =>
        new NpgsqlConnectionStringBuilder(server)
        {
            Database = database,
            Username = AppRole(database),
            Password = AppPassword(secret, database),
            MaxPoolSize = MaxPoolSize,
            MinPoolSize = 0,
            GssEncryptionMode = server.Contains("Gss Encryption Mode", StringComparison.OrdinalIgnoreCase)
                ? new NpgsqlConnectionStringBuilder(server).GssEncryptionMode
                : GssEncryptionMode.Disable,
        }.ConnectionString;

    public static string FromUrl(Uri url) =>
        new NpgsqlConnectionStringBuilder { Host = url.Host, Port = url.IsDefaultPort || url.Port < 0 ? 5432 : url.Port }.ConnectionString;
}
