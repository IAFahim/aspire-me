using System.Collections.Immutable;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Office.Core;
using Office.Mcp;
using Office.Postgres;
using Platform.Core;
using Platform.Data;
using Platform.Modules;

namespace Office.Module;

public sealed class OfficeModule : IModule
{
    public static string Name => Staff.Module;

    public static ImmutableArray<ModuleRole> Roles => Staff.Roles;

    public static void AddServices(IHostApplicationBuilder builder)
    {
        AddStore(builder);
        builder.Services.AddSingleton<IOffice, OfficeOps>();
        builder.Services.AddMcpServer().WithTools<OfficeTools>().WithResources<OfficeSurfaces>();
        builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.TypeInfoResolverChain.Insert(0, OfficeJson.Default));
    }

    public static void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        MapPeople(endpoints.MapGroup("/people"));
        MapLeave(endpoints.MapGroup("/leave"));
        MapAssets(endpoints.MapGroup("/assets"));
        endpoints.MapGet("/out-this-week", (DateOnly? week, IOffice ops, HttpContext http, CancellationToken ct) =>
            ops.OutThisWeek(http.Caller(), week, ct).ToHttp());
        endpoints.MapGet("/agent/out-this-week", async (DateOnly? week, IOffice ops, HttpContext http, CancellationToken ct) =>
            Agent.Payload(OfficeTools.OutThisWeekSurface, await ops.OutThisWeek(http.Caller(), week, ct), OfficeJson.Default.OutThisWeek));
    }

    static void AddStore(IHostApplicationBuilder builder)
    {
        if (builder.Environment.IsDevelopment() && ModuleDatabase.AppConnectionString(builder.Configuration, Staff.Module) is null)
        {
            builder.Services.AddSingleton<IOfficeStore, MemoryStore>();
            return;
        }

        builder.UseModuleDatabase(Staff.Module, source => new OfficeStore(source));
        builder.Services.AddSingleton<IOfficeStore>(s => s.GetRequiredService<OfficeStore>());
    }

    static void MapPeople(RouteGroupBuilder people)
    {
        people.MapGet("/", (string? team, IOffice ops, HttpContext http, CancellationToken ct) =>
            ops.People(http.Caller(), team, ct).ToHttp());
        people.MapGet("/{account}", (string account, IOffice ops, HttpContext http, CancellationToken ct) =>
            ops.Person(http.Caller(), account, ct).ToHttp());
        people.MapPost("/", (NewPerson body, IOffice ops, HttpContext http, CancellationToken ct) =>
            ops.AddPerson(http.Caller(), body, ct).ToHttpCreated(p => "/api/office/people/" + Uri.EscapeDataString(p.Account)));
        people.MapPut("/{account}", (string account, PersonChange body, IOffice ops, HttpContext http, CancellationToken ct) =>
            ops.ChangePerson(http.Caller(), account, body, ct).ToHttp());
    }

    static void MapLeave(RouteGroupBuilder leave)
    {
        leave.MapGet("/", (string? account, string? status, IOffice ops, HttpContext http, CancellationToken ct) =>
            ops.Leaves(http.Caller(), account, status, ct).ToHttp());
        leave.MapGet("/{id:guid}", (Guid id, IOffice ops, HttpContext http, CancellationToken ct) =>
            ops.Leave(http.Caller(), id, ct).ToHttp());
        leave.MapPost("/", (NewLeave body, IOffice ops, HttpContext http, CancellationToken ct) =>
            ops.RequestLeave(http.Caller(), body, ct).ToHttpCreated(l => "/api/office/leave/" + l.Id));
        leave.MapPost("/{id:guid}/approve", (Guid id, IOffice ops, HttpContext http, CancellationToken ct) =>
            ops.Approve(http.Caller(), id, ct).ToHttp());
        leave.MapPost("/{id:guid}/decline", (Guid id, IOffice ops, HttpContext http, CancellationToken ct) =>
            ops.Decline(http.Caller(), id, ct).ToHttp());
    }

    static void MapAssets(RouteGroupBuilder assets)
    {
        assets.MapGet("/", (IOffice ops, HttpContext http, CancellationToken ct) =>
            ops.Assets(http.Caller(), ct).ToHttp());
        assets.MapGet("/{tag}", (string tag, IOffice ops, HttpContext http, CancellationToken ct) =>
            ops.Asset(http.Caller(), tag, ct).ToHttp());
        assets.MapPost("/", (NewAsset body, IOffice ops, HttpContext http, CancellationToken ct) =>
            ops.AddAsset(http.Caller(), body, ct).ToHttpCreated(a => "/api/office/assets/" + Uri.EscapeDataString(a.Tag)));
        assets.MapPost("/{tag}/assign", (string tag, string account, IOffice ops, HttpContext http, CancellationToken ct) =>
            ops.Assign(http.Caller(), tag, account, ct).ToHttp());
        assets.MapPost("/{tag}/return", (string tag, IOffice ops, HttpContext http, CancellationToken ct) =>
            ops.Return(http.Caller(), tag, ct).ToHttp());
        assets.MapGet("/{tag}/history", (string tag, IOffice ops, HttpContext http, CancellationToken ct) =>
            ops.History(http.Caller(), tag, ct).ToHttp());
    }
}
