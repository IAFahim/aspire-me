using System.Collections.Immutable;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Platform.Core;

namespace Platform.Modules;

public interface IModule
{
    static abstract string Name { get; }

    static virtual ImmutableArray<ModuleRole> Roles => [];

    static abstract void AddServices(IHostApplicationBuilder builder);

    static abstract void MapEndpoints(IEndpointRouteBuilder endpoints);
}

public sealed record ModuleInfo(string Name, ImmutableArray<ModuleRole> Roles);

public static class ModuleHostExtensions
{
    public const string ModulesKey = "Platform:Modules";

    public static ImmutableArray<string> Selected(IConfiguration configuration) =>
        [.. (configuration[ModulesKey] ?? "*").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.ToLowerInvariant())];

    public static bool IsEnabled<TModule>(IConfiguration configuration) where TModule : IModule =>
        Selects(Selected(configuration), TModule.Name);

    public static bool Selects(ImmutableArray<string> selected, string module) =>
        selected.IsEmpty || selected.Contains("*") || selected.Contains(module);

    public static TBuilder AddModule<TModule, TBuilder>(this TBuilder builder)
        where TModule : IModule
        where TBuilder : IHostApplicationBuilder
    {
        builder.Services.AddSingleton(new KnownModule(TModule.Name));
        if (IsEnabled<TModule>(builder.Configuration))
        {
            builder.Services.AddSingleton(new ModuleInfo(TModule.Name, TModule.Roles));
            TModule.AddServices(builder);
        }

        return builder;
    }

    public static RouteGroupBuilder MapModule<TModule>(this RouteGroupBuilder api) where TModule : IModule
    {
        var configuration = ((IEndpointRouteBuilder)api).ServiceProvider.GetRequiredService<IConfiguration>();
        if (IsEnabled<TModule>(configuration))
        {
            TModule.MapEndpoints(api.MapGroup("/" + TModule.Name).WithTags(TModule.Name));
        }

        return api;
    }

    public static void CheckSelection(IConfiguration configuration, IEnumerable<string> known)
    {
        var unknown = Selected(configuration).Except(["*", "none", .. known]).ToList();
        if (unknown.Count > 0)
        {
            throw new InvalidOperationException(
                "Platform:Modules names modules this host does not have: " + string.Join(", ", unknown) + ". Known: " + string.Join(", ", known) + ", or * or none.");
        }
    }
}

public sealed record KnownModule(string Name);
