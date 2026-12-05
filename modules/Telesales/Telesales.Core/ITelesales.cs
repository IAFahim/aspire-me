using System;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Platform.Core;

namespace Telesales.Core;

public interface ITelesales
{
    Task<Result<CampaignList>> Campaigns(Caller caller, CancellationToken ct);

    Task<Result<Campaign>> Campaign(Caller caller, Guid id, CancellationToken ct);

    Task<Result<Campaign>> AddCampaign(Caller caller, CampaignRequest request, CancellationToken ct);

    Task<Result<Campaign>> SetCampaign(Caller caller, Guid id, CampaignRequest request, CancellationToken ct);

    Task<Result<LeadList>> Leads(Caller caller, LeadQuery query, CancellationToken ct);

    Task<Result<Lead>> Lead(Caller caller, Guid id, CancellationToken ct);

    Task<Result<Lead>> AddLead(Caller caller, LeadRequest request, CancellationToken ct);

    Task<Result<Lead>> EditLead(Caller caller, Guid id, LeadEdit edit, CancellationToken ct);

    Task<Result<Lead>> Next(Caller caller, string? agent, Guid? campaign, CancellationToken ct);

    Task<Result<LeadCard>> Card(Caller caller, string? agent, CancellationToken ct);

    Task<Result<CallLogged>> Log(Caller caller, string? agent, CallRequest request, CancellationToken ct);

    Task<Result<CallList>> Calls(Caller caller, CallQuery query, CancellationToken ct);

    Task<Result<Panel>> Panel(Caller caller, DateOnly? day, CancellationToken ct);

    Task<Result<AuditList>> Audit(Caller caller, Page page, CancellationToken ct);
}

public interface ITelesalesStore
{
    Task<ImmutableArray<Campaign>> Campaigns(CancellationToken ct);

    Task<Campaign?> Campaign(Guid id, CancellationToken ct);

    Task<Saved<Campaign>> AddCampaign(Campaign campaign, CancellationToken ct);

    Task<Saved<Campaign>> SetCampaign(Guid id, string name, bool active, CancellationToken ct);

    Task<ImmutableArray<Lead>> Leads(LeadFilter filter, CancellationToken ct);

    Task<Lead?> Lead(Guid id, CancellationToken ct);

    Task<Lead?> AddLead(Lead lead, CancellationToken ct);

    Task<Lead?> EditLead(Guid id, string name, string? company, string phone, CancellationToken ct);

    Task<Lead?> Next(string agent, Guid? campaign, DateTimeOffset now, DateTimeOffset until, CancellationToken ct);

    Task<Lead?> Held(string agent, DateTimeOffset now, CancellationToken ct);

    Task<Lead?> Log(Call call, LeadStatus status, CancellationToken ct);

    Task<ImmutableArray<Call>> Calls(CallFilter filter, CancellationToken ct);

    Task<ImmutableArray<Call>> History(Guid lead, int take, CancellationToken ct);

    Task<PanelData> Panel(DateTimeOffset from, DateTimeOffset to, CancellationToken ct);

    Task Audit(AuditEntry entry, CancellationToken ct);

    Task<ImmutableArray<AuditEntry>> AuditEntries(Page page, CancellationToken ct);
}
