using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Platform.Cli;
using Platform.Core;
using Telesales.Core;
using Telesales.Mcp;
using Telesales.Postgres;

namespace Telesales.Cli;

public sealed class TelesalesCli : ICliModule
{
    public static void Bind(CliServices services) =>
        services.Add<ITelesales>(s => s.Settings.IsLocal
            ? new TelesalesOps(new TelesalesStore(s.Source(Sales.Module)), s.Get<IClock>(), s.Get<IIds>(), s.Get<IChanges>())
            : new TelesalesHttp(s.Get<PlatHttp>()));

    public static void Tools(IMcpServerBuilder mcp, CliServices cli)
    {
        mcp.Services.AddSingleton(cli.Get<ITelesales>());
        mcp.WithTools<TelesalesTools>().WithResources<TelesalesSurfaces>();
    }
}

public sealed class TelesalesHttp(PlatHttp http) : ITelesales
{
    const string Root = "/api/telesales";

    public Task<Result<CampaignList>> Campaigns(Caller caller, CancellationToken ct) =>
        http.Get(Root + "/campaigns", TelesalesJson.Default.CampaignList, ct);

    public Task<Result<Campaign>> Campaign(Caller caller, Guid id, CancellationToken ct) =>
        http.Get(Root + "/campaigns/" + id, TelesalesJson.Default.Campaign, ct);

    public Task<Result<Campaign>> AddCampaign(Caller caller, CampaignRequest request, CancellationToken ct) =>
        http.Post(Root + "/campaigns", request, TelesalesJson.Default.CampaignRequest, TelesalesJson.Default.Campaign, ct);

    public Task<Result<Campaign>> SetCampaign(Caller caller, Guid id, CampaignRequest request, CancellationToken ct) =>
        http.Put(Root + "/campaigns/" + id, request, TelesalesJson.Default.CampaignRequest, TelesalesJson.Default.Campaign, ct);

    public Task<Result<LeadList>> Leads(Caller caller, LeadQuery query, CancellationToken ct) =>
        http.Get(Root + "/leads" + Query.Of(("campaign", query.Campaign?.ToString()), ("status", query.Status), ("after", query.After?.ToString()), ("limit", query.Limit.ToString())),
            TelesalesJson.Default.LeadList, ct);

    public Task<Result<Lead>> Lead(Caller caller, Guid id, CancellationToken ct) =>
        http.Get(Root + "/leads/" + id, TelesalesJson.Default.Lead, ct);

    public Task<Result<Lead>> AddLead(Caller caller, LeadRequest request, CancellationToken ct) =>
        http.Post(Root + "/leads", request, TelesalesJson.Default.LeadRequest, TelesalesJson.Default.Lead, ct);

    public Task<Result<Lead>> EditLead(Caller caller, Guid id, LeadEdit edit, CancellationToken ct) =>
        http.Put(Root + "/leads/" + id, edit, TelesalesJson.Default.LeadEdit, TelesalesJson.Default.Lead, ct);

    public Task<Result<Lead>> Next(Caller caller, string? agent, Guid? campaign, CancellationToken ct) =>
        http.Post(Root + "/agent/next" + Query.Of(("agent", agent), ("campaign", campaign?.ToString())), TelesalesJson.Default.Lead, ct);

    public Task<Result<LeadCard>> Card(Caller caller, string? agent, CancellationToken ct) =>
        http.Get(Root + "/agent/card" + Query.Of(("agent", agent)), TelesalesJson.Default.LeadCard, ct);

    public Task<Result<CallLogged>> Log(Caller caller, string? agent, CallRequest request, CancellationToken ct) =>
        http.Post(Root + "/calls" + Query.Of(("agent", agent)), request, TelesalesJson.Default.CallRequest, TelesalesJson.Default.CallLogged, ct);

    public Task<Result<CallList>> Calls(Caller caller, CallQuery query, CancellationToken ct) =>
        http.Get(Root + "/calls" + Query.Of(("lead", query.Lead?.ToString()), ("agent", query.Agent), ("day", query.Day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            ("after", query.After?.ToString()), ("limit", query.Limit.ToString())), TelesalesJson.Default.CallList, ct);

    public Task<Result<Panel>> Panel(Caller caller, DateOnly? day, CancellationToken ct) =>
        http.Get(Root + "/panel" + Query.Of(("day", day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))), TelesalesJson.Default.Panel, ct);

    public Task<Result<AuditList>> Audit(Caller caller, Page page, CancellationToken ct) =>
        http.Get(Root + "/audit" + Query.Of(("after", page.After?.ToString()), ("limit", page.Limit.ToString())), TelesalesJson.Default.AuditList, ct);
}

static class Query
{
    public static string Of(params (string Name, string? Value)[] pairs)
    {
        var given = pairs.Where(p => p.Value is not null).Select(p => p.Name + "=" + Uri.EscapeDataString(p.Value!)).ToList();
        return given.Count == 0 ? "" : "?" + string.Join("&", given);
    }
}
