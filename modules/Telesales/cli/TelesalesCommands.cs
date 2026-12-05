using System.Diagnostics;
using System.Globalization;
using ConsoleAppFramework;
using Platform.Cli;
using Platform.Core;
using Telesales.Core;

namespace Telesales.Cli;

/// <summary>Campaigns: plat telesales campaigns ...</summary>
[RegisterCommands("telesales campaigns")]
public sealed class TelesalesCampaignCommands(ITelesales ops, ICallerSource caller)
{
    /// <summary>List every campaign, oldest first.</summary>
    /// <param name="json">Print JSON instead of a table.</param>
    public async Task<int> List(bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Campaigns(caller.Current, cancellationToken), json, TelesalesJson.Default.CampaignList,
            l => Output.Table(["id", "name", "active", "created"], l.Campaigns.Select(c => (IReadOnlyList<string?>)[c.Id.ToString(), c.Name, c.Active ? "yes" : "no", Output.When(c.CreatedAt)]),
                "No campaigns yet. Add one: plat telesales campaigns add \"Spring renewals\""));

    /// <summary>Show one campaign. Exits 2 if there is none with that id.</summary>
    /// <param name="id">Campaign id.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Get([Argument] Guid id, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Campaign(caller.Current, id, cancellationToken), json, TelesalesJson.Default.Campaign, Show.Campaign);

    /// <summary>Create a campaign. Needs telesales.lead.</summary>
    /// <param name="name">Campaign name, unique, 1 to 100 characters.</param>
    /// <param name="inactive">Create it switched off: agents get none of its leads yet.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Add([Argument] string name, bool inactive = false, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.AddCampaign(caller.Current, new CampaignRequest(name, !inactive), cancellationToken), json, TelesalesJson.Default.Campaign, Show.Campaign);

    /// <summary>Rename a campaign, or switch it on or off. Needs telesales.lead.</summary>
    /// <param name="id">Campaign id.</param>
    /// <param name="name">The campaign's name (give the current one to keep it).</param>
    /// <param name="inactive">Switch it off; leave out to switch it on.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Set([Argument] Guid id, string name, bool inactive = false, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.SetCampaign(caller.Current, id, new CampaignRequest(name, !inactive), cancellationToken), json, TelesalesJson.Default.Campaign, Show.Campaign);
}

/// <summary>Leads: plat telesales leads ...</summary>
[RegisterCommands("telesales leads")]
public sealed class TelesalesLeadCommands(ITelesales ops, ICallerSource caller)
{
    /// <summary>List leads, oldest first.</summary>
    /// <param name="campaign">Only this campaign's leads.</param>
    /// <param name="status">Only leads with this status: new, contacted, callback, won or lost.</param>
    /// <param name="after">Start after this lead id (the "next" a page printed).</param>
    /// <param name="limit">At most this many, 1 to 500.</param>
    /// <param name="json">Print JSON instead of a table.</param>
    public async Task<int> List(Guid? campaign = null, string? status = null, Guid? after = null, int limit = Sales.DefaultLimit, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Leads(caller.Current, new LeadQuery(campaign, status, after, limit), cancellationToken), json, TelesalesJson.Default.LeadList, Show.Leads);

    /// <summary>Show one lead. Exits 2 if there is none with that id.</summary>
    /// <param name="id">Lead id.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Get([Argument] Guid id, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Lead(caller.Current, id, cancellationToken), json, TelesalesJson.Default.Lead, Show.Lead);

    /// <summary>Add a lead to a campaign. Needs telesales.lead.</summary>
    /// <param name="name">The person's name.</param>
    /// <param name="campaign">Campaign id.</param>
    /// <param name="phone">Phone number: digits, spaces, '+', '-', '(' or ')'.</param>
    /// <param name="company">Company, optional.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Add([Argument] string name, Guid campaign, string phone, string? company = null, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.AddLead(caller.Current, new LeadRequest(campaign, name, company, phone), cancellationToken), json, TelesalesJson.Default.Lead, Show.Lead);

    /// <summary>Change a lead's name, company or phone. Needs telesales.lead.</summary>
    /// <param name="id">Lead id.</param>
    /// <param name="name">The person's name.</param>
    /// <param name="phone">Phone number.</param>
    /// <param name="company">Company, optional.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Edit([Argument] Guid id, string name, string phone, string? company = null, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.EditLead(caller.Current, id, new LeadEdit(name, company, phone), cancellationToken), json, TelesalesJson.Default.Lead, Show.Lead);

    /// <summary>Take the next lead and hold it for 10 minutes. Due callbacks come first; a lead you already hold comes back. Exits 2 if none is waiting.</summary>
    /// <param name="campaign">Only from this campaign.</param>
    /// <param name="agent">Act as this agent. Needs telesales.lead (or the operator); audited.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Next(Guid? campaign = null, string? agent = null, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Next(caller.Current, agent, campaign, cancellationToken), json, TelesalesJson.Default.Lead, Show.Lead);

    /// <summary>Show the lead you hold now and its last calls.</summary>
    /// <param name="agent">Show this agent's card. Needs telesales.lead (or the operator); audited.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Card(string? agent = null, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Card(caller.Current, agent, cancellationToken), json, TelesalesJson.Default.LeadCard, Show.Card);
}

/// <summary>Calls: plat telesales calls ...</summary>
[RegisterCommands("telesales calls")]
public sealed class TelesalesCallCommands(ITelesales ops, ICallerSource caller)
{
    /// <summary>List calls, oldest first.</summary>
    /// <param name="lead">Only calls on this lead.</param>
    /// <param name="agent">Only this agent's calls.</param>
    /// <param name="day">Only calls on this day, yyyy-MM-dd (UTC).</param>
    /// <param name="after">Start after this call id.</param>
    /// <param name="limit">At most this many, 1 to 500.</param>
    /// <param name="json">Print JSON instead of a table.</param>
    public async Task<int> List(Guid? lead = null, string? agent = null, DateOnly? day = null, Guid? after = null, int limit = Sales.DefaultLimit, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Calls(caller.Current, new CallQuery(lead, agent, day, after, limit), cancellationToken), json, TelesalesJson.Default.CallList, Show.Calls);

    /// <summary>Log a call on the lead you hold. The lead's status follows the outcome; exits 3 (409) if your lease ran out.</summary>
    /// <param name="lead">Lead id.</param>
    /// <param name="outcome">no-answer, connected, callback, won or lost.</param>
    /// <param name="seconds">How long the call took.</param>
    /// <param name="notes">Notes, at most 2000 characters.</param>
    /// <param name="callback">When to call back (ISO 8601, in the future). Required for the callback outcome, refused otherwise.</param>
    /// <param name="agent">Log as this agent. Needs telesales.lead (or the operator); audited.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Log([Argument] Guid lead, string outcome, int seconds = 0, string? notes = null, DateTimeOffset? callback = null, string? agent = null, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Log(caller.Current, agent, new CallRequest(lead, outcome, seconds, notes, callback), cancellationToken), json, TelesalesJson.Default.CallLogged, Show.Logged);

    /// <summary>Time a call you place yourself (there is no telephony): prints the number, waits for Enter when you hang up, then logs the outcome with the measured seconds.</summary>
    /// <param name="lead">Lead id.</param>
    /// <param name="outcome">no-answer, connected, callback, won or lost.</param>
    /// <param name="notes">Notes, at most 2000 characters.</param>
    /// <param name="callback">When to call back, for the callback outcome.</param>
    /// <param name="agent">Log as this agent. Needs telesales.lead (or the operator); audited.</param>
    public async Task<int> Dial([Argument] Guid lead, string outcome, string? notes = null, DateTimeOffset? callback = null, string? agent = null, CancellationToken cancellationToken = default)
    {
        var found = await ops.Lead(caller.Current, lead, cancellationToken);
        if (!found.Ok)
        {
            return Output.Fail(found.Errors);
        }

        Console.WriteLine("dial " + found.Value!.Phone + " (" + found.Value.Name + ") yourself; press Enter when you hang up.");
        var timer = Stopwatch.StartNew();
        Console.ReadLine();
        var seconds = (int)Math.Round(timer.Elapsed.TotalSeconds);
        return Output.Show(await ops.Log(caller.Current, agent, new CallRequest(lead, outcome, seconds, notes, callback), cancellationToken), false, TelesalesJson.Default.CallLogged, Show.Logged);
    }
}

/// <summary>Telesales: plat telesales panel, plat telesales audit.</summary>
[RegisterCommands("telesales")]
public sealed class TelesalesCommands(ITelesales ops, ICallerSource caller)
{
    /// <summary>The day's panel (UTC): calls, connects, wins, conversion, callbacks due, each agent and calls per hour.</summary>
    /// <param name="day">Day, yyyy-MM-dd (UTC). Today if left out.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Panel(DateOnly? day = null, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Panel(caller.Current, day, cancellationToken), json, TelesalesJson.Default.Panel, Show.Panel);

    /// <summary>Who acted as which agent, oldest first. Needs telesales.lead.</summary>
    /// <param name="after">Start after this entry id.</param>
    /// <param name="limit">At most this many, 1 to 500.</param>
    /// <param name="json">Print JSON instead of a table.</param>
    public async Task<int> Audit(Guid? after = null, int limit = Sales.DefaultLimit, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Audit(caller.Current, new Page(after, limit), cancellationToken), json, TelesalesJson.Default.AuditList,
            a => Output.Table(["id", "when", "actor", "as", "action", "subject"],
                a.Entries.Select(e => (IReadOnlyList<string?>)[e.Id.ToString(), Output.When(e.At), e.Actor, e.AsAgent, e.Action, e.Subject]), "No one has acted as another agent."));
}

static class Show
{
    public static void Campaign(Campaign c) =>
        Output.Fields(("campaign", c.Id.ToString()), ("name", c.Name), ("active", c.Active ? "yes" : "no"), ("created", Output.When(c.CreatedAt)));

    public static void Lead(Lead l) => Output.Fields(
        ("lead", l.Id.ToString()), ("name", l.Name), ("company", l.Company), ("phone", l.Phone), ("status", Kinds.Name(l.Status)),
        ("campaign", l.Campaign.ToString()), ("callback at", Output.When(l.CallbackAt)), ("held by", l.HeldBy), ("lease until", Output.When(l.LeaseUntil)));

    public static void Leads(LeadList list)
    {
        Output.Table(["id", "name", "company", "phone", "status", "held by"],
            list.Leads.Select(l => (IReadOnlyList<string?>)[l.Id.ToString(), l.Name, l.Company, l.Phone, Kinds.Name(l.Status), l.HeldBy]), "No leads.");
        Next(list.Next);
    }

    public static void Calls(CallList list)
    {
        Output.Table(["id", "when", "agent", "lead", "outcome", "seconds", "notes"],
            list.Calls.Select(c => (IReadOnlyList<string?>)[c.Id.ToString(), Output.When(c.At), c.Agent, c.Lead.ToString(), Kinds.Name(c.Outcome), c.Seconds.ToString(CultureInfo.InvariantCulture), c.Notes]),
            "No calls.");
        Next(list.Next);
    }

    public static void Logged(CallLogged logged) =>
        Console.WriteLine("logged " + Kinds.Name(logged.Call.Outcome) + " (" + logged.Call.Seconds + " s) on " + logged.Lead.Name + "; status now " + Kinds.Name(logged.Lead.Status));

    public static void Card(LeadCard card)
    {
        Output.Fields(("agent", card.Agent), ("lead", card.Headline), ("campaign", card.Campaign), ("company", card.Company), ("phone", card.Phone),
            ("status", card.Status is { } s ? Kinds.Name(s) : null), ("lease until", Output.When(card.LeaseUntil)), ("id", card.Lead?.ToString()));
        foreach (var call in card.History)
        {
            Console.WriteLine("  " + Output.When(call.At) + "  " + call.Agent + "  " + Kinds.Name(call.Outcome) + "  " + call.Seconds + " s  " + call.Notes);
        }

        Console.WriteLine(card.Telephony);
    }

    public static void Panel(Panel p)
    {
        Output.Fields(("day", p.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), ("calls", N(p.Calls)), ("connects", N(p.Connects)), ("wins", N(p.Wins)),
            ("conversion", p.Conversion.ToString("P1", CultureInfo.InvariantCulture)), ("callbacks due", N(p.CallbacksDue)), ("talk", N(p.TalkSeconds) + " s"));
        Console.WriteLine();
        Output.Table(["agent", "calls", "connects", "wins", "talk s", "conversion"],
            p.Agents.Select(a => (IReadOnlyList<string?>)[a.Agent, N(a.Calls), N(a.Connects), N(a.Wins), N(a.TalkSeconds), a.Conversion.ToString("P1", CultureInfo.InvariantCulture)]),
            "No calls that day.");
        Console.WriteLine();
        Console.WriteLine("calls per hour (UTC): " + string.Join(" ", p.PerHour.Select((n, h) => h.ToString("00", CultureInfo.InvariantCulture) + ":" + n)));
    }

    static string N(long value) => value.ToString(CultureInfo.InvariantCulture);

    static void Next(Guid? next)
    {
        if (next is { } after)
        {
            Console.WriteLine("more: --after " + after);
        }
    }
}
