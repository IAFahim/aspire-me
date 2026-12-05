using System.Collections.Immutable;
using ConsoleAppFramework;
using Directory.Core;
using Platform.Cli;
using Platform.Core;

namespace Directory.Cli;

/// <summary>Organizational units: plat directory ous ...</summary>
[RegisterCommands("directory ous")]
public sealed class DirectoryOuCommands(IDirectory ops, ICallerSource caller)
{
    /// <summary>List every OU with its distinguished name.</summary>
    /// <param name="json">Print JSON instead of a table.</param>
    public async Task<int> List(bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Ous(caller.Current, cancellationToken), json, DirectoryJson.Default.OuList,
            l => Output.Table(["path", "dn", "description"], l.Items.Select(o => (IReadOnlyList<string?>)[Paths.Label(o.Path), o.Dn, o.Description]), "No OUs."));

    /// <summary>Create an OU. Its parent must exist. Needs directory.admin.</summary>
    /// <param name="path">OU path, for example corp/sales.</param>
    /// <param name="description">-d, What the OU holds.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Add([Argument] string path, string? description = null, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.CreateOu(caller.Current, new NewOu(path, description), cancellationToken), json, DirectoryJson.Default.OrgUnit,
            o => Console.WriteLine("created " + o.Dn));

    /// <summary>Remove an empty OU. Needs directory.admin.</summary>
    /// <param name="path">OU path.</param>
    public async Task<int> Remove([Argument] string path, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.RemoveOu(caller.Current, path, cancellationToken), false, PlatformJson.Default.Done, _ => Console.WriteLine("removed " + path));
}

/// <summary>User accounts: plat directory users ...</summary>
[RegisterCommands("directory users")]
public sealed class DirectoryUserCommands(IDirectory ops, ICallerSource caller)
{
    /// <summary>List users.</summary>
    /// <param name="ou">Only users in this OU path.</param>
    /// <param name="json">Print JSON instead of a table.</param>
    public async Task<int> List(string? ou = null, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Users(caller.Current, ou, cancellationToken), json, DirectoryJson.Default.UserList,
            l => Output.Table(["account", "name", "ou", "state"], l.Items.Select(u => (IReadOnlyList<string?>)[u.Account, u.DisplayName, Paths.Label(u.Ou), Cli.Show.State(u)]), "No users."));

    /// <summary>Show one user with direct groups, nested groups and roles.</summary>
    /// <param name="account">Account name.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Show([Argument] string account, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.User(caller.Current, account, cancellationToken), json, DirectoryJson.Default.UserDetail, Cli.Show.User);

    /// <summary>Create a user. Reads the password from the terminal or one line of stdin. Needs directory.admin.</summary>
    /// <param name="account">Account name (sAMAccountName): a to z, 0 to 9, '.', '_' or '-', at most 20.</param>
    /// <param name="name">-n, Display name.</param>
    /// <param name="mail">Mail address.</param>
    /// <param name="ou">OU path. The domain root if left out.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Add([Argument] string account, string name, string? mail = null, string? ou = null, bool json = false, CancellationToken cancellationToken = default)
    {
        var password = Prompt.Read("password for " + account);
        return Output.Show(await ops.CreateUser(caller.Current, new NewUser(account, name, password, mail, ou), cancellationToken), json, DirectoryJson.Default.User,
            u => Console.WriteLine("created " + u.Dn));
    }

    /// <summary>Set a user's password. Reads it from the terminal or one line of stdin. Needs directory.admin.</summary>
    /// <param name="account">Account name.</param>
    public async Task<int> Password([Argument] string account, CancellationToken cancellationToken = default)
    {
        var password = Prompt.Read("new password for " + account);
        return Output.Show(await ops.SetPassword(caller.Current, account, password, cancellationToken), false, PlatformJson.Default.Done,
            _ => Console.WriteLine("password set for " + account));
    }

    /// <summary>Let a user sign in again. Needs directory.admin.</summary>
    /// <param name="account">Account name.</param>
    public async Task<int> Enable([Argument] string account, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.SetEnabled(caller.Current, account, true, cancellationToken), false, DirectoryJson.Default.User, u => Console.WriteLine(u.Account + ": " + Cli.Show.State(u)));

    /// <summary>Stop a user from signing in. Needs directory.admin.</summary>
    /// <param name="account">Account name.</param>
    public async Task<int> Disable([Argument] string account, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.SetEnabled(caller.Current, account, false, cancellationToken), false, DirectoryJson.Default.User, u => Console.WriteLine(u.Account + ": " + Cli.Show.State(u)));

    /// <summary>Clear a lockout. Needs directory.admin.</summary>
    /// <param name="account">Account name.</param>
    public async Task<int> Unlock([Argument] string account, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Unlock(caller.Current, account, cancellationToken), false, DirectoryJson.Default.User, u => Console.WriteLine(u.Account + ": unlocked"));
}

/// <summary>Security groups, membership and role grants: plat directory groups ...</summary>
[RegisterCommands("directory groups")]
public sealed class DirectoryGroupCommands(IDirectory ops, ICallerSource caller)
{
    /// <summary>List groups.</summary>
    /// <param name="json">Print JSON instead of a table.</param>
    public async Task<int> List(bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Groups(caller.Current, cancellationToken), json, DirectoryJson.Default.GroupList,
            l => Output.Table(["group", "ou", "description"], l.Items.Select(g => (IReadOnlyList<string?>)[g.Name, Paths.Label(g.Ou), g.Description]), "No groups."));

    /// <summary>Show a group's direct members and the roles granted to it.</summary>
    /// <param name="name">Group name.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Show([Argument] string name, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Group(caller.Current, name, cancellationToken), json, DirectoryJson.Default.GroupDetail, Cli.Show.Group);

    /// <summary>Create a group. Needs directory.admin.</summary>
    /// <param name="name">Group name.</param>
    /// <param name="ou">OU path. The domain root if left out.</param>
    /// <param name="description">-d, What the group is for.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Add([Argument] string name, string? ou = null, string? description = null, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.CreateGroup(caller.Current, new NewGroup(name, ou, description), cancellationToken), json, DirectoryJson.Default.Group,
            g => Console.WriteLine("created " + g.Dn));

    /// <summary>Add a user (or, with --group, a group) to a group. A cycle is refused. Needs directory.admin.</summary>
    /// <param name="group">The group to add to.</param>
    /// <param name="member">Account name, or group name with --group.</param>
    /// <param name="isGroup">-g|--group, The member is a group.</param>
    public async Task<int> AddMember([Argument] string group, [Argument] string member, bool isGroup = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.AddMember(caller.Current, group, Prompt.Member(member, isGroup), cancellationToken), false, PlatformJson.Default.Done,
            _ => Console.WriteLine(member + " is now a member of " + group));

    /// <summary>Remove a member from a group. Needs directory.admin.</summary>
    /// <param name="group">The group.</param>
    /// <param name="member">Account name, or group name with --group.</param>
    /// <param name="isGroup">-g|--group, The member is a group.</param>
    public async Task<int> RemoveMember([Argument] string group, [Argument] string member, bool isGroup = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.RemoveMember(caller.Current, group, Prompt.Member(member, isGroup), cancellationToken), false, PlatformJson.Default.Done,
            _ => Console.WriteLine(member + " left " + group));

    /// <summary>Grant a role to everyone the group reaches. Needs directory.admin.</summary>
    /// <param name="group">Group name.</param>
    /// <param name="role">Role, for example pingpong.admin.</param>
    public async Task<int> Grant([Argument] string group, [Argument] string role, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.GrantRole(caller.Current, group, role, cancellationToken), false, PlatformJson.Default.Done,
            _ => Console.WriteLine(group + " now grants " + role));

    /// <summary>Take a role grant away from a group. Needs directory.admin.</summary>
    /// <param name="group">Group name.</param>
    /// <param name="role">Role.</param>
    public async Task<int> Revoke([Argument] string group, [Argument] string role, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.RevokeRole(caller.Current, group, role, cancellationToken), false, PlatformJson.Default.Done,
            _ => Console.WriteLine(group + " no longer grants " + role));
}

/// <summary>Joined computers: plat directory computers ...</summary>
[RegisterCommands("directory computers")]
public sealed class DirectoryComputerCommands(IDirectory ops, ICallerSource caller)
{
    /// <summary>List joined computers.</summary>
    /// <param name="json">Print JSON instead of a table.</param>
    public async Task<int> List(bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Computers(caller.Current, cancellationToken), json, DirectoryJson.Default.ComputerList,
            l => Output.Table(["computer", "os", "ou", "last logon", "by"],
                l.Items.Select(c => (IReadOnlyList<string?>)[c.Name, c.Os, Paths.Label(c.Ou), Output.When(c.LastLogon), c.LastUser]), "No computers have joined."));

    /// <summary>Show one computer.</summary>
    /// <param name="name">Computer name.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Show([Argument] string name, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Computer(caller.Current, name, cancellationToken), json, DirectoryJson.Default.Computer,
            c => Output.Fields(("computer", c.Name), ("dn", c.Dn), ("os", c.Os), ("joined", Output.When(c.JoinedAt)), ("last logon", Output.When(c.LastLogon)), ("by", c.LastUser)));
}

/// <summary>Group Policy, simplified: plat directory policies ...</summary>
[RegisterCommands("directory policies")]
public sealed class DirectoryPolicyCommands(IDirectory ops, ICallerSource caller)
{
    /// <summary>List policies, their settings and links.</summary>
    /// <param name="json">Print JSON instead of a table.</param>
    public async Task<int> List(bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Policies(caller.Current, cancellationToken), json, DirectoryJson.Default.PolicyList,
            l => Output.Table(["policy", "settings", "linked to"], l.Items.Select(p => (IReadOnlyList<string?>)[p.Name, Cli.Show.Settings(p.Settings), string.Join(", ", p.Links.Select(Paths.Label))]), "No policies."));

    /// <summary>Create or replace a policy's settings. Settings left out are not set. Needs directory.admin.</summary>
    /// <param name="name">Policy name.</param>
    /// <param name="minPasswordLength">Minimum password length, 1 to 128.</param>
    /// <param name="screenLockMinutes">Screen lock after this many idle minutes, 0 to 1440.</param>
    /// <param name="usbStorage">USB storage: allow or deny. Left unset if not given.</param>
    /// <param name="wallpaper">Wallpaper, an https:// address.</param>
    /// <param name="apps">Modules to show: '*' or a comma-separated list.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Set([Argument] string name, int? minPasswordLength = null, int? screenLockMinutes = null, Usb usbStorage = Usb.Unset,
        string? wallpaper = null, string? apps = null, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.PutPolicy(caller.Current, name, new PolicySettings(minPasswordLength, screenLockMinutes, Prompt.Allow(usbStorage), wallpaper, Prompt.List(apps)), cancellationToken),
            json, DirectoryJson.Default.Policy, p => Console.WriteLine(p.Name + ": " + Cli.Show.Settings(p.Settings)));

    /// <summary>Link a policy to an OU. Use "" for the domain root. Needs directory.admin.</summary>
    /// <param name="policy">Policy name.</param>
    /// <param name="ou">OU path.</param>
    public async Task<int> Link([Argument] string policy, [Argument] string ou, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Link(caller.Current, policy, ou, cancellationToken), false, PlatformJson.Default.Done,
            _ => Console.WriteLine(policy + " linked to " + Paths.Label(Names.Path(ou))));

    /// <summary>Unlink a policy from an OU. Needs directory.admin.</summary>
    /// <param name="policy">Policy name.</param>
    /// <param name="ou">OU path.</param>
    public async Task<int> Unlink([Argument] string policy, [Argument] string ou, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Unlink(caller.Current, policy, ou, cancellationToken), false, PlatformJson.Default.Done,
            _ => Console.WriteLine(policy + " unlinked from " + Paths.Label(Names.Path(ou))));

    /// <summary>Show the effective policy of a user or a computer, each setting with the OU it came from.</summary>
    /// <param name="kind">user or computer.</param>
    /// <param name="name">Account name or computer name.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Effective([Argument] string kind, [Argument] string name, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.EffectiveFor(caller.Current, kind, name, cancellationToken), json, DirectoryJson.Default.Effective, Cli.Show.Effective);
}

/// <summary>Directory: OUs, users, groups, computers and policies, shaped like Active Directory (it is not a domain controller).</summary>
[RegisterCommands("directory")]
public sealed class DirectoryCommands(IDirectory ops, ICallerSource caller)
{
    /// <summary>What a user sees at a computer: installed modules, then the computer's apps, then the user's.</summary>
    /// <param name="computer">Computer name, for example PC-042.</param>
    /// <param name="user">Account name.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Desk([Argument] string computer, [Argument] string user, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Desk(caller.Current, computer, user, cancellationToken), json, DirectoryJson.Default.Desk, Show.Desk);

    /// <summary>Join a computer. Prints its machine secret once. Needs directory.admin.</summary>
    /// <param name="computer">Computer name: A to Z, 0 to 9 or '-', at most 15.</param>
    /// <param name="os">Operating system.</param>
    /// <param name="ou">OU path. The domain root if left out.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Join([Argument] string computer, string? os = null, string? ou = null, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Join(caller.Current, new NewComputer(computer, os, ou), cancellationToken), json, DirectoryJson.Default.Joined,
            j => Output.Fields(("joined", j.Computer.Dn), ("secret", j.Secret), ("note", "the secret is shown once; only its SHA-256 is stored")));

    /// <summary>Simulate a workstation logon. Reads the machine secret, then the password, from the terminal or stdin.</summary>
    /// <param name="computer">Computer name.</param>
    /// <param name="user">Account name.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Logon([Argument] string computer, [Argument] string user, bool json = false, CancellationToken cancellationToken = default)
    {
        var secret = Prompt.Read("machine secret for " + computer);
        var password = Prompt.Read("password for " + user);
        return Output.Show(await ops.Logon(caller.Current, new LogonRequest(computer, secret, user, password), cancellationToken), json, DirectoryJson.Default.Logon, Show.Logon);
    }

    /// <summary>Print the whole directory as LDIF.</summary>
    public async Task<int> Export(CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Export(caller.Current, cancellationToken), false, DirectoryJson.Default.Export, e => Console.Write(e.Ldif));

    /// <summary>Show the newest audit events. Needs directory.admin.</summary>
    /// <param name="limit">-n, How many events, 1 to 1000.</param>
    /// <param name="json">Print JSON instead of a table.</param>
    public async Task<int> Audit(int limit = 20, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Audit(caller.Current, limit, cancellationToken), json, DirectoryJson.Default.AuditLog,
            l => Output.Table(["at", "actor", "action", "subject", "ok"], l.Entries.Select(e => (IReadOnlyList<string?>)[Output.When(e.At), e.Actor, e.Action, e.Subject, e.Ok ? "yes" : "NO"]), "No events."));
}
