using System;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Platform.Core;

namespace Directory.Core;

public interface IDirectory
{
    Task<Result<OuList>> Ous(Caller caller, CancellationToken ct);

    Task<Result<OrgUnit>> CreateOu(Caller caller, NewOu ou, CancellationToken ct);

    Task<Result<Done>> RemoveOu(Caller caller, string path, CancellationToken ct);

    Task<Result<UserList>> Users(Caller caller, string? ou, CancellationToken ct);

    Task<Result<UserDetail>> User(Caller caller, string account, CancellationToken ct);

    Task<Result<User>> CreateUser(Caller caller, NewUser user, CancellationToken ct);

    Task<Result<Done>> SetPassword(Caller caller, string account, string password, CancellationToken ct);

    Task<Result<User>> SetEnabled(Caller caller, string account, bool enabled, CancellationToken ct);

    Task<Result<User>> Unlock(Caller caller, string account, CancellationToken ct);

    Task<Result<GroupList>> Groups(Caller caller, CancellationToken ct);

    Task<Result<GroupDetail>> Group(Caller caller, string name, CancellationToken ct);

    Task<Result<Group>> CreateGroup(Caller caller, NewGroup group, CancellationToken ct);

    Task<Result<Done>> AddMember(Caller caller, string group, NewMember member, CancellationToken ct);

    Task<Result<Done>> RemoveMember(Caller caller, string group, NewMember member, CancellationToken ct);

    Task<Result<Done>> GrantRole(Caller caller, string group, string role, CancellationToken ct);

    Task<Result<Done>> RevokeRole(Caller caller, string group, string role, CancellationToken ct);

    Task<Result<ComputerList>> Computers(Caller caller, CancellationToken ct);

    Task<Result<Computer>> Computer(Caller caller, string name, CancellationToken ct);

    Task<Result<Joined>> Join(Caller caller, NewComputer computer, CancellationToken ct);

    Task<Result<Logon>> Logon(Caller caller, LogonRequest request, CancellationToken ct);

    Task<Result<PolicyList>> Policies(Caller caller, CancellationToken ct);

    Task<Result<Policy>> PutPolicy(Caller caller, string name, PolicySettings settings, CancellationToken ct);

    Task<Result<Done>> Link(Caller caller, string policy, string ou, CancellationToken ct);

    Task<Result<Done>> Unlink(Caller caller, string policy, string ou, CancellationToken ct);

    Task<Result<Effective>> EffectiveFor(Caller caller, string kind, string name, CancellationToken ct);

    Task<Result<Desk>> Desk(Caller caller, string computer, string user, CancellationToken ct);

    Task<Result<AuditLog>> Audit(Caller caller, int limit, CancellationToken ct);

    Task<Result<Export>> Export(Caller caller, CancellationToken ct);
}

public interface IDirectoryIdentity
{
    Task<bool> SignIn(string account, string password, CancellationToken ct);

    Task<ImmutableArray<string>> Roles(string account, CancellationToken ct);

    Task<Effective?> Policy(string account, CancellationToken ct);

    Task<ImmutableArray<Entry>> Entries(CancellationToken ct);
}

public interface IPasswords
{
    Task<PasswordHash> Hash(string password, CancellationToken ct);

    Task<bool> Verify(string password, PasswordHash? stored, CancellationToken ct);
}

public interface ISecrets
{
    string NewSecret();

    string Digest(string secret);

    bool Matches(string secret, string digest);
}

public interface IDirectoryStore
{
    Task<ImmutableArray<OrgUnit>> Ous(CancellationToken ct);

    Task<Result<OrgUnit>> AddOu(OrgUnit ou, AuditEntry audit, CancellationToken ct);

    Task<Result<Done>> RemoveOu(string path, AuditEntry audit, CancellationToken ct);

    Task<ImmutableArray<User>> Users(string? ou, CancellationToken ct);

    Task<User?> User(string account, CancellationToken ct);

    Task<Result<User>> AddUser(User user, PasswordHash hash, AuditEntry audit, CancellationToken ct);

    Task<Result<Done>> SetPassword(string account, PasswordHash hash, AuditEntry audit, CancellationToken ct);

    Task<Result<User>> SetEnabled(string account, bool enabled, AuditEntry audit, CancellationToken ct);

    Task<Result<User>> Unlock(string account, AuditEntry audit, CancellationToken ct);

    Task<Credential?> Credential(string account, CancellationToken ct);

    Task<Attempt> Attempt(Guid user, bool ok, DateTimeOffset now, CancellationToken ct);

    Task<ImmutableArray<Group>> Groups(CancellationToken ct);

    Task<Group?> Group(string name, CancellationToken ct);

    Task<ImmutableArray<Member>> Members(Guid group, CancellationToken ct);

    Task<ImmutableArray<GroupMember>> AllMembers(CancellationToken ct);

    Task<Result<Group>> AddGroup(Group group, AuditEntry audit, CancellationToken ct);

    Task<Result<Done>> AddMember(Guid group, Member member, Func<ImmutableArray<Edge>, Error?> check, AuditEntry audit, CancellationToken ct);

    Task<Result<Done>> RemoveMember(Guid group, Guid member, AuditEntry audit, CancellationToken ct);

    Task<ImmutableArray<Edge>> Upward(Guid start, CancellationToken ct);

    Task<ImmutableArray<Grant>> Grants(ImmutableArray<Guid> groups, CancellationToken ct);

    Task<Result<Done>> Grant(Guid group, string role, AuditEntry audit, CancellationToken ct);

    Task<Result<Done>> Revoke(Guid group, string role, AuditEntry audit, CancellationToken ct);

    Task<ImmutableArray<Computer>> Computers(CancellationToken ct);

    Task<Machine?> Machine(string name, CancellationToken ct);

    Task<Result<Computer>> AddComputer(Computer computer, string secretDigest, AuditEntry audit, CancellationToken ct);

    Task RecordLogon(Guid computer, string account, DateTimeOffset at, CancellationToken ct);

    Task<ImmutableArray<Policy>> Policies(CancellationToken ct);

    Task<Result<Policy>> PutPolicy(Policy policy, AuditEntry audit, CancellationToken ct);

    Task<Result<Done>> Link(string policy, string ou, Guid id, DateTimeOffset at, AuditEntry audit, CancellationToken ct);

    Task<Result<Done>> Unlink(string policy, string ou, AuditEntry audit, CancellationToken ct);

    Task<ImmutableArray<Link>> Links(ImmutableArray<string> ous, CancellationToken ct);

    Task Audit(AuditEntry entry, CancellationToken ct);

    Task<ImmutableArray<AuditEntry>> AuditLog(int limit, CancellationToken ct);
}
