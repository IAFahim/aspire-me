using System;
using System.Threading;
using System.Threading.Tasks;
using Platform.Core;

namespace Telesales.Core;

public sealed class TelesalesOps(ITelesalesStore store, IClock clock, IIds ids, IChanges changes) : ITelesales
{
    public async Task<Result<CampaignList>> Campaigns(Caller caller, CancellationToken ct) => new CampaignList(await store.Campaigns(ct));

    public async Task<Result<Campaign>> Campaign(Caller caller, Guid id, CancellationToken ct) => Found(await store.Campaign(id, ct), "campaign");

    public async Task<Result<Campaign>> AddCampaign(Caller caller, CampaignRequest request, CancellationToken ct)
    {
        var errors = Rules.Campaign(caller, request);
        if (!errors.IsEmpty)
        {
            return errors;
        }

        var campaign = new Campaign(ids.Next(), Queue.Clean(request.Name)!, request.Active, clock.Now);
        return Announced(Stored(await store.AddCampaign(campaign, ct), "campaign"), "campaigns", c => c.Id);
    }

    public async Task<Result<Campaign>> SetCampaign(Caller caller, Guid id, CampaignRequest request, CancellationToken ct)
    {
        var errors = Rules.Campaign(caller, request);
        if (!errors.IsEmpty)
        {
            return errors;
        }

        return Announced(Stored(await store.SetCampaign(id, Queue.Clean(request.Name)!, request.Active, ct), "campaign"), "campaigns", c => c.Id);
    }

    public async Task<Result<LeadList>> Leads(Caller caller, LeadQuery query, CancellationToken ct)
    {
        var errors = Rules.Leads(query);
        if (!errors.IsEmpty)
        {
            return errors;
        }

        var filter = new LeadFilter(query.Campaign, Kinds.ParseStatus(query.Status), query.After, query.Limit);
        var leads = Queue.Visible(await store.Leads(filter, ct), clock.Now);
        return new LeadList(leads, Queue.Next(leads, query.Limit, l => l.Id));
    }

    public async Task<Result<Lead>> Lead(Caller caller, Guid id, CancellationToken ct) =>
        Found(await store.Lead(id, ct), "lead") is { Ok: true } found ? Queue.Visible(found.Value!, clock.Now) : NoSuch("lead");

    public async Task<Result<Lead>> AddLead(Caller caller, LeadRequest request, CancellationToken ct)
    {
        var errors = Rules.Lead(caller, request.Name, request.Company, request.Phone);
        if (!errors.IsEmpty)
        {
            return errors;
        }

        var lead = new Lead(ids.Next(), request.Campaign, Queue.Clean(request.Name)!, Queue.Clean(request.Company), Queue.Clean(request.Phone)!,
            LeadStatus.New, null, null, null, null, clock.Now);
        return Announced(Found(await store.AddLead(lead, ct), "campaign"), "leads", l => l.Id);
    }

    public async Task<Result<Lead>> EditLead(Caller caller, Guid id, LeadEdit edit, CancellationToken ct)
    {
        var errors = Rules.Lead(caller, edit.Name, edit.Company, edit.Phone);
        if (!errors.IsEmpty)
        {
            return errors;
        }

        var lead = await store.EditLead(id, Queue.Clean(edit.Name)!, Queue.Clean(edit.Company), Queue.Clean(edit.Phone)!, ct);
        return Announced(Found(lead, "lead"), "leads", l => l.Id);
    }

    public async Task<Result<Lead>> Next(Caller caller, string? agent, Guid? campaign, CancellationToken ct)
    {
        var who = Can.Agent(caller, agent);
        var errors = Rules.Next(caller, who);
        if (!errors.IsEmpty)
        {
            return errors;
        }

        var now = clock.Now;
        var lead = await store.Next(who, campaign, now, Queue.LeaseUntil(now), ct);
        await Audit(caller, who, "next", lead?.Id.ToString(), now, ct);
        return Announced<Lead>(lead is null ? Errors.NotFound("lead", "No lead is waiting.") : lead, "leads", l => l.Id);
    }

    public async Task<Result<LeadCard>> Card(Caller caller, string? agent, CancellationToken ct)
    {
        var who = Can.Agent(caller, agent);
        var errors = Rules.Card(caller, who);
        if (!errors.IsEmpty)
        {
            return errors;
        }

        var now = clock.Now;
        var lead = await store.Held(who, now, ct);
        await Audit(caller, who, "card", lead?.Id.ToString(), now, ct);
        return lead is null
            ? Cards.Empty(who)
            : Cards.Of(who, lead, await store.Campaign(lead.Campaign, ct), await store.History(lead.Id, Sales.HistoryLength, ct));
    }

    public async Task<Result<CallLogged>> Log(Caller caller, string? agent, CallRequest request, CancellationToken ct)
    {
        var who = Can.Agent(caller, agent);
        var now = clock.Now;
        var errors = Rules.Log(caller, who, request, now);
        if (!errors.IsEmpty)
        {
            return errors;
        }

        await Audit(caller, who, "log-call", request.Lead.ToString(), now, ct);
        var outcome = Kinds.ParseOutcome(request.Outcome)!.Value;
        var call = Queue.Call(ids.Next(), request.Lead, who, outcome, request, now);
        var lead = await store.Log(call, Queue.StatusAfter(outcome), ct);
        return lead is null ? await NotLogged(request.Lead, ct) : Announced<CallLogged>(new CallLogged(call, lead), "calls", c => c.Lead.Id);
    }

    public async Task<Result<CallList>> Calls(Caller caller, CallQuery query, CancellationToken ct)
    {
        var errors = Rules.Calls(query);
        if (!errors.IsEmpty)
        {
            return errors;
        }

        var filter = new CallFilter(query.Lead, query.Agent, Start(query.Day), End(query.Day), query.After, query.Limit);
        var calls = await store.Calls(filter, ct);
        return new CallList(calls, Queue.Next(calls, query.Limit, c => c.Id));
    }

    public async Task<Result<Panel>> Panel(Caller caller, DateOnly? day, CancellationToken ct)
    {
        var date = day ?? Panels.Today(clock.Now);
        return Panels.Build(date, await store.Panel(Panels.Start(date), Panels.End(date), ct));
    }

    public async Task<Result<AuditList>> Audit(Caller caller, Page page, CancellationToken ct)
    {
        var errors = Rules.Audit(caller, page);
        if (!errors.IsEmpty)
        {
            return errors;
        }

        var entries = await store.AuditEntries(page, ct);
        return new AuditList(entries, Queue.Next(entries, page.Limit, e => e.Id));
    }

    Task Audit(Caller caller, string agent, string action, string? subject, DateTimeOffset now, CancellationToken ct) =>
        Can.Acting(caller, agent)
            ? store.Audit(new AuditEntry(ids.Next(), caller.Account, agent, action, subject, now), ct)
            : Task.CompletedTask;

    async Task<Result<CallLogged>> NotLogged(Guid lead, CancellationToken ct) =>
        await store.Lead(lead, ct) is null
            ? NoSuch("lead")
            : Errors.Conflict("lead", "not_held", "You do not hold this lead: its lease ran out or another agent has it. Take the next lead.");

    Result<T> Announced<T>(Result<T> result, string topic, Func<T, Guid> subject)
    {
        if (result.Ok)
        {
            changes.Changed(Sales.Module, topic, subject(result.Value!).ToString());
        }

        return result;
    }

    static Result<T> Found<T>(T? value, string field) where T : class => value is null ? NoSuch(field) : value;

    static Result<T> Stored<T>(Saved<T> saved, string field) where T : class => saved switch
    {
        { Taken: true } => Errors.Conflict("name", "taken", "That name is taken."),
        { Value: { } value } => value,
        _ => NoSuch(field),
    };

    static Error NoSuch(string field) => Errors.NotFound(field, "No " + field + " with that id.");

    static DateTimeOffset? Start(DateOnly? day) => day is { } d ? Panels.Start(d) : null;

    static DateTimeOffset? End(DateOnly? day) => day is { } d ? Panels.End(d) : null;
}
