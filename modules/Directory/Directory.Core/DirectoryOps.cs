using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Platform.Core;

namespace Directory.Core;

public sealed class DirectoryOps(
    IDirectoryStore store, IPasswords passwords, ISecrets secrets, IClock clock, IIds ids, IChanges changes, ImmutableArray<string> installed)
    : IDirectory, IDirectoryIdentity
{
    public async Task<Result<OuList>> Ous(Caller caller, CancellationToken ct) => new OuList(await store.Ous(ct));

    public async Task<Result<OrgUnit>> CreateOu(Caller caller, NewOu ou, CancellationToken ct)
    {
        var body = Normal.Ou(ou);
        var errors = Rules.CreateOu(caller, body);
        return errors.IsEmpty ? Changed(await store.AddOu(Make(body), Entry(caller, "ou.create", body.Path), ct), "ous", body.Path) : errors;
    }

    public async Task<Result<Done>> RemoveOu(Caller caller, string path, CancellationToken ct)
    {
        var ou = Names.Path(path);
        var errors = Rules.RemoveOu(caller, ou);
        return errors.IsEmpty ? Changed(await store.RemoveOu(ou, Entry(caller, "ou.remove", ou), ct), "ous", ou) : errors;
    }

    public async Task<Result<UserList>> Users(Caller caller, string? ou, CancellationToken ct) =>
        new UserList(await store.Users(ou is null ? null : Names.Path(ou), ct));

    public async Task<Result<UserDetail>> User(Caller caller, string account, CancellationToken ct) =>
        await store.User(Names.Account(account), ct) is { } user ? await Detail(user, ct) : NoUser(account);

    public async Task<Result<User>> CreateUser(Caller caller, NewUser user, CancellationToken ct)
    {
        var body = Normal.User(user);
        var errors = Rules.CreateUser(caller, body);
        return errors.IsEmpty ? await AddUser(caller, body, ct) : errors;
    }

    public async Task<Result<Done>> SetPassword(Caller caller, string account, string password, CancellationToken ct)
    {
        var name = Names.Account(account);
        var errors = Rules.ChangeUser(caller, name);
        return errors.IsEmpty ? await ChangePassword(caller, name, password ?? "", ct) : errors;
    }

    public async Task<Result<User>> SetEnabled(Caller caller, string account, bool enabled, CancellationToken ct)
    {
        var name = Names.Account(account);
        var errors = Rules.ChangeUser(caller, name);
        return errors.IsEmpty ? Changed(await store.SetEnabled(name, enabled, Entry(caller, enabled ? "user.enable" : "user.disable", name), ct), "users", name) : errors;
    }

    public async Task<Result<User>> Unlock(Caller caller, string account, CancellationToken ct)
    {
        var name = Names.Account(account);
        var errors = Rules.ChangeUser(caller, name);
        return errors.IsEmpty ? Changed(await store.Unlock(name, Entry(caller, "user.unlock", name), ct), "users", name) : errors;
    }

    public async Task<Result<PolicyList>> Policies(Caller caller, CancellationToken ct) => new PolicyList(await store.Policies(ct));

    public async Task<Result<Policy>> PutPolicy(Caller caller, string name, PolicySettings settings, CancellationToken ct)
    {
        var policy = Names.Account(name);
        var body = Normal.Settings(settings ?? new PolicySettings());
        var errors = Rules.PutPolicy(caller, policy, body);
        return errors.IsEmpty
            ? Changed(await store.PutPolicy(new Policy(ids.Next(), policy, body, [], clock.Now), Entry(caller, "policy.put", policy), ct), "policies", policy)
            : errors;
    }

    public async Task<Result<Done>> Link(Caller caller, string policy, string ou, CancellationToken ct)
    {
        var (name, path) = (Names.Account(policy), Names.Path(ou));
        var errors = Rules.ChangeLink(caller, name, path);
        return errors.IsEmpty
            ? Changed(await store.Link(name, path, ids.Next(), clock.Now, Entry(caller, "policy.link", name + " @ " + Paths.Label(path)), ct), "policies", name)
            : errors;
    }

    public async Task<Result<Done>> Unlink(Caller caller, string policy, string ou, CancellationToken ct)
    {
        var (name, path) = (Names.Account(policy), Names.Path(ou));
        var errors = Rules.ChangeLink(caller, name, path);
        return errors.IsEmpty
            ? Changed(await store.Unlink(name, path, Entry(caller, "policy.unlink", name + " @ " + Paths.Label(path)), ct), "policies", name)
            : errors;
    }

    public async Task<Result<Effective>> EffectiveFor(Caller caller, string kind, string name, CancellationToken ct) => Names.Kind(kind) switch
    {
        Names.UserKind => await UserPolicy(Names.Account(name), ct),
        Names.ComputerKind => await ComputerPolicy(Names.Computer(name), ct),
        _ => Errors.Invalid("kind", "kind", "Effective policy is for a user or a computer."),
    };

    public async Task<Result<AuditLog>> Audit(Caller caller, int limit, CancellationToken ct)
    {
        var errors = Errors.Check(Rules.Admin(caller), Rules.Limit(limit));
        return errors.IsEmpty ? new AuditLog(await store.AuditLog(limit, ct)) : errors;
    }

    public async Task<Result<Export>> Export(Caller caller, CancellationToken ct)
    {
        var entries = await Entries(ct);
        return new Export(entries.Length, Ldif.Write(entries));
    }

    async Task<Result<User>> AddUser(Caller caller, NewUser body, CancellationToken ct)
    {
        var min = Core.Policies.MinPasswordLength(await PolicyAt(Names.UserKind, body.Account, body.Ou!, ct));
        return Rules.Password(body.Password, min) is { } weak ? weak : await StoreUser(caller, body, ct);
    }

    async Task<Result<User>> StoreUser(Caller caller, NewUser body, CancellationToken ct)
    {
        var hash = await passwords.Hash(body.Password, ct);
        var user = new User(ids.Next(), body.Account, body.DisplayName, body.Mail, body.Ou!, Dn.Of(body.Account, body.Ou!), true, null, clock.Now);
        return Changed(await store.AddUser(user, hash, Entry(caller, "user.create", body.Account), ct), "users", body.Account);
    }

    async Task<Result<Done>> ChangePassword(Caller caller, string account, string password, CancellationToken ct) =>
        await store.User(account, ct) is { } user ? await NewHash(caller, user, password, ct) : NoUser(account);

    async Task<Result<Done>> NewHash(Caller caller, User user, string password, CancellationToken ct)
    {
        var min = Core.Policies.MinPasswordLength(await PolicyAt(Names.UserKind, user.Account, user.Ou, ct));
        return Rules.Password(password, min) is { } weak
            ? weak
            : Changed(await store.SetPassword(user.Account, await passwords.Hash(password, ct), Entry(caller, "user.password", user.Account), ct), "users", user.Account);
    }

    async Task<Result<Effective>> UserPolicy(string account, CancellationToken ct) =>
        await store.User(account, ct) is { } user ? await PolicyAt(Names.UserKind, user.Account, user.Ou, ct) : NoUser(account);

    async Task<Result<Effective>> ComputerPolicy(string name, CancellationToken ct) =>
        await store.Machine(name, ct) is { } machine ? await PolicyAt(Names.ComputerKind, name, machine.Computer.Ou, ct) : NoComputer(name);

    async Task<Effective> PolicyAt(string kind, string name, string ou, CancellationToken ct) =>
        Core.Policies.Merge(kind, name, ou, await store.Links(Paths.Chain(ou), ct));

    async Task<UserDetail> Detail(User user, CancellationToken ct)
    {
        var edges = await store.Upward(user.Id, ct);
        var groups = Membership.Reach(edges, user.Id);
        var grants = await store.Grants([.. groups], ct);
        var direct = edges.Where(e => e.Member == user.Id).Select(e => e.GroupName).Distinct().Order(System.StringComparer.Ordinal);
        return new UserDetail(user, [.. direct], Membership.GroupNames(edges, groups), Membership.Roles(grants, groups));
    }

    OrgUnit Make(NewOu ou) => new(ids.Next(), ou.Path, Paths.Leaf(ou.Path), Paths.Parent(ou.Path), Dn.OfOu(ou.Path), ou.Description ?? "", clock.Now);

    AuditEntry Entry(Caller caller, string action, string subject) => Core.Audit.Of(ids.Next(), clock.Now, caller, action, subject);

    Result<T> Changed<T>(Result<T> result, string topic, string subject)
    {
        if (result.Ok)
        {
            changes.Changed(Names.Module, topic, subject);
        }

        return result;
    }

    static Error NoUser(string account) => Errors.NotFound("account", "No user named " + account + ".");

    static Error NoComputer(string name) => Errors.NotFound("computer", "No computer named " + name + ".");

    static Error NoGroup(string name) => Errors.NotFound("group", "No group named " + name + ".");

    public async Task<Result<GroupList>> Groups(Caller caller, CancellationToken ct) => new GroupList(await store.Groups(ct));

    public async Task<Result<GroupDetail>> Group(Caller caller, string name, CancellationToken ct) =>
        await store.Group(Names.Account(name), ct) is { } group ? await GroupDetail(group, ct) : NoGroup(Names.Account(name));

    public async Task<Result<Group>> CreateGroup(Caller caller, NewGroup group, CancellationToken ct)
    {
        var body = Normal.Group(group);
        var errors = Rules.CreateGroup(caller, body);
        return errors.IsEmpty ? Changed(await store.AddGroup(MakeGroup(body), Entry(caller, "group.create", body.Name), ct), "groups", body.Name) : errors;
    }

    public async Task<Result<Done>> AddMember(Caller caller, string group, NewMember member, CancellationToken ct)
    {
        var (name, body) = (Names.Account(group), Normal.Member(member));
        var errors = Rules.ChangeMember(caller, name, body);
        return errors.IsEmpty ? await Pair(name, body, ct) is { } pair ? await Attach(caller, pair, body, ct) : await Missing(name, body, ct) : errors;
    }

    public async Task<Result<Done>> RemoveMember(Caller caller, string group, NewMember member, CancellationToken ct)
    {
        var (name, body) = (Names.Account(group), Normal.Member(member));
        var errors = Rules.ChangeMember(caller, name, body);
        return errors.IsEmpty ? await Pair(name, body, ct) is { } pair ? await Detach(caller, pair, body, ct) : await Missing(name, body, ct) : errors;
    }

    public async Task<Result<Done>> GrantRole(Caller caller, string group, string role, CancellationToken ct)
    {
        var (name, grant) = (Names.Account(group), Names.Kind(role));
        var errors = Rules.ChangeGrant(caller, name, grant);
        return errors.IsEmpty ? await Granted(caller, name, grant, ct) : errors;
    }

    public async Task<Result<Done>> RevokeRole(Caller caller, string group, string role, CancellationToken ct)
    {
        var (name, grant) = (Names.Account(group), Names.Kind(role));
        var errors = Rules.ChangeGrant(caller, name, grant);
        return errors.IsEmpty ? await Revoked(caller, name, grant, ct) : errors;
    }

    async Task<GroupDetail> GroupDetail(Group group, CancellationToken ct)
    {
        var grants = await store.Grants([group.Id], ct);
        return new GroupDetail(group, await store.Members(group.Id, ct), Membership.Roles(grants, [group.Id]));
    }

    async Task<Result<Done>> Attach(Caller caller, (Group Group, Member Member) pair, NewMember body, CancellationToken ct) =>
        Changed(await store.AddMember(pair.Group.Id, pair.Member, edges => Membership.Cycle(edges, pair.Group.Id, pair.Member.Id),
            Entry(caller, "group.member.add", pair.Group.Name + " += " + body.Kind + " " + body.Name), ct), "groups", pair.Group.Name);

    async Task<Result<Done>> Detach(Caller caller, (Group Group, Member Member) pair, NewMember body, CancellationToken ct) =>
        Changed(await store.RemoveMember(pair.Group.Id, pair.Member.Id,
            Entry(caller, "group.member.remove", pair.Group.Name + " -= " + body.Kind + " " + body.Name), ct), "groups", pair.Group.Name);

    async Task<Result<Done>> Granted(Caller caller, string name, string role, CancellationToken ct) =>
        await store.Group(name, ct) is { } group
            ? Changed(await store.Grant(group.Id, role, Entry(caller, "role.grant", role + " -> " + name), ct), "groups", name)
            : NoGroup(name);

    async Task<Result<Done>> Revoked(Caller caller, string name, string role, CancellationToken ct) =>
        await store.Group(name, ct) is { } group
            ? Changed(await store.Revoke(group.Id, role, Entry(caller, "role.revoke", role + " -> " + name), ct), "groups", name)
            : NoGroup(name);

    async Task<(Group, Member)?> Pair(string group, NewMember member, CancellationToken ct) =>
        await store.Group(group, ct) is { } found && await Find(member, ct) is { } item ? (found, item) : null;

    async Task<Error> Missing(string group, NewMember member, CancellationToken ct) =>
        await store.Group(group, ct) is null ? NoGroup(group) : Errors.NotFound("member", "No " + member.Kind + " named " + member.Name + ".");

    async Task<Member?> Find(NewMember member, CancellationToken ct) =>
        member.Kind == Names.UserKind ? AsMember(await store.User(member.Name, ct)) : AsMember(await store.Group(member.Name, ct));

    Group MakeGroup(NewGroup group) => new(ids.Next(), group.Name, group.Ou!, Dn.Of(group.Name, group.Ou!), group.Description ?? "", clock.Now);

    static Member? AsMember(User? user) => user is null ? null : new Member(user.Id, Names.UserKind, user.Account, user.Dn);

    static Member? AsMember(Group? group) => group is null ? null : new Member(group.Id, Names.GroupKind, group.Name, group.Dn);

    public static readonly Error LogonFailed = new(Fault.Forbidden, "", "logon_failed",
        "Logon failed. The computer, its secret, the account or the password is wrong, or the account cannot log on now.");

    public async Task<Result<ComputerList>> Computers(Caller caller, CancellationToken ct) => new ComputerList(await store.Computers(ct));

    public async Task<Result<Computer>> Computer(Caller caller, string name, CancellationToken ct) =>
        await store.Machine(Names.Computer(name), ct) is { } machine ? machine.Computer : NoComputer(Names.Computer(name));

    public async Task<Result<Joined>> Join(Caller caller, NewComputer computer, CancellationToken ct)
    {
        var body = Normal.Computer(computer);
        var errors = Rules.Join(caller, body);
        return errors.IsEmpty ? await Enroll(caller, body, ct) : errors;
    }

    public async Task<Result<Logon>> Logon(Caller caller, LogonRequest request, CancellationToken ct)
    {
        var body = Normal.Logon(request);
        var machine = await store.Machine(body.Computer, ct);
        var trusted = machine is not null && secrets.Matches(body.Secret, machine.SecretDigest);
        var credential = await Check(body.Account, trusted ? body.Password : "", Core.Audit.Logon, body.Account + " @ " + body.Computer, ct);
        return credential is null ? LogonFailed : await Welcome(machine!, credential, ct);
    }

    public async Task<Result<Desk>> Desk(Caller caller, string computer, string user, CancellationToken ct)
    {
        var (name, account) = (Names.Computer(computer), Names.Account(user));
        var machine = await store.Machine(name, ct);
        var person = await store.User(account, ct);
        return machine is null ? NoComputer(name) : person is null ? NoUser(account) : (await Funnel(machine.Computer, person, ct)).Desk;
    }

    async Task<Result<Joined>> Enroll(Caller caller, NewComputer body, CancellationToken ct)
    {
        var secret = secrets.NewSecret();
        var computer = new Computer(ids.Next(), body.Name, body.Os!, body.Ou!, Dn.Of(body.Name, body.Ou!), clock.Now, null, null);
        var added = Changed(await store.AddComputer(computer, secrets.Digest(secret), Entry(caller, "computer.join", body.Name), ct), "computers", body.Name);
        return added.Ok ? new Joined(added.Value!, secret) : added.Errors;
    }

    async Task<Credential?> Check(string account, string password, string action, string subject, CancellationToken ct)
    {
        var credential = Rules.CanTry(account, password) ? await store.Credential(account, ct) : null;
        var verified = await passwords.Verify(password, credential?.Hash, ct);
        var ok = Lockout.Allows(credential, verified, await Record(credential, verified, ct));
        await store.Audit(Core.Audit.Attempt(ids.Next(), clock.Now, action, account, subject, ok), ct);
        return ok ? credential : null;
    }

    async Task<Attempt?> Record(Credential? credential, bool verified, CancellationToken ct) =>
        credential is null ? null : await store.Attempt(credential.Id, verified, clock.Now, ct);

    async Task<Result<Logon>> Welcome(Machine machine, Credential credential, CancellationToken ct)
    {
        var user = await store.User(credential.Account, ct);
        var detail = await Detail(user!, ct);
        var desk = await Funnel(machine.Computer, user!, ct);
        var now = clock.Now;
        await store.RecordLogon(machine.Computer.Id, user!.Account, now, ct);
        changes.Changed(Names.Module, "computers", machine.Computer.Name);
        return new Logon(machine.Computer.Name, user.Account, user.Dn, detail.Groups, detail.Roles, desk.Pc, desk.Person, desk.Desk.Usable, now);
    }

    async Task<(Desk Desk, Effective Pc, Effective Person)> Funnel(Computer computer, User user, CancellationToken ct)
    {
        var pc = await PolicyAt(Names.ComputerKind, computer.Name, computer.Ou, ct);
        var person = await PolicyAt(Names.UserKind, user.Account, user.Ou, ct);
        return (Desks.Funnel(computer.Name, user.Account, installed, pc, person), pc, person);
    }

    public async Task<bool> SignIn(string account, string password, CancellationToken ct)
    {
        var name = Names.Account(account);
        return await Check(name, password ?? "", Core.Audit.SignIn, name, ct) is not null;
    }

    public async Task<ImmutableArray<string>> Roles(string account, CancellationToken ct) =>
        await store.User(Names.Account(account), ct) is { Enabled: true } user ? (await Detail(user, ct)).Roles : [];

    public async Task<Effective?> Policy(string account, CancellationToken ct) =>
        await store.User(Names.Account(account), ct) is { } user ? await PolicyAt(Names.UserKind, user.Account, user.Ou, ct) : null;

    public async Task<ImmutableArray<Entry>> Entries(CancellationToken ct) =>
        Core.Entries.Of(new Snapshot(await store.Ous(ct), await store.Users(null, ct), await store.Groups(ct), await store.AllMembers(ct), await store.Computers(ct)));
}
