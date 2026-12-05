using System.Collections.Immutable;
using Office.Core;

namespace Office.Module;

internal sealed class MemoryStore : IOfficeStore
{
    readonly Lock gate = new();
    ImmutableList<Person> people = [];
    ImmutableList<Leave> leaves = [];
    ImmutableList<Asset> assets = [];
    ImmutableList<Assignment> assignments = [];

    public Task<bool> AddPerson(Person person, CancellationToken ct) =>
        Write(() => people.Exists(p => p.Account == person.Account) ? false : Set(people = people.Add(person)));

    public Task<Person?> FindPerson(string account, CancellationToken ct) => Task.FromResult(people.Find(p => p.Account == account));

    public Task SavePerson(Person person, CancellationToken ct) =>
        Write(() => Set(people = people.ConvertAll(p => p.Account == person.Account ? person : p)));

    public Task<ImmutableArray<Person>> People(string? team, CancellationToken ct) =>
        Task.FromResult(people.Where(p => team is null || p.Team == team).ToImmutableArray());

    public Task AddLeave(Leave leave, CancellationToken ct) => Write(() => Set(leaves = leaves.Add(leave)));

    public Task<Leave?> FindLeave(Guid id, CancellationToken ct) => Task.FromResult(leaves.Find(l => l.Id == id));

    public Task<bool> DecideLeave(Leave decided, CancellationToken ct) =>
        Write(() => leaves.Exists(l => l.Id == decided.Id && l.Status == LeaveStatus.Pending)
            && Set(leaves = leaves.ConvertAll(l => l.Id == decided.Id ? decided : l)));

    public Task<ImmutableArray<Leave>> Leaves(string? account, string? status, CancellationToken ct) =>
        Task.FromResult(leaves.Where(l => (account is null || l.Account == account) && (status is null || l.Status == status)).ToImmutableArray());

    public Task<ImmutableArray<Away>> Away(DateOnly first, DateOnly last, CancellationToken ct) =>
        Task.FromResult(leaves.Where(l => l.Status == LeaveStatus.Approved && l.From <= last && l.To >= first)
            .Select(l => Week.AwayOf(l, people.Find(p => p.Account == l.Account)!.DisplayName)).ToImmutableArray());

    public Task<bool> AddAsset(Asset asset, CancellationToken ct) =>
        Write(() => assets.Exists(a => a.Tag == asset.Tag) ? false : Set(assets = assets.Add(asset)));

    public Task<Asset?> FindAsset(string tag, CancellationToken ct) => Task.FromResult(assets.Find(a => a.Tag == tag) is { } found ? Held(found) : null);

    public Task<ImmutableArray<Asset>> Assets(CancellationToken ct) => Task.FromResult(assets.Select(Held).ToImmutableArray());

    public Task<bool> Assign(Asset asset, Assignment assignment, CancellationToken ct) =>
        Write(() => Open(asset.Tag) is null && Set(assignments = assignments.Add(assignment)));

    public Task<bool> Return(Asset asset, DateTimeOffset at, CancellationToken ct) =>
        Write(() => Open(asset.Tag) is { } open && Set(assignments = assignments.Replace(open, open with { ReturnedAt = Later(at, open.AssignedAt) })));

    public Task<ImmutableArray<Assignment>> History(Asset asset, CancellationToken ct) =>
        Task.FromResult(assignments.Where(s => s.Tag == asset.Tag).ToImmutableArray());

    Asset Held(Asset asset) => Open(asset.Tag) is { } open ? AssetBook.Assigned(asset, open) : asset;

    Assignment? Open(string tag) => assignments.Find(s => s.Tag == tag && s.ReturnedAt is null);

    Task<bool> Write(Func<bool> change)
    {
        lock (gate)
        {
            return Task.FromResult(change());
        }
    }

    static bool Set<T>(T _) => true;

    static DateTimeOffset Later(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;
}
