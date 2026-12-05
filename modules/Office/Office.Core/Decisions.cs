using System;
using System.Collections.Immutable;
using System.Linq;
using Platform.Core;

namespace Office.Core;

public static class Stamp
{
    public static DateTimeOffset Of(DateTimeOffset now) =>
        new(now.UtcTicks - now.UtcTicks % (TimeSpan.TicksPerMillisecond / 1000), TimeSpan.Zero);
}

public static class PersonFile
{
    public static Person Create(Guid id, NewPerson person, DateTimeOffset now) =>
        new(id, person.Account, Text.Trimmed(person.DisplayName)!, Text.Trimmed(person.Team)!, Text.Trimmed(person.Email)!, Stamp.Of(now));

    public static Person Change(Person person, PersonChange change) => person with
    {
        DisplayName = Text.Trimmed(change.DisplayName) ?? person.DisplayName,
        Team = Text.Trimmed(change.Team) ?? person.Team,
        Email = Text.Trimmed(change.Email) ?? person.Email,
    };

    public static string Initials(string displayName) =>
        (Words(displayName) switch
        {
            [] => "",
            [var only] => only[..1],
            [var first, .., var last] => first[..1] + last[..1],
        }).ToUpperInvariant();

    public static Result<Person> Found(Person? person, string account) =>
        person is null ? Missing(account) : person;

    public static Error Missing(string account) => Errors.NotFound("account", "No person with the account " + account + ".");

    public static bool Complete(Person person) =>
        Rules.Account(person.Account) is null && Rules.DisplayName(person.DisplayName) is null && Rules.Team(person.Team) is null && Rules.Email(person.Email) is null;

    public static Error Taken(string account) => Errors.Conflict("account", "taken", "The account " + account + " already has a person.");

    static string[] Words(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

public static class LeaveBook
{
    public static Leave Create(Guid id, NewLeave leave, DateTimeOffset now) =>
        new(id, leave.Account, leave.From, leave.To, leave.Kind, Text.Trimmed(leave.Note), LeaveStatus.Pending, null, null, Stamp.Of(now));

    public static Result<Leave> Decide(Leave? leave, Guid id, bool approve, string by, DateTimeOffset now) =>
        leave is null ? Missing(id) : Decided(leave, approve, by, now);

    public static Result<Leave> Found(Leave? leave, Guid id) => leave is null ? Missing(id) : leave;

    public static Error Missing(Guid id) => Errors.NotFound("id", "No leave request " + id + ".");

    public static Error AlreadyDecided(Leave leave) =>
        Errors.Conflict("id", "decided", "Leave request " + leave.Id + " is already " + leave.Status + "; a decision is final.");

    public static Error DecidedFirst(Guid id) =>
        Errors.Conflict("id", "decided", "Leave request " + id + " was decided by someone else first; a decision is final.");

    static Result<Leave> Decided(Leave leave, bool approve, string by, DateTimeOffset now) =>
        leave.Status == LeaveStatus.Pending
            ? leave with { Status = approve ? LeaveStatus.Approved : LeaveStatus.Declined, DecidedBy = by, DecidedAt = Stamp.Of(now) }
            : AlreadyDecided(leave);
}

public static class AssetBook
{
    public static Asset Create(Guid id, NewAsset asset, DateTimeOffset now) => new(id, asset.Tag, asset.Kind, null, null, Stamp.Of(now));

    public static Result<Asset> Found(Asset? asset, string tag) => asset is null ? Missing(tag) : asset;

    public static ImmutableArray<Error> CanAssign(Asset? asset, Person? person, string tag, string account) =>
        Errors.Check(Absent(asset, tag), person is null ? PersonFile.Missing(account) : null, Held(asset));

    public static ImmutableArray<Error> CanReturn(Asset? asset, string tag) =>
        Errors.Check(Absent(asset, tag), Free(asset));

    public static Assignment Assignment(Guid id, Asset asset, string account, DateTimeOffset now) => new(id, asset.Tag, account, Stamp.Of(now), null);

    public static Asset Assigned(Asset asset, Assignment assignment) => asset with { Holder = assignment.Account, Since = assignment.AssignedAt };

    public static Asset Returned(Asset asset) => asset with { Holder = null, Since = null };

    public static Error Missing(string tag) => Errors.NotFound("tag", "No asset tagged " + tag + ".");

    public static Error Taken(string tag) => Errors.Conflict("tag", "taken", "The tag " + tag + " is already in use.");

    public static Error AlreadyAssigned(string tag, string? holder) =>
        Errors.Conflict("tag", "assigned", "Asset " + tag + " is already assigned to " + holder + "; return it first.");

    public static Error AssignedFirst(string tag) =>
        Errors.Conflict("tag", "assigned", "Asset " + tag + " was assigned by someone else first; return it first.");

    public static Error NotAssigned(string tag) => Errors.Conflict("tag", "not_assigned", "Asset " + tag + " is not assigned to anyone.");

    static Error? Absent(Asset? asset, string tag) => asset is null ? Missing(tag) : null;

    static Error? Held(Asset? asset) => asset is { Holder: { } holder } ? AlreadyAssigned(asset.Tag, holder) : null;

    static Error? Free(Asset? asset) => asset is { Holder: null } ? NotAssigned(asset.Tag) : null;
}

public static class Week
{
    public const int Days = 7;

    public static DateOnly Start(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % Days));

    public static DateOnly Today(DateTimeOffset now) => DateOnly.FromDateTime(now.UtcDateTime);

    public static DateOnly Last(DateOnly start) => start.AddDays(Days - 1);

    public static OutThisWeek Out(DateOnly start, ImmutableArray<Away> candidates)
    {
        var hits = new int[candidates.Length];
        var count = Overlap.Vectorized(Column(candidates, a => a.From), Column(candidates, a => a.To), start.DayNumber, hits);
        return new OutThisWeek(start, Last(start), [.. hits.AsSpan(0, count).ToArray().Select(i => candidates[i]).OrderBy(a => a.From).ThenBy(a => a.Account, StringComparer.Ordinal)]);
    }

    public static Away AwayOf(Leave leave, string displayName) =>
        new(leave.Account, displayName, PersonFile.Initials(displayName), leave.From, leave.To, leave.Kind);

    static int[] Column(ImmutableArray<Away> rows, Func<Away, DateOnly> day) => [.. rows.Select(r => day(r).DayNumber)];
}
