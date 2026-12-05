using System.ComponentModel;
using Directory.Core;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Platform.Core;
using Platform.Mcp;

namespace Directory.Mcp;

[McpServerToolType]
public sealed class DirectoryTools(IDirectory ops, ICallerSource caller)
{
    public static readonly Surface DeskSurface = new(Names.Module, "desk", Templates.Read(typeof(DirectoryTools).Assembly, "desk.a2ui.json"));

    [McpServerTool(Name = "directory_ous", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("List the organizational units (OUs): path, distinguished name and description. The domain root has the empty path.")]
    public Task<CallToolResult> Ous(CancellationToken ct = default) =>
        ops.Ous(caller.Current, ct).ToTool(DirectoryJson.Default.OuList);

    [McpServerTool(Name = "directory_users", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("List user accounts, optionally only those in one OU.")]
    public Task<CallToolResult> Users([Description("Only users in this OU path, for example corp/sales.")] string? ou = null, CancellationToken ct = default) =>
        ops.Users(caller.Current, ou, ct).ToTool(DirectoryJson.Default.UserList);

    [McpServerTool(Name = "directory_user", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Read one user: account, OU, direct groups, every group reached through nesting, and the roles those groups grant.")]
    public Task<CallToolResult> User([Description("Account name (sAMAccountName).")] string account, CancellationToken ct = default) =>
        ops.User(caller.Current, account, ct).ToTool(DirectoryJson.Default.UserDetail);

    [McpServerTool(Name = "directory_groups", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("List security groups.")]
    public Task<CallToolResult> Groups(CancellationToken ct = default) =>
        ops.Groups(caller.Current, ct).ToTool(DirectoryJson.Default.GroupList);

    [McpServerTool(Name = "directory_group", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Read one group: its direct members (users and groups) and the roles granted to it.")]
    public Task<CallToolResult> Group([Description("Group name.")] string name, CancellationToken ct = default) =>
        ops.Group(caller.Current, name, ct).ToTool(DirectoryJson.Default.GroupDetail);

    [McpServerTool(Name = "directory_computers", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("List joined computers with their OS, OU and last logon.")]
    public Task<CallToolResult> Computers(CancellationToken ct = default) =>
        ops.Computers(caller.Current, ct).ToTool(DirectoryJson.Default.ComputerList);

    [McpServerTool(Name = "directory_policies", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("List group policies, their settings and the OUs they are linked to.")]
    public Task<CallToolResult> Policies(CancellationToken ct = default) =>
        ops.Policies(caller.Current, ct).ToTool(DirectoryJson.Default.PolicyList);

    [McpServerTool(Name = "directory_effective", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("The effective policy of a user or a computer: each setting with the OU and policy it came from (nearer OU wins).")]
    public Task<CallToolResult> Effective(
        [Description("user or computer.")] string kind,
        [Description("Account name or computer name.")] string name,
        CancellationToken ct = default) =>
        ops.EffectiveFor(caller.Current, kind, name, ct).ToTool(DirectoryJson.Default.Effective);

    [McpServerTool(Name = "directory_desk", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("What a user sees at a computer: installed modules, then the computer's apps policy, then the user's, each with its source OU. Renders as a2ui://directory/desk.")]
    public Task<CallToolResult> Desk(
        [Description("Computer name, for example PC-042.")] string computer,
        [Description("Account name, for example alice.")] string user,
        CancellationToken ct = default) =>
        ops.Desk(caller.Current, computer, user, ct).ToSurface(DirectoryJson.Default.Desk, DeskSurface);

    [McpServerTool(Name = "directory_audit", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [McpMeta("role", Names.Admin)]
    [Description("The newest audit events: sign-ins, logons, joins and changes. Needs the role directory.admin.")]
    public Task<CallToolResult> Audit([Description("How many events, 1 to 1000.")] int limit = 50, CancellationToken ct = default) =>
        ops.Audit(caller.Current, limit, ct).ToTool(DirectoryJson.Default.AuditLog);
}

[McpServerResourceType]
public sealed class DirectorySurfaces
{
    [McpServerResource(UriTemplate = "a2ui://directory/desk", Name = "directory_desk_surface", MimeType = Surface.MimeType)]
    [Description("A2UI v1.0 template for the desk funnel. Data comes from the directory_desk tool.")]
    public static ResourceContents Desk() => DirectoryTools.DeskSurface.Contents();
}
