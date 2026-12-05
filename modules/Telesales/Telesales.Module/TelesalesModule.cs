using System.Collections.Immutable;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Platform.Core;
using Platform.Data;
using Platform.Modules;
using Telesales.Core;
using Telesales.Mcp;
using Telesales.Postgres;

namespace Telesales.Module;

public sealed class TelesalesModule : IModule
{
    public static string Name => Sales.Module;

    public static ImmutableArray<ModuleRole> Roles => Sales.Roles;

    public static void AddServices(IHostApplicationBuilder builder)
    {
        builder.UseModuleDatabase(Sales.Module, source => new TelesalesStore(source));
        builder.Services.AddSingleton<ITelesalesStore>(s => s.GetRequiredService<TelesalesStore>());
        builder.Services.AddSingleton<ITelesales, TelesalesOps>();
        builder.Services.AddMcpServer().WithTools<TelesalesTools>().WithResources<TelesalesSurfaces>();
        builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.TypeInfoResolverChain.Insert(0, TelesalesJson.Default));
    }

    public static void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        Endpoints.Campaigns(endpoints.MapGroup("/campaigns"));
        Endpoints.Leads(endpoints.MapGroup("/leads"));
        Endpoints.Agent(endpoints.MapGroup("/agent"));
        Endpoints.Calls(endpoints.MapGroup("/calls"));
        endpoints.MapGet("/panel", (DateOnly? day, ITelesales ops, HttpContext http, CancellationToken ct) =>
            ops.Panel(http.Caller(), day, ct).ToHttp());
        endpoints.MapGet("/audit", (Guid? after, int? limit, ITelesales ops, HttpContext http, CancellationToken ct) =>
            ops.Audit(http.Caller(), new Page(after, limit ?? Sales.DefaultLimit), ct).ToHttp());
    }
}

static class Endpoints
{
    const string Root = "/api/" + Sales.Module;

    public static void Campaigns(RouteGroupBuilder group)
    {
        group.MapGet("/", (ITelesales ops, HttpContext http, CancellationToken ct) => ops.Campaigns(http.Caller(), ct).ToHttp());
        group.MapGet("/{id:guid}", (Guid id, ITelesales ops, HttpContext http, CancellationToken ct) => ops.Campaign(http.Caller(), id, ct).ToHttp());
        group.MapPost("/", (CampaignRequest body, ITelesales ops, HttpContext http, CancellationToken ct) =>
            ops.AddCampaign(http.Caller(), body, ct).ToHttpCreated(c => Root + "/campaigns/" + c.Id));
        group.MapPut("/{id:guid}", (Guid id, CampaignRequest body, ITelesales ops, HttpContext http, CancellationToken ct) =>
            ops.SetCampaign(http.Caller(), id, body, ct).ToHttp());
    }

    public static void Leads(RouteGroupBuilder group)
    {
        group.MapGet("/", (Guid? campaign, string? status, Guid? after, int? limit, ITelesales ops, HttpContext http, CancellationToken ct) =>
            ops.Leads(http.Caller(), new LeadQuery(campaign, status, after, limit ?? Sales.DefaultLimit), ct).ToHttp());
        group.MapGet("/{id:guid}", (Guid id, ITelesales ops, HttpContext http, CancellationToken ct) => ops.Lead(http.Caller(), id, ct).ToHttp());
        group.MapPost("/", (LeadRequest body, ITelesales ops, HttpContext http, CancellationToken ct) =>
            ops.AddLead(http.Caller(), body, ct).ToHttpCreated(l => Root + "/leads/" + l.Id));
        group.MapPut("/{id:guid}", (Guid id, LeadEdit body, ITelesales ops, HttpContext http, CancellationToken ct) =>
            ops.EditLead(http.Caller(), id, body, ct).ToHttp());
    }

    public static void Agent(RouteGroupBuilder group)
    {
        group.MapPost("/next", (string? agent, Guid? campaign, ITelesales ops, HttpContext http, CancellationToken ct) =>
            ops.Next(http.Caller(), agent, campaign, ct).ToHttp());
        group.MapGet("/card", (string? agent, ITelesales ops, HttpContext http, CancellationToken ct) =>
            ops.Card(http.Caller(), agent, ct).ToHttp());
        group.MapGet("/lead-card", async (string? agent, ITelesales ops, HttpContext http, CancellationToken ct) =>
            Platform.Modules.Agent.Payload(TelesalesTools.LeadCard, await ops.Card(http.Caller(), agent, ct), TelesalesJson.Default.LeadCard));
    }

    public static void Calls(RouteGroupBuilder group)
    {
        group.MapGet("/", (Guid? lead, string? agent, DateOnly? day, Guid? after, int? limit, ITelesales ops, HttpContext http, CancellationToken ct) =>
            ops.Calls(http.Caller(), new CallQuery(lead, agent, day, after, limit ?? Sales.DefaultLimit), ct).ToHttp());
        group.MapPost("/", (string? agent, CallRequest body, ITelesales ops, HttpContext http, CancellationToken ct) =>
            ops.Log(http.Caller(), agent, body, ct).ToHttp());
    }
}
