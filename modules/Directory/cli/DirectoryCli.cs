using System.Collections.Immutable;
using Directory.Core;
using Directory.Mcp;
using Directory.Postgres;
using Microsoft.Extensions.DependencyInjection;
using Platform.Cli;
using Platform.Core;

namespace Directory.Cli;

public sealed class DirectoryCli : ICliModule
{
    public static void Bind(CliServices services) =>
        services.Add<IDirectory>(s => s.Settings.IsLocal ? Local(s) : new DirectoryHttp(s.Get<PlatHttp>()));

    public static void Tools(IMcpServerBuilder mcp, CliServices cli)
    {
        mcp.Services.AddSingleton(cli.Get<IDirectory>());
        mcp.WithTools<DirectoryTools>().WithResources<DirectorySurfaces>();
    }

    public static DirectoryOps Local(CliServices s) => new(
        new DirectoryStore(s.Source(Names.Module)), new Pbkdf2Passwords(), new Secrets(),
        s.Get<IClock>(), s.Get<IIds>(), s.Get<IChanges>(), [.. s.Modules]);
}

public sealed class DirectoryHttp(PlatHttp http) : IDirectory
{
    const string Root = "/api/directory/";

    public Task<Result<OuList>> Ous(Caller caller, CancellationToken ct) => http.Get(Root + "ous", DirectoryJson.Default.OuList, ct);

    public Task<Result<OrgUnit>> CreateOu(Caller caller, NewOu ou, CancellationToken ct) =>
        http.Post(Root + "ous", ou, DirectoryJson.Default.NewOu, DirectoryJson.Default.OrgUnit, ct);

    public Task<Result<Done>> RemoveOu(Caller caller, string path, CancellationToken ct) => http.Delete(Root + "ous?path=" + PlatHttp.Segment(path), ct);

    public Task<Result<UserList>> Users(Caller caller, string? ou, CancellationToken ct) =>
        http.Get(Root + "users" + PlatHttp.Query("ou", ou), DirectoryJson.Default.UserList, ct);

    public Task<Result<UserDetail>> User(Caller caller, string account, CancellationToken ct) =>
        http.Get(Root + "users/" + PlatHttp.Segment(account), DirectoryJson.Default.UserDetail, ct);

    public Task<Result<User>> CreateUser(Caller caller, NewUser user, CancellationToken ct) =>
        http.Post(Root + "users", user, DirectoryJson.Default.NewUser, DirectoryJson.Default.User, ct);

    public async Task<Result<Done>> SetPassword(Caller caller, string account, string password, CancellationToken ct)
    {
        var done = await http.Put(Root + "users/" + PlatHttp.Segment(account) + "/password", new NewPassword(password),
            DirectoryJson.Default.NewPassword, PlatformJson.Default.Done, ct);
        return done.Ok ? new Done() : done;
    }

    public Task<Result<User>> SetEnabled(Caller caller, string account, bool enabled, CancellationToken ct) =>
        http.Post(Root + "users/" + PlatHttp.Segment(account) + (enabled ? "/enable" : "/disable"), DirectoryJson.Default.User, ct);

    public Task<Result<User>> Unlock(Caller caller, string account, CancellationToken ct) =>
        http.Post(Root + "users/" + PlatHttp.Segment(account) + "/unlock", DirectoryJson.Default.User, ct);

    public Task<Result<GroupList>> Groups(Caller caller, CancellationToken ct) => http.Get(Root + "groups", DirectoryJson.Default.GroupList, ct);

    public Task<Result<GroupDetail>> Group(Caller caller, string name, CancellationToken ct) =>
        http.Get(Root + "groups/" + PlatHttp.Segment(name), DirectoryJson.Default.GroupDetail, ct);

    public Task<Result<Group>> CreateGroup(Caller caller, NewGroup group, CancellationToken ct) =>
        http.Post(Root + "groups", group, DirectoryJson.Default.NewGroup, DirectoryJson.Default.Group, ct);

    public async Task<Result<Done>> AddMember(Caller caller, string group, NewMember member, CancellationToken ct)
    {
        var done = await http.Post(Root + "groups/" + PlatHttp.Segment(group) + "/members", member, DirectoryJson.Default.NewMember, PlatformJson.Default.Done, ct);
        return done.Ok ? new Done() : done;
    }

    public Task<Result<Done>> RemoveMember(Caller caller, string group, NewMember member, CancellationToken ct) =>
        http.Delete(Root + "groups/" + PlatHttp.Segment(group) + "/members/" + PlatHttp.Segment(member.Kind) + "/" + PlatHttp.Segment(member.Name), ct);

    public async Task<Result<Done>> GrantRole(Caller caller, string group, string role, CancellationToken ct)
    {
        var done = await http.Post(Root + "groups/" + PlatHttp.Segment(group) + "/roles/" + PlatHttp.Segment(role), PlatformJson.Default.Done, ct);
        return done.Ok ? new Done() : done;
    }

    public Task<Result<Done>> RevokeRole(Caller caller, string group, string role, CancellationToken ct) =>
        http.Delete(Root + "groups/" + PlatHttp.Segment(group) + "/roles/" + PlatHttp.Segment(role), ct);

    public Task<Result<ComputerList>> Computers(Caller caller, CancellationToken ct) => http.Get(Root + "computers", DirectoryJson.Default.ComputerList, ct);

    public Task<Result<Computer>> Computer(Caller caller, string name, CancellationToken ct) =>
        http.Get(Root + "computers/" + PlatHttp.Segment(name), DirectoryJson.Default.Computer, ct);

    public Task<Result<Joined>> Join(Caller caller, NewComputer computer, CancellationToken ct) =>
        http.Post(Root + "computers", computer, DirectoryJson.Default.NewComputer, DirectoryJson.Default.Joined, ct);

    public Task<Result<Logon>> Logon(Caller caller, LogonRequest request, CancellationToken ct) =>
        http.Post(Root + "logon", request, DirectoryJson.Default.LogonRequest, DirectoryJson.Default.Logon, ct);

    public Task<Result<PolicyList>> Policies(Caller caller, CancellationToken ct) => http.Get(Root + "policies", DirectoryJson.Default.PolicyList, ct);

    public Task<Result<Policy>> PutPolicy(Caller caller, string name, PolicySettings settings, CancellationToken ct) =>
        http.Put(Root + "policies/" + PlatHttp.Segment(name), settings, DirectoryJson.Default.PolicySettings, DirectoryJson.Default.Policy, ct);

    public async Task<Result<Done>> Link(Caller caller, string policy, string ou, CancellationToken ct)
    {
        var done = await http.Post(Root + "policies/" + PlatHttp.Segment(policy) + "/links?ou=" + PlatHttp.Segment(ou), PlatformJson.Default.Done, ct);
        return done.Ok ? new Done() : done;
    }

    public Task<Result<Done>> Unlink(Caller caller, string policy, string ou, CancellationToken ct) =>
        http.Delete(Root + "policies/" + PlatHttp.Segment(policy) + "/links?ou=" + PlatHttp.Segment(ou), ct);

    public Task<Result<Effective>> EffectiveFor(Caller caller, string kind, string name, CancellationToken ct) =>
        http.Get(Root + "effective/" + PlatHttp.Segment(kind) + "/" + PlatHttp.Segment(name), DirectoryJson.Default.Effective, ct);

    public Task<Result<Desk>> Desk(Caller caller, string computer, string user, CancellationToken ct) =>
        http.Get(Root + "desk/" + PlatHttp.Segment(computer) + "/" + PlatHttp.Segment(user), DirectoryJson.Default.Desk, ct);

    public Task<Result<AuditLog>> Audit(Caller caller, int limit, CancellationToken ct) =>
        http.Get(Root + "audit?limit=" + limit, DirectoryJson.Default.AuditLog, ct);

    public Task<Result<Export>> Export(Caller caller, CancellationToken ct) => http.Get(Root + "export", DirectoryJson.Default.Export, ct);
}
