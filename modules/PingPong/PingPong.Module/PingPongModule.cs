using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PingPong.Contracts;
using PingPong.Domain;
using Platform.Modules;
using Platform.Orleans;

namespace PingPong.Module;

/// <summary>Ping pong against Orleans grains: the platform's reference module and its only one with actors.</summary>
public sealed class PingPongModule : IModule
{
    public static string Name => Routes.Module;

    public static void AddServices(IHostApplicationBuilder builder)
    {
        // The silo is the platform's (one per host); this module adds its own grain storage, named "pingpong", on its
        // own database.
        builder.UsePlatformSilo(StorageNames.PingPong);
        // Source-generated JSON for every DTO, the same metadata the Native AOT CLI uses: reflection-free.
        builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.TypeInfoResolverChain.Insert(0, ContractsJson.Default));
    }

    public static void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPlayerEndpoints();
        endpoints.MapOpsEndpoints();
    }
}
