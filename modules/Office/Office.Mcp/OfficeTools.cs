using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Office.Core;
using Platform.Core;
using Platform.Mcp;

namespace Office.Mcp;

[McpServerToolType]
public sealed class OfficeTools(IOffice ops, ICallerSource caller)
{
    public static readonly Surface OutThisWeekSurface = new(Staff.Module, "out-this-week", Templates.Read(typeof(OfficeTools).Assembly, "out-this-week.a2ui.json"));

    [McpServerTool(Name = "office_people", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("List people, oldest first. Optionally only one team.")]
    public Task<CallToolResult> People([Description("Optional team name.")] string? team = null, CancellationToken ct = default) =>
        ops.People(caller.Current, team, ct).ToTool(OfficeJson.Default.People);

    [McpServerTool(Name = "office_person", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Read one person by account name.")]
    public Task<CallToolResult> Person([Description("Account name.")] string account, CancellationToken ct = default) =>
        ops.Person(caller.Current, account, ct).ToTool(OfficeJson.Default.Person);

    [McpServerTool(Name = "office_person_add", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [McpMeta("role", Staff.Admin)]
    [Description("Add a person. Needs the role office.admin. The account name never changes afterwards.")]
    public Task<CallToolResult> AddPerson(
        [Description("Account name: 1 to 64 letters, digits, '-', '_' or '.'.")] string account,
        [Description("Display name, 1 to 100 characters.")] string displayName,
        [Description("Team, 1 to 64 characters.")] string team,
        [Description("Email address.")] string email,
        CancellationToken ct = default) =>
        ops.AddPerson(caller.Current, new NewPerson(account, displayName, team, email), ct).ToTool(OfficeJson.Default.Person);

    [McpServerTool(Name = "office_person_change", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [McpMeta("role", Staff.Admin)]
    [Description("Change a person's display name, team or email. Leave a field out to keep it. Needs the role office.admin.")]
    public Task<CallToolResult> ChangePerson(
        [Description("Account name.")] string account,
        [Description("New display name.")] string? displayName = null,
        [Description("New team.")] string? team = null,
        [Description("New email address.")] string? email = null,
        CancellationToken ct = default) =>
        ops.ChangePerson(caller.Current, account, new PersonChange(displayName, team, email), ct).ToTool(OfficeJson.Default.Person);

    [McpServerTool(Name = "office_leave_request", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Request leave from one day to another, both included. For yourself; for someone else it needs office.admin.")]
    public Task<CallToolResult> RequestLeave(
        [Description("Account name of the person going on leave.")] string account,
        [Description("First day of leave, yyyy-mm-dd.")] DateOnly from,
        [Description("Last day of leave, yyyy-mm-dd, on or after the first.")] DateOnly to,
        [Description("holiday, sick or other.")] string kind,
        [Description("Optional note, at most 200 characters.")] string? note = null,
        CancellationToken ct = default) =>
        ops.RequestLeave(caller.Current, new NewLeave(account, from, to, kind, note), ct).ToTool(OfficeJson.Default.Leave);

    [McpServerTool(Name = "office_leave_approve", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [McpMeta("role", Staff.Approver)]
    [Description("Approve a pending leave request. A decision is final. Needs the role office.approver.")]
    public Task<CallToolResult> Approve([Description("Leave request id.")] Guid id, CancellationToken ct = default) =>
        ops.Approve(caller.Current, id, ct).ToTool(OfficeJson.Default.Leave);

    [McpServerTool(Name = "office_leave_decline", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [McpMeta("role", Staff.Approver)]
    [Description("Decline a pending leave request. A decision is final. Needs the role office.approver.")]
    public Task<CallToolResult> Decline([Description("Leave request id.")] Guid id, CancellationToken ct = default) =>
        ops.Decline(caller.Current, id, ct).ToTool(OfficeJson.Default.Leave);

    [McpServerTool(Name = "office_leave", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Read one leave request by id.")]
    public Task<CallToolResult> Leave([Description("Leave request id.")] Guid id, CancellationToken ct = default) =>
        ops.Leave(caller.Current, id, ct).ToTool(OfficeJson.Default.Leave);

    [McpServerTool(Name = "office_leave_list", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("List leave requests, oldest first. Optionally one person's, or one status: pending, approved or declined.")]
    public Task<CallToolResult> Leaves(
        [Description("Optional account name.")] string? account = null,
        [Description("Optional status: pending, approved or declined.")] string? status = null,
        CancellationToken ct = default) =>
        ops.Leaves(caller.Current, account, status, ct).ToTool(OfficeJson.Default.Leaves);

    [McpServerTool(Name = "office_out_this_week", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Who is on approved leave in a week (Monday to Sunday). Also renders as the A2UI surface a2ui://office/out-this-week.")]
    public Task<CallToolResult> OutThisWeek([Description("Any day in the week, yyyy-mm-dd. Default: today.")] DateOnly? week = null, CancellationToken ct = default) =>
        ops.OutThisWeek(caller.Current, week, ct).ToSurface(OfficeJson.Default.OutThisWeek, OutThisWeekSurface);

    [McpServerTool(Name = "office_assets", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("List assets with who holds each, oldest first.")]
    public Task<CallToolResult> Assets(CancellationToken ct = default) =>
        ops.Assets(caller.Current, ct).ToTool(OfficeJson.Default.Assets);

    [McpServerTool(Name = "office_asset", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Read one asset by tag, with who holds it.")]
    public Task<CallToolResult> Asset([Description("Asset tag.")] string tag, CancellationToken ct = default) =>
        ops.Asset(caller.Current, tag, ct).ToTool(OfficeJson.Default.Asset);

    [McpServerTool(Name = "office_asset_add", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [McpMeta("role", Staff.Admin)]
    [Description("Add a laptop or phone. Needs the role office.admin.")]
    public Task<CallToolResult> AddAsset(
        [Description("Asset tag: 1 to 32 letters, digits, '-', '_' or '.'.")] string tag,
        [Description("laptop or phone.")] string kind,
        CancellationToken ct = default) =>
        ops.AddAsset(caller.Current, new NewAsset(tag, kind), ct).ToTool(OfficeJson.Default.Asset);

    [McpServerTool(Name = "office_asset_assign", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [McpMeta("role", Staff.Admin)]
    [Description("Give an asset to a person. An asset that is already assigned must be returned first. Needs the role office.admin.")]
    public Task<CallToolResult> Assign([Description("Asset tag.")] string tag, [Description("Account name.")] string account, CancellationToken ct = default) =>
        ops.Assign(caller.Current, tag, account, ct).ToTool(OfficeJson.Default.Asset);

    [McpServerTool(Name = "office_asset_return", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [McpMeta("role", Staff.Admin)]
    [Description("Take an asset back from whoever holds it. Needs the role office.admin.")]
    public Task<CallToolResult> Return([Description("Asset tag.")] string tag, CancellationToken ct = default) =>
        ops.Return(caller.Current, tag, ct).ToTool(OfficeJson.Default.Asset);

    [McpServerTool(Name = "office_asset_history", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Every assignment of one asset, oldest first.")]
    public Task<CallToolResult> History([Description("Asset tag.")] string tag, CancellationToken ct = default) =>
        ops.History(caller.Current, tag, ct).ToTool(OfficeJson.Default.AssetHistory);
}

[McpServerResourceType]
public sealed class OfficeSurfaces
{
    [McpServerResource(UriTemplate = "a2ui://office/out-this-week", Name = "office_out_this_week_surface", MimeType = Surface.MimeType)]
    [Description("A2UI v1.0 template for who is out this week. Data comes from the office_out_this_week tool.")]
    public static ResourceContents OutThisWeek() => OfficeTools.OutThisWeekSurface.Contents();
}
