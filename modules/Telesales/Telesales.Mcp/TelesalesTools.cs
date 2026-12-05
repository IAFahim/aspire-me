using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Platform.Core;
using Platform.Mcp;
using Telesales.Core;

namespace Telesales.Mcp;

[McpServerToolType]
public sealed class TelesalesTools(ITelesales ops, ICallerSource caller)
{
    public const string AgentHelp = "Act as this agent (account name). Only the operator or a holder of telesales.lead may; every use is audited. Leave out to act as yourself.";

    public static readonly Surface LeadCard = new(Sales.Module, "lead-card", Templates.Read(typeof(TelesalesTools).Assembly, "lead-card.a2ui.json"));

    [McpServerTool(Name = "telesales_campaigns", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("List every campaign, oldest first.")]
    public Task<CallToolResult> Campaigns(CancellationToken ct = default) =>
        ops.Campaigns(caller.Current, ct).ToTool(TelesalesJson.Default.CampaignList);

    [McpServerTool(Name = "telesales_campaign_add", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [McpMeta("role", Sales.Lead)]
    [Description("Create a campaign. Needs telesales.lead.")]
    public Task<CallToolResult> AddCampaign(
        [Description("Campaign name, 1 to 100 characters, unique.")] string name,
        [Description("Whether agents get its leads now.")] bool active = true,
        CancellationToken ct = default) =>
        ops.AddCampaign(caller.Current, new CampaignRequest(name, active), ct).ToTool(TelesalesJson.Default.Campaign);

    [McpServerTool(Name = "telesales_campaign_set", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [McpMeta("role", Sales.Lead)]
    [Description("Rename a campaign or switch it on or off. Needs telesales.lead.")]
    public Task<CallToolResult> SetCampaign(
        [Description("Campaign id.")] Guid id,
        [Description("Campaign name.")] string name,
        [Description("Whether agents get its leads.")] bool active,
        CancellationToken ct = default) =>
        ops.SetCampaign(caller.Current, id, new CampaignRequest(name, active), ct).ToTool(TelesalesJson.Default.Campaign);

    [McpServerTool(Name = "telesales_leads", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("List leads, oldest first, optionally of one campaign or status. Page with 'after' (the 'next' of the previous page).")]
    public Task<CallToolResult> Leads(
        [Description("Campaign id.")] Guid? campaign = null,
        [Description("new, contacted, callback, won or lost.")] string? status = null,
        [Description("Start after this lead id.")] Guid? after = null,
        [Description("At most this many, 1 to 500.")] int limit = Sales.DefaultLimit,
        CancellationToken ct = default) =>
        ops.Leads(caller.Current, new LeadQuery(campaign, status, after, limit), ct).ToTool(TelesalesJson.Default.LeadList);

    [McpServerTool(Name = "telesales_lead_add", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [McpMeta("role", Sales.Lead)]
    [Description("Add a lead to a campaign. Needs telesales.lead.")]
    public Task<CallToolResult> AddLead(
        [Description("Campaign id.")] Guid campaign,
        [Description("Person's name.")] string name,
        [Description("Phone number: digits, spaces, '+', '-', '(' or ')'.")] string phone,
        [Description("Company, optional.")] string? company = null,
        CancellationToken ct = default) =>
        ops.AddLead(caller.Current, new LeadRequest(campaign, name, company, phone), ct).ToTool(TelesalesJson.Default.Lead);

    [McpServerTool(Name = "telesales_lead_edit", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [McpMeta("role", Sales.Lead)]
    [Description("Change a lead's name, company or phone. Needs telesales.lead.")]
    public Task<CallToolResult> EditLead(
        [Description("Lead id.")] Guid id,
        [Description("Person's name.")] string name,
        [Description("Phone number.")] string phone,
        [Description("Company, optional.")] string? company = null,
        CancellationToken ct = default) =>
        ops.EditLead(caller.Current, id, new LeadEdit(name, company, phone), ct).ToTool(TelesalesJson.Default.Lead);

    [McpServerTool(Name = "telesales_next", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [McpMeta("role", Sales.Agent)]
    [Description("Take the next lead to call and hold it for 10 minutes. Due callbacks come first. If you already hold a lead, you get it back. No telephony: call the number yourself, then log the outcome with telesales_log_call.")]
    public Task<CallToolResult> Next(
        [Description("Only from this campaign.")] Guid? campaign = null,
        [Description(AgentHelp)] string? agent = null,
        CancellationToken ct = default) =>
        ops.Next(caller.Current, agent, campaign, ct).ToTool(TelesalesJson.Default.Lead);

    [McpServerTool(Name = "telesales_lead_card", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("The lead you hold now, with its last calls. Also renders as the A2UI surface a2ui://telesales/lead-card.")]
    public Task<CallToolResult> Card([Description(AgentHelp)] string? agent = null, CancellationToken ct = default) =>
        ops.Card(caller.Current, agent, ct).ToSurface(TelesalesJson.Default.LeadCard, LeadCard);

    [McpServerTool(Name = "telesales_log_call", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [McpMeta("role", Sales.Agent)]
    [Description("Log a call on the lead you hold. The lead's status follows the outcome and its lease ends.")]
    public Task<CallToolResult> Log(
        [Description("Lead id.")] Guid lead,
        [Description("no-answer, connected, callback, won or lost.")] string outcome,
        [Description("How long the call took, in seconds.")] int seconds,
        [Description("Notes, at most 2000 characters.")] string? notes = null,
        [Description("When to call back (ISO 8601, in the future). Only for the callback outcome, and required there.")] DateTimeOffset? callbackAt = null,
        [Description(AgentHelp)] string? agent = null,
        CancellationToken ct = default) =>
        ops.Log(caller.Current, agent, new CallRequest(lead, outcome, seconds, notes, callbackAt), ct).ToTool(TelesalesJson.Default.CallLogged);

    [McpServerTool(Name = "telesales_calls", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("List calls, oldest first, optionally of one lead, one agent or one day (UTC).")]
    public Task<CallToolResult> Calls(
        [Description("Lead id.")] Guid? lead = null,
        [Description("Agent account name.")] string? agent = null,
        [Description("Day, yyyy-MM-dd (UTC).")] DateOnly? day = null,
        [Description("Start after this call id.")] Guid? after = null,
        [Description("At most this many, 1 to 500.")] int limit = Sales.DefaultLimit,
        CancellationToken ct = default) =>
        ops.Calls(caller.Current, new CallQuery(lead, agent, day, after, limit), ct).ToTool(TelesalesJson.Default.CallList);

    [McpServerTool(Name = "telesales_panel", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("The day's panel (UTC): calls, connects, wins, conversion (wins per connect), callbacks due, each agent, calls per hour.")]
    public Task<CallToolResult> Panel([Description("Day, yyyy-MM-dd (UTC). Today if left out.")] DateOnly? day = null, CancellationToken ct = default) =>
        ops.Panel(caller.Current, day, ct).ToTool(TelesalesJson.Default.Panel);

    [McpServerTool(Name = "telesales_audit", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [McpMeta("role", Sales.Lead)]
    [Description("Who acted as which agent, oldest first. Needs telesales.lead.")]
    public Task<CallToolResult> Audit(
        [Description("Start after this entry id.")] Guid? after = null,
        [Description("At most this many, 1 to 500.")] int limit = Sales.DefaultLimit,
        CancellationToken ct = default) =>
        ops.Audit(caller.Current, new Page(after, limit), ct).ToTool(TelesalesJson.Default.AuditList);
}

[McpServerResourceType]
public sealed class TelesalesSurfaces
{
    [McpServerResource(UriTemplate = "a2ui://telesales/lead-card", Name = "telesales_lead_card_surface", MimeType = Surface.MimeType)]
    [Description("A2UI v1.0 template for the lead card. Data comes from the telesales_lead_card tool.")]
    public static ResourceContents LeadCard() => TelesalesTools.LeadCard.Contents();
}
