using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Orleans.Configuration;
using Orleans.Hosting;
using Orleans.Serialization;
using Orleans.Storage;
using Platform.Data;

namespace Platform.Orleans;

/// <summary>Which adapters the silo was wired with. Shown by <c>plat pingpong ops info</c>.</summary>
public sealed record HostingMode(string Clustering, string Storage, string ClusterId, string ServiceId)
{
    public bool IsDevelopmentOnly => Clustering == Localhost || Storage == InMemory;

    public const string Localhost = "localhost";
    public const string InMemory = "in-memory";
    public const string AdoNetPostgres = "adonet-postgres";
}

/// <summary>
/// One Orleans cluster per machine, one silo per host (docs/ARCHITECTURE.md section 5). Clustering lives in the
/// <c>platform</c> database; each grain module gets a named storage provider on its own database, named like the
/// module. Calling <see cref="UsePlatformSilo"/> from several modules is fine: the silo is set up once.
/// </summary>
public static class PlatformSilo
{
    public const string ClusteringDatabase = "platform";

    /// <summary>
    /// Frozen. ServiceId is part of every stored grain row; changing it makes all stored state invisible. It was
    /// "pingpong" before PingPong became a module, so it stays "pingpong" for the whole platform.
    /// </summary>
    public const string DefaultServiceId = "pingpong";

    public const string DevelopmentOverrideKey = "Platform:AllowDevelopmentClustering";

    /// <summary>
    /// Adds the silo (first call only) and a grain storage provider named <paramref name="module"/> on the module's
    /// database. Without Postgres configured: localhost clustering and in-memory storage, Development only.
    /// </summary>
    public static HostingMode UsePlatformSilo(this IHostApplicationBuilder builder, string module)
    {
        var config = builder.Configuration;
        var clustering = ModuleDatabase.AppConnectionString(config, ClusteringDatabase);
        var storage = ModuleDatabase.AppConnectionString(config, module);

        var existing = builder.Services.FirstOrDefault(s => s.ServiceType == typeof(HostingMode))?.ImplementationInstance as HostingMode;
        var mode = existing ?? CreateMode(builder, clustering);

        builder.UseOrleans(silo =>
        {
            if (existing is null)
            {
                ConfigureCluster(silo, config, mode, clustering);
            }

            if (mode.Storage == HostingMode.InMemory)
            {
                silo.AddMemoryGrainStorage(module);
                return;
            }

            silo.AddAdoNetGrainStorage(module, options => options.Configure<Serializer>((o, serializer) =>
            {
                o.Invariant = "Npgsql";
                o.ConnectionString = storage ?? throw new InvalidOperationException($"No connection string for '{module}'.");
                // Explicit, not left to defaults: the Orleans binary serializer honours the stable [Id]s on stored
                // fields, so renaming a property never breaks stored grain state.
                o.GrainStorageSerializer = new OrleansGrainStorageSerializer(serializer);
            }));
        });

        if (storage is not null)
        {
            builder.CheckModuleLogin(module, storage);
        }

        return mode;
    }

    private static HostingMode CreateMode(IHostApplicationBuilder builder, string? clustering)
    {
        var config = builder.Configuration;
        var clusterId = config["Platform:Orleans:ClusterId"] ?? "platform";
        var serviceId = config["Platform:Orleans:ServiceId"] ?? DefaultServiceId;
        var mode = clustering is null
            ? new HostingMode(HostingMode.Localhost, HostingMode.InMemory, clusterId, serviceId)
            : new HostingMode(HostingMode.AdoNetPostgres, HostingMode.AdoNetPostgres, clusterId, serviceId);

        EnsureSafe(builder.Environment, config, mode);
        builder.Services.AddSingleton(mode);
        builder.Services.AddSingleton(TimeProvider.System);
        if (clustering is not null)
        {
            builder.CheckModuleLogin(ClusteringDatabase, clustering);
        }

        return mode;
    }

    private static void ConfigureCluster(ISiloBuilder silo, IConfiguration config, HostingMode mode, string? clustering)
    {
        silo.AddActivityPropagation();
        var siloPort = config.GetValue("Platform:Orleans:SiloPort", EndpointOptions.DEFAULT_SILO_PORT);
        var gatewayPort = config.GetValue("Platform:Orleans:GatewayPort", EndpointOptions.DEFAULT_GATEWAY_PORT);

        if (mode.Clustering == HostingMode.Localhost)
        {
            silo.UseLocalhostClustering(siloPort, gatewayPort, serviceId: mode.ServiceId, clusterId: mode.ClusterId);
            return;
        }

        silo.Configure<ClusterOptions>(o =>
        {
            o.ClusterId = mode.ClusterId;
            o.ServiceId = mode.ServiceId;
        });
        silo.ConfigureEndpoints(siloPort: siloPort, gatewayPort: gatewayPort, listenOnAnyHostAddress: true);
        silo.UseAdoNetClustering(o =>
        {
            o.Invariant = "Npgsql";
            o.ConnectionString = clustering;
        });
    }

    /// <summary>
    /// Refuses to start outside Development with development-only adapters. Otherwise every production silo would
    /// form its own one-node cluster with in-memory state: split brain and lost data.
    /// </summary>
    internal static void EnsureSafe(IHostEnvironment environment, IConfiguration config, HostingMode mode)
    {
        if (!mode.IsDevelopmentOnly || environment.IsDevelopment() || config.GetValue<bool>(DevelopmentOverrideKey))
        {
            return;
        }

        throw new InvalidOperationException(
            $"Refusing to start in '{environment.EnvironmentName}' with clustering={mode.Clustering} and storage={mode.Storage}. " +
            $"Set ConnectionStrings__{ModuleDatabase.ServerConnectionStringName} and {ModuleDatabase.SecretKey}, " +
            $"or set {DevelopmentOverrideKey.Replace(":", "__")}=true for a throwaway single-node run.");
    }
}
