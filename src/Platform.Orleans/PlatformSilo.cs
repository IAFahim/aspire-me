using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Orleans.Configuration;
using Orleans.Hosting;
using Orleans.Serialization;
using Orleans.Storage;
using Platform.Data;

namespace Platform.Orleans;

public sealed record HostingMode(string Clustering, string Storage, string ClusterId, string ServiceId)
{
    public bool IsDevelopmentOnly => Clustering == Localhost || Storage == InMemory;

    public const string Localhost = "localhost";
    public const string InMemory = "in-memory";
    public const string AdoNetPostgres = "adonet-postgres";
}

public static class PlatformSilo
{
    public const string ClusteringDatabase = "platform";

    public const string DefaultServiceId = "pingpong";

    public const string DevelopmentOverrideKey = "Platform:AllowDevelopmentClustering";

    public static HostingMode UsePlatformSilo(this IHostApplicationBuilder builder, string module)
    {
        var config = builder.Configuration;
        var clustering = ModuleDatabase.AppConnectionString(config, ClusteringDatabase);
        var storage = ModuleDatabase.AppConnectionString(config, module);

        var existing = builder.Services.FirstOrDefault(s => s.ServiceType == typeof(HostingMode))?.ImplementationInstance as HostingMode;
        var mode = existing ?? CreateMode(builder, clustering);

        builder.UseOrleans(silo => Configure(silo, config, mode, existing is null, clustering, module, storage));

        if (storage is not null)
        {
            builder.CheckModuleLogin(module, storage);
        }

        return mode;
    }

    static void Configure(ISiloBuilder silo, IConfiguration config, HostingMode mode, bool first, string? clustering, string module, string? storage)
    {
        if (first)
        {
            ConfigureCluster(silo, config, mode, clustering);
        }

        AddStorage(silo, mode, module, storage);
    }

    static void AddStorage(ISiloBuilder silo, HostingMode mode, string module, string? storage)
    {
        if (mode.Storage == HostingMode.InMemory)
        {
            silo.AddMemoryGrainStorage(module);
            return;
        }

        silo.AddAdoNetGrainStorage(module, options => options.Configure<Serializer>((o, serializer) =>
        {
            o.Invariant = "Npgsql";
            o.ConnectionString = storage ?? throw new InvalidOperationException($"No connection string for '{module}'.");
            o.GrainStorageSerializer = new OrleansGrainStorageSerializer(serializer);
        }));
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
