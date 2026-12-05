using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Platform.Modules;

/// <summary>
/// A module is a vertical slice (one product area) that plugs into a host. Static abstract members mean the host
/// composes modules with an explicit generic call chain: no assembly scanning, no reflection, Native AOT safe.
/// (A <c>List&lt;IModule&gt;</c> is impossible by design: CS8920.)
/// </summary>
public interface IModule
{
    /// <summary>Stable lowercase name: route prefix, config section, <c>Platform:Modules</c> switch value.</summary>
    static abstract string Name { get; }

    static abstract void AddServices(IHostApplicationBuilder builder);

    static abstract void MapEndpoints(IEndpointRouteBuilder endpoints);
}

public static class ModuleHostExtensions
{
    /// <summary>
    /// <c>Platform:Modules=shop,office</c> limits which modules this process runs (dev slim runs, tests, and a later
    /// split into a second process). Unset means all. A module whose dependency is switched off fails at startup,
    /// not at the first request, because the host validates the container on build.
    /// </summary>
    public static bool IsEnabled<TModule>(IConfiguration configuration) where TModule : IModule
    {
        var enabled = configuration["Platform:Modules"];
        return string.IsNullOrWhiteSpace(enabled)
               || enabled.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                   .Contains(TModule.Name, StringComparer.OrdinalIgnoreCase);
    }

    public static TBuilder AddModule<TModule, TBuilder>(this TBuilder builder)
        where TModule : IModule
        where TBuilder : IHostApplicationBuilder
    {
        if (IsEnabled<TModule>(builder.Configuration))
        {
            TModule.AddServices(builder);
        }

        return builder;
    }

    public static WebApplication MapModule<TModule>(this WebApplication app) where TModule : IModule
    {
        if (IsEnabled<TModule>(app.Configuration))
        {
            TModule.MapEndpoints(app.MapGroup("/" + TModule.Name));
        }

        return app;
    }
}
