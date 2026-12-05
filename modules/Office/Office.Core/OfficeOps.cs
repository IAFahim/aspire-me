using System;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Platform.Core;

namespace Office.Core;

public sealed class OfficeOps(IOfficeStore store, IClock clock, IIds ids, IChanges changes, IPeopleSource? others = null) : IOffice
{
    readonly IPeopleSource others = others ?? NoOtherPeople.Instance;

    public async Task<Result<Person>> AddPerson(Caller caller, NewPerson person, CancellationToken ct)
    {
        var errors = Rules.AddPerson(caller, person);
        if (!errors.IsEmpty)
        {
            return errors;
        }

        var made = PersonFile.Create(ids.Next(), person, clock.Now);
        return await store.AddPerson(made, ct) ? Changed(Topics.People, made.Account, made) : PersonFile.Taken(made.Account);
    }

    public async Task<Result<Person>> ChangePerson(Caller caller, string account, PersonChange change, CancellationToken ct)
    {
        var errors = Rules.ChangePerson(caller, account, change);
        if (!errors.IsEmpty)
        {
            return errors;
        }

        var found = await store.FindPerson(account, ct);
        return found is null ? PersonFile.Missing(account) : await SavePerson(PersonFile.Change(found, change), ct);
    }

    public async Task<Result<Person>> Person(Caller caller, string account, CancellationToken ct)
    {
        var errors = Rules.One(Rules.Account(account));
        return errors.IsEmpty ? PersonFile.Found(await store.FindPerson(account, ct) ?? await others.FindPerson(account, ct), account) : errors;
    }

    public async Task<Result<People>> People(Caller caller, string? team, CancellationToken ct)
    {
        var errors = Rules.One(Rules.TeamFilter(team));
        return errors.IsEmpty ? new People(Roster.Merge(await store.People(Text.Trimmed(team), ct), await others.People(Text.Trimmed(team), ct))) : errors;
    }

    public async Task<Result<Leave>> RequestLeave(Caller caller, NewLeave leave, CancellationToken ct)
    {
        var errors = Rules.RequestLeave(caller, leave);
        if (!errors.IsEmpty)
        {
            return errors;
        }

        return await Known(leave.Account, ct) is null ? PersonFile.Missing(leave.Account) : await AddLeave(LeaveBook.Create(ids.Next(), leave, clock.Now), ct);
    }

    public Task<Result<Leave>> Approve(Caller caller, Guid id, CancellationToken ct) => Decide(caller, id, true, ct);

    public Task<Result<Leave>> Decline(Caller caller, Guid id, CancellationToken ct) => Decide(caller, id, false, ct);

    public async Task<Result<Leave>> Leave(Caller caller, Guid id, CancellationToken ct) => LeaveBook.Found(await store.FindLeave(id, ct), id);

    public async Task<Result<Leaves>> Leaves(Caller caller, string? account, string? status, CancellationToken ct)
    {
        var errors = Rules.ListLeave(account, status);
        return errors.IsEmpty ? new Leaves(await store.Leaves(account, status, ct)) : errors;
    }

    public async Task<Result<OutThisWeek>> OutThisWeek(Caller caller, DateOnly? week, CancellationToken ct)
    {
        var start = Week.Start(week ?? Week.Today(clock.Now));
        return Week.Out(start, await store.Away(start, Week.Last(start), ct));
    }

    public async Task<Result<Asset>> AddAsset(Caller caller, NewAsset asset, CancellationToken ct)
    {
        var errors = Rules.AddAsset(caller, asset);
        if (!errors.IsEmpty)
        {
            return errors;
        }

        var made = AssetBook.Create(ids.Next(), asset, clock.Now);
        return await store.AddAsset(made, ct) ? Changed(Topics.Assets, made.Tag, made) : AssetBook.Taken(made.Tag);
    }

    public async Task<Result<Asset>> Asset(Caller caller, string tag, CancellationToken ct)
    {
        var errors = Rules.One(Rules.Tag(tag));
        return errors.IsEmpty ? AssetBook.Found(await store.FindAsset(tag, ct), tag) : errors;
    }

    public async Task<Result<Assets>> Assets(Caller caller, CancellationToken ct) => new Assets(await store.Assets(ct));

    public async Task<Result<Asset>> Assign(Caller caller, string tag, string account, CancellationToken ct)
    {
        var errors = Rules.Assign(caller, tag, account);
        if (!errors.IsEmpty)
        {
            return errors;
        }

        var asset = await store.FindAsset(tag, ct);
        var refused = AssetBook.CanAssign(asset, await Known(account, ct), tag, account);
        return refused.IsEmpty ? await Hand(asset!, AssetBook.Assignment(ids.Next(), asset!, account, clock.Now), ct) : refused;
    }

    public async Task<Result<Asset>> Return(Caller caller, string tag, CancellationToken ct)
    {
        var errors = Rules.Return(caller, tag);
        if (!errors.IsEmpty)
        {
            return errors;
        }

        var asset = await store.FindAsset(tag, ct);
        var refused = AssetBook.CanReturn(asset, tag);
        return refused.IsEmpty ? await Back(asset!, ct) : refused;
    }

    public async Task<Result<AssetHistory>> History(Caller caller, string tag, CancellationToken ct)
    {
        var found = await Asset(caller, tag, ct);
        return found.Ok ? new AssetHistory(tag, await store.History(found.Value!, ct)) : found.Errors;
    }

    async Task<Person?> Known(string account, CancellationToken ct) =>
        await store.FindPerson(account, ct) ?? await Enrol(await others.FindPerson(account, ct), ct);

    async Task<Person?> Enrol(Person? person, CancellationToken ct)
    {
        if (person is null || !PersonFile.Complete(person))
        {
            return null;
        }

        await store.AddPerson(person, ct);
        changes.Changed(Staff.Module, Topics.People, person.Account);
        return await store.FindPerson(person.Account, ct);
    }

    async Task<Result<Person>> SavePerson(Person person, CancellationToken ct)
    {
        await store.SavePerson(person, ct);
        return Changed(Topics.People, person.Account, person);
    }

    async Task<Result<Leave>> AddLeave(Leave leave, CancellationToken ct)
    {
        await store.AddLeave(leave, ct);
        return Changed(Topics.Leave, leave.Account, leave);
    }

    async Task<Result<Leave>> Decide(Caller caller, Guid id, bool approve, CancellationToken ct)
    {
        if (Can.Approve(caller) is { } error)
        {
            return error;
        }

        var decided = LeaveBook.Decide(await store.FindLeave(id, ct), id, approve, caller.Account, clock.Now);
        return decided.Ok ? await Decided(decided.Value!, ct) : decided;
    }

    async Task<Result<Leave>> Decided(Leave leave, CancellationToken ct) =>
        await store.DecideLeave(leave, ct) ? Changed(Topics.Leave, leave.Account, leave) : LeaveBook.DecidedFirst(leave.Id);

    async Task<Result<Asset>> Hand(Asset asset, Assignment assignment, CancellationToken ct) =>
        await store.Assign(asset, assignment, ct) ? Changed(Topics.Assets, asset.Tag, AssetBook.Assigned(asset, assignment)) : AssetBook.AssignedFirst(asset.Tag);

    async Task<Result<Asset>> Back(Asset asset, CancellationToken ct) =>
        await store.Return(asset, Stamp.Of(clock.Now), ct) ? Changed(Topics.Assets, asset.Tag, AssetBook.Returned(asset)) : AssetBook.NotAssigned(asset.Tag);

    Result<T> Changed<T>(string topic, string subject, T value)
    {
        changes.Changed(Staff.Module, topic, subject);
        return value;
    }
}

public static class Topics
{
    public const string People = "people";
    public const string Leave = "leave";
    public const string Assets = "assets";
}
