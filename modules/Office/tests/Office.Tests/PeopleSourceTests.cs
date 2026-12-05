using System.Collections.Immutable;
using Office.Core;
using Office.Module;
using Platform.Core;

namespace Office.Tests;

public sealed class PeopleSourceTests
{
    sealed class Elsewhere(params Person[] people) : IPeopleSource
    {
        public Task<Person?> FindPerson(string account, CancellationToken ct) => Task.FromResult(people.FirstOrDefault(p => p.Account == account));

        public Task<ImmutableArray<Person>> People(string? team, CancellationToken ct) => Task.FromResult(people.Where(p => team is null || p.Team == team).ToImmutableArray());
    }

    static readonly Person Zoe = new(Guid.CreateVersion7(), "zoe", "Zoe Quinn", "sales", "zoe@example.org", DateTimeOffset.UnixEpoch);
    static readonly DateOnly Day = new(2027, 3, 1);

    static OfficeOps Ops(IOfficeStore store, IPeopleSource? others, ChangeLog? log = null) => new(store, new StepClock(), new Ids(), log ?? new ChangeLog(), others);

    [Fact]
    public async Task Without_another_source_an_unknown_person_cannot_take_leave()
    {
        var result = await Ops(new MemoryStore(), null).RequestLeave(Caller.Operator, new NewLeave("zoe", Day, Day, LeaveKind.Sick, null), Local.Ct);
        Assert.Equal("not_found", Assert.Single(result.Errors).Code);
    }

    [Fact]
    public async Task A_person_known_only_elsewhere_is_enrolled_on_first_use()
    {
        var store = new MemoryStore();
        var log = new ChangeLog();
        var ops = Ops(store, new Elsewhere(Zoe), log);

        var leave = await ops.RequestLeave(Caller.Operator, new NewLeave("zoe", Day, Day, LeaveKind.Sick, null), Local.Ct);

        Assert.True(leave.Ok);
        Assert.Equal("Zoe Quinn", (await store.FindPerson("zoe", Local.Ct))?.DisplayName);
        Assert.Contains((Staff.Module, Topics.People, "zoe"), log.Seen);
    }

    [Fact]
    public async Task The_list_is_office_people_first_then_people_only_elsewhere_once_each()
    {
        var store = new MemoryStore();
        var ops = Ops(store, new Elsewhere(Zoe, Zoe with { Account = "ann", DisplayName = "Ann from elsewhere" }));
        await ops.AddPerson(Caller.Operator, new NewPerson("ann", "Ann Office", "ops", "ann@example.org"), Local.Ct);

        var people = await ops.People(Caller.Operator, null, Local.Ct);

        Assert.Equal(["ann:Ann Office", "zoe:Zoe Quinn"], people.Value!.Items.Select(p => p.Account + ":" + p.DisplayName));
    }

    [Fact]
    public async Task A_person_from_elsewhere_that_office_could_not_hold_is_not_enrolled()
    {
        var store = new MemoryStore();
        var ops = Ops(store, new Elsewhere(Zoe with { Email = "" }));
        var result = await ops.RequestLeave(Caller.Operator, new NewLeave("zoe", Day, Day, LeaveKind.Sick, null), Local.Ct);
        Assert.Equal("not_found", Assert.Single(result.Errors).Code);
        Assert.Null(await store.FindPerson("zoe", Local.Ct));
    }

    [Fact]
    public void Merging_with_nobody_changes_nothing() =>
        Assert.Equal([Zoe], Roster.Merge([Zoe], []));
}
