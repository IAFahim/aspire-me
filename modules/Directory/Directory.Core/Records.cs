using System;
using System.Collections.Immutable;

namespace Directory.Core;

public sealed record OrgUnit(Guid Id, string Path, string Name, string Parent, string Dn, string Description, DateTimeOffset CreatedAt);

public sealed record User(Guid Id, string Account, string DisplayName, string? Mail, string Ou, string Dn, bool Enabled, DateTimeOffset? LockedUntil, DateTimeOffset CreatedAt);

public sealed record UserDetail(User User, ImmutableArray<string> MemberOf, ImmutableArray<string> Groups, ImmutableArray<string> Roles);

public sealed record Group(Guid Id, string Name, string Ou, string Dn, string Description, DateTimeOffset CreatedAt);

public sealed record Member(Guid Id, string Kind, string Name, string Dn);

public sealed record GroupDetail(Group Group, ImmutableArray<Member> Members, ImmutableArray<string> Roles);

public sealed record GroupMember(string Group, string GroupDn, Member Member);

public sealed record Computer(Guid Id, string Name, string Os, string Ou, string Dn, DateTimeOffset JoinedAt, DateTimeOffset? LastLogon, string? LastUser);

public sealed record Machine(Computer Computer, string SecretDigest);

public sealed record Joined(Computer Computer, string Secret);

public sealed record PolicySettings(int? MinPasswordLength = null, int? ScreenLockMinutes = null, bool? UsbStorage = null, string? Wallpaper = null, ImmutableArray<string>? Apps = null);

public sealed record Policy(Guid Id, string Name, PolicySettings Settings, ImmutableArray<string> Links, DateTimeOffset CreatedAt);

public sealed record Link(Guid Id, string Ou, string Policy, PolicySettings Settings, DateTimeOffset LinkedAt);

public sealed record Sourced<T>(T Value, string Ou, string Policy);

public sealed record Effective(
    string Kind,
    string Name,
    string Ou,
    Sourced<int>? MinPasswordLength,
    Sourced<int>? ScreenLockMinutes,
    Sourced<bool>? UsbStorage,
    Sourced<string>? Wallpaper,
    Sourced<ImmutableArray<string>>? Apps);

public sealed record Grant(Guid GroupId, string Role);

public sealed record Edge(Guid Member, Guid Group, string GroupName);

public sealed record LockState(int Failures, DateTimeOffset? FirstFailure, DateTimeOffset? LockedUntil)
{
    public static readonly LockState Clear = new(0, null, null);
}

public sealed record PasswordHash(int Iterations, ImmutableArray<byte> Salt, ImmutableArray<byte> Hash);

public sealed record Credential(Guid Id, string Account, bool Enabled, PasswordHash Hash, LockState Lock);

public sealed record Attempt(bool Counted, LockState State);

public sealed record DeskStep(string Stage, ImmutableArray<string> Allowed, ImmutableArray<string> Modules, string Shown, string Source);

public sealed record Desk(string Computer, string User, ImmutableArray<DeskStep> Steps, ImmutableArray<string> Usable);

public sealed record Logon(
    string Computer,
    string Account,
    string Dn,
    ImmutableArray<string> Groups,
    ImmutableArray<string> Roles,
    Effective ComputerPolicy,
    Effective UserPolicy,
    ImmutableArray<string> Apps,
    DateTimeOffset At);

public sealed record AuditEntry(Guid Id, DateTimeOffset At, string Actor, string Action, string Subject, bool Ok);

public sealed record AuditLog(ImmutableArray<AuditEntry> Entries);

public sealed record OuList(ImmutableArray<OrgUnit> Items);

public sealed record UserList(ImmutableArray<User> Items);

public sealed record GroupList(ImmutableArray<Group> Items);

public sealed record ComputerList(ImmutableArray<Computer> Items);

public sealed record PolicyList(ImmutableArray<Policy> Items);

public sealed record Attr(string Name, ImmutableArray<string> Values);

public sealed record Entry(string Dn, ImmutableArray<Attr> Attributes);

public sealed record Snapshot(
    ImmutableArray<OrgUnit> Ous,
    ImmutableArray<User> Users,
    ImmutableArray<Group> Groups,
    ImmutableArray<GroupMember> Members,
    ImmutableArray<Computer> Computers);

public sealed record Export(int Entries, string Ldif);

public sealed record SignInAnswer(bool Ok, string Account);

public sealed record NewOu(string Path, string? Description = null);

public sealed record NewUser(string Account, string DisplayName, string Password, string? Mail = null, string? Ou = null);

public sealed record NewPassword(string Password);

public sealed record NewGroup(string Name, string? Ou = null, string? Description = null);

public sealed record NewMember(string Kind, string Name);

public sealed record NewComputer(string Name, string? Os = null, string? Ou = null);

public sealed record LogonRequest(string Computer, string Secret, string Account, string Password);
