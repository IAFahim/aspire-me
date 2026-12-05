using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Platform.Modules;

/// <summary>
/// A module is one product area in one folder (<c>modules/&lt;Name&gt;/</c>). Its name is everything at once: the
/// route prefix (<c>/api/&lt;name&gt;</c>), the database, the logins (<c>&lt;name&gt;_app</c>), the CLI verb and the
/// web route. Static abstract members mean the host composes modules with an explicit generic call chain: no assembly
/// scanning, no reflection, Native AOT safe. (A <c>List&lt;IModule&gt;</c> cannot be written: CS8920.)
/// </summary>
public interface IModule
{
    /// <summary>Stable lowercase name. Frozen once data exists: it names the database and its logins.</summary>
    static abstract string Name { get; }

    static abstract void AddServices(IHostApplicationBuilder builder);

    /// <summary>Maps the module's endpoints. The host has already put them under <c>/api/&lt;Name&gt;</c> and behind sign-in.</summary>
    static abstract void MapEndpoints(IEndpointRouteBuilder endpoints);
}

/// <summary>One per module the process runs. The web app asks for the list so it shows only what is running.</summary>
public sealed record ModuleInfo(string Name);

public static class ModuleHostExtensions
{
    /// <summary>
    /// <c>Platform:Modules=office,directory</c> limits which modules this process runs (slim dev runs, tests, a later
    /// split into a second process). Unset means all. A module whose dependency is switched off fails at startup, not
    /// at the first request, because the host validates the container on build.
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
            builder.Services.AddSingleton(new ModuleInfo(TModule.Name));
            TModule.AddServices(builder);
        }

        return builder;
    }

    /// <summary>Maps a module under <paramref name="api"/>, at <c>/&lt;Name&gt;</c>, if this process runs it.</summary>
    public static RouteGroupBuilder MapModule<TModule>(this RouteGroupBuilder api) where TModule : IModule
    {
        var configuration = ((IEndpointRouteBuilder)api).ServiceProvider.GetRequiredService<IConfiguration>();
        if (IsEnabled<TModule>(configuration))
        {
            TModule.MapEndpoints(api.MapGroup("/" + TModule.Name).WithTags(TModule.Name));
        }

        return api;
    }
}
