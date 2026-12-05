using System;
using System.Collections.Immutable;
using System.Linq;
using Platform.Core;

namespace Office.Core;

public static class Rules
{
    public static Error? Account(string? account, string field = "account") =>
        Text.IsName(account, Staff.MaxAccount)
            ? null
            : Errors.Invalid(field, "name", "Account names are 1 to 64 characters: letters, digits, '-', '_' or '.'.");

    public static Error? Tag(string? tag) =>
        Text.IsName(tag, Staff.MaxTag)
            ? null
            : Errors.Invalid("tag", "name", "Asset tags are 1 to 32 characters: letters, digits, '-', '_' or '.'.");

    public static Error? DisplayName(string? name) => Required("displayName", name, Staff.MaxDisplayName);

    public static Error? Team(string? team) => Required("team", team, Staff.MaxTeam);

    public static Error? Email(string? email) =>
        Mail.IsAddress(Text.Trimmed(email))
            ? null
            : Errors.Invalid("email", "email", "An email address is one '@' between a name and a domain with a dot, at most 254 characters, no spaces.");

    public static Error? Note(string? note) =>
        Text.Fits(Text.Trimmed(note), Staff.MaxNote) ? null : Errors.Invalid("note", "too_long", "A note is at most 200 characters.");

    public static Error? LeaveKindOf(string? kind) =>
        OneOf(kind, LeaveKind.All) ? null : Errors.Invalid("kind", "kind", "Leave kind is holiday, sick or other.");

    public static Error? AssetKindOf(string? kind) =>
        OneOf(kind, AssetKind.All) ? null : Errors.Invalid("kind", "kind", "Asset kind is laptop or phone.");

    public static Error? StatusFilter(string? status) =>
        status is null || OneOf(status, LeaveStatus.All) ? null : Errors.Invalid("status", "status", "Status is pending, approved or declined.");

    public static Error? AccountFilter(string? account) => account is null ? null : Account(account);

    public static Error? TeamFilter(string? team) => team is null ? null : Team(team);

    public static Error? Order(DateOnly from, DateOnly to) =>
        from <= to ? null : Errors.Invalid("to", "before_from", "Leave ends on or after the day it starts.");

    public static Error? Span(DateOnly from, DateOnly to) =>
        to.DayNumber - from.DayNumber < Staff.MaxLeaveDays ? null : Errors.Invalid("to", "too_long", "One leave request covers at most 366 days.");

    public static ImmutableArray<Error> AddPerson(Caller caller, NewPerson person) =>
        Errors.Check(Can.Administer(caller), Account(person.Account), DisplayName(person.DisplayName), Team(person.Team), Email(person.Email));

    public static ImmutableArray<Error> ChangePerson(Caller caller, string account, PersonChange change) =>
        Errors.Check(Can.Administer(caller), Account(account), Optional(change.DisplayName, DisplayName), Optional(change.Team, Team), Optional(change.Email, Email));

    public static ImmutableArray<Error> RequestLeave(Caller caller, NewLeave leave) =>
        Errors.Check(Can.RequestFor(caller, leave.Account), Account(leave.Account), Order(leave.From, leave.To), Span(leave.From, leave.To), LeaveKindOf(leave.Kind), Note(leave.Note));

    public static ImmutableArray<Error> ListLeave(string? account, string? status) =>
        Errors.Check(AccountFilter(account), StatusFilter(status));

    public static ImmutableArray<Error> AddAsset(Caller caller, NewAsset asset) =>
        Errors.Check(Can.Administer(caller), Tag(asset.Tag), AssetKindOf(asset.Kind));

    public static ImmutableArray<Error> Assign(Caller caller, string tag, string account) =>
        Errors.Check(Can.Administer(caller), Tag(tag), Account(account));

    public static ImmutableArray<Error> Return(Caller caller, string tag) =>
        Errors.Check(Can.Administer(caller), Tag(tag));

    public static ImmutableArray<Error> One(Error? error) => Errors.Check(error);

    static Error? Optional(string? value, Func<string?, Error?> check) => value is null ? null : check(value);

    static Error? Required(string field, string? value, int max) =>
        Text.Trimmed(value) is { } text && text.Length <= max
            ? null
            : Errors.Invalid(field, "length", "Give 1 to " + max + " characters.");

    static bool OneOf(string? value, ImmutableArray<string> allowed) => value is not null && allowed.Contains(value);
}

public static class Can
{
    public static Error? Administer(Caller caller) => caller.Holds(Staff.Admin) ? null : Errors.Forbidden(Staff.Admin);

    public static Error? Approve(Caller caller) => caller.Holds(Staff.Approver) ? null : Errors.Forbidden(Staff.Approver);

    public static Error? RequestFor(Caller caller, string account) =>
        caller.Account == account || caller.Holds(Staff.Admin)
            ? null
            : new Error(Fault.Forbidden, "account", "forbidden", "You may request leave only for yourself; for others this needs the role " + Staff.Admin + ".");
}

public static class Mail
{
    public static bool IsAddress(string? email) =>
        email is { Length: <= Staff.MaxEmail } && Parts(email) is [{ Length: > 0 }, { } domain] && IsDomain(domain);

    static string[] Parts(string email) => email.Any(char.IsWhiteSpace) ? [] : email.Split('@');

    static bool IsDomain(string domain) =>
        domain.Length >= 3 && domain.Contains('.') && !domain.StartsWith('.') && !domain.EndsWith('.');
}
