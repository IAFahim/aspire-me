using Npgsql;
using Orleans.Configuration;
using Orleans.Serialization;
using Orleans.Storage;
using PingPong.Domain;

namespace PingPong.Host;

/// <summary>Which adapters the silo was wired with. Shown by <c>GET /ops/info</c>.</summary>
public sealed record HostingMode(string Clustering, string Storage, string ClusterId)
{
    public bool IsDevelopmentOnly => Clustering == Localhost || Storage == InMemory;

    public const string Localhost = "localhost";
    public const string InMemory = "in-memory";
    public const string AdoNetPostgres = "adonet-postgres";
}

public static class SiloSetup
{
    /// <summary>Connection string name. Aspire's <c>AddDatabase("pingpong-db")</c> fills it in.</summary>
    public const string ConnectionStringName = "pingpong-db";

    public static HostingMode AddPingPongSilo(this WebApplicationBuilder builder)
    {
        var config = builder.Configuration;
        var connectionString = WithoutGssByDefault(config.GetConnectionString(ConnectionStringName));
        var clusterId = config["PingPong:ClusterId"] ?? "pingpong";
        var serviceId = config["PingPong:ServiceId"] ?? "pingpong";

        var mode = string.IsNullOrWhiteSpace(connectionString)
            ? new HostingMode(HostingMode.Localhost, HostingMode.InMemory, clusterId)
            : new HostingMode(HostingMode.AdoNetPostgres, HostingMode.AdoNetPostgres, clusterId);

        StartupGuard.EnsureSafe(builder.Environment, config, mode);

        builder.Services.AddSingleton(mode);
        builder.Services.AddSingleton(TimeProvider.System);

        builder.UseOrleans(silo =>
        {
            silo.AddActivityPropagation();

            if (mode.Clustering == HostingMode.Localhost)
            {
                var siloPort = config.GetValue("PingPong:SiloPort", EndpointOptions.DEFAULT_SILO_PORT);
                var gatewayPort = config.GetValue("PingPong:GatewayPort", EndpointOptions.DEFAULT_GATEWAY_PORT);
                silo.UseLocalhostClustering(siloPort, gatewayPort, serviceId: serviceId, clusterId: clusterId);
                silo.AddMemoryGrainStorage(StorageNames.PingPong);
                return;
            }

            silo.Configure<ClusterOptions>(o =>
            {
                o.ClusterId = clusterId;
                o.ServiceId = serviceId;
            });
            silo.ConfigureEndpoints(
                siloPort: config.GetValue("PingPong:SiloPort", EndpointOptions.DEFAULT_SILO_PORT),
                gatewayPort: config.GetValue("PingPong:GatewayPort", EndpointOptions.DEFAULT_GATEWAY_PORT),
                listenOnAnyHostAddress: true);
            silo.UseAdoNetClustering(o =>
            {
                o.Invariant = "Npgsql";
                o.ConnectionString = connectionString;
            });
            silo.AddAdoNetGrainStorage(StorageNames.PingPong, options => options.Configure<Serializer>((o, serializer) =>
            {
                o.Invariant = "Npgsql";
                o.ConnectionString = connectionString;
                // Explicit, not left to defaults: the Orleans binary serializer honours the stable [Id]s
                // on stored fields, so renaming a property never breaks stored grain state.
                o.GrainStorageSerializer = new OrleansGrainStorageSerializer(serializer);
            }));
        });

        return mode;
    }

    /// <summary>
    /// Npgsql tries GSS (Kerberos) encryption by default, which logs "Cannot load library libgssapi_krb5"
    /// on every connection in the slim .NET container images. Off unless the connection string asks for it.
    /// </summary>
    internal static string? WithoutGssByDefault(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return connectionString;
        }

        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        if (!connectionString.Contains("Gss Encryption Mode", StringComparison.OrdinalIgnoreCase))
        {
            builder.GssEncryptionMode = GssEncryptionMode.Disable;
        }

        return builder.ConnectionString;
    }
}

/// <summary>
/// Refuses to start outside Development with development-only adapters. Otherwise every
/// production silo would form its own one-node cluster with in-memory state: split brain.
/// </summary>
public static class StartupGuard
{
    public const string OverrideKey = "PingPong:AllowDevelopmentClustering";

    public static void EnsureSafe(IHostEnvironment environment, IConfiguration config, HostingMode mode)
    {
        if (!mode.IsDevelopmentOnly || environment.IsDevelopment() || config.GetValue<bool>(OverrideKey))
        {
            return;
        }

        throw new InvalidOperationException(
            $"Refusing to start in '{environment.EnvironmentName}' with clustering={mode.Clustering} and storage={mode.Storage}. " +
            $"Set ConnectionStrings__{SiloSetup.ConnectionStringName} to the Postgres database, " +
            $"or set {OverrideKey.Replace(":", "__")}=true for a throwaway single-node run.");
    }
}
