using CsCheck;
using Office.Core;
using Platform.Core;

namespace Office.Tests;

public sealed class ModelTests
{
    static readonly DateOnly Start = new(2027, 3, 1);

    [Fact]
    public Task The_memory_store_follows_the_reference_model() => Follows(() => new Office.Module.MemoryStore(), 300);

    [Fact]
    public Task The_postgres_store_follows_the_reference_model()
    {
        Assert.SkipWhen(Db.Missing, Db.Why);
        return Follows(Db.Store, 60);
    }

    [Fact]
    public async Task A_decision_is_final()
    {
        var decisions = Gen.Select(Gen.Bool, Gen.Bool.Array[1, 6]);
        await decisions.SampleAsync(async (first, later) =>
        {
            var ops = Local.Memory();
            var id = await PendingLeave(ops);
            var decided = await Decide(ops, id, first);
            Assert.True(decided.Ok);
            foreach (var again in later)
            {
                var second = await Decide(ops, id, again);
                Assert.Equal(Fault.Conflict, Assert.Single(second.Errors).Fault);
            }

            Assert.Equal(decided.Value, (await ops.Leave(Local.Operator, id, Local.Ct)).Value);
        }, iter: 200);
    }

    [Fact]
    public async Task An_asset_never_has_two_open_assignments()
    {
        var moves = Gen.Select(Gen.Int[0, 1], Gen.Int[0, 2], Gen.Int[0, 2]).Array[1, 60];
        await moves.SampleAsync(async script =>
        {
            var ops = Local.Memory();
            var run = new Run(Local.Prefix(), Start);
            await People(ops, run, 3);
            await Assets(ops, run, 3);
            foreach (var (move, tag, who) in script)
            {
                await (move == 0 ? ops.Assign(Local.Operator, run.Tag(tag), run.Account(who), Local.Ct) : ops.Return(Local.Operator, run.Tag(tag), Local.Ct));
                var history = (await ops.History(Local.Operator, run.Tag(tag), Local.Ct)).Value!;
                Assert.True(history.Assignments.Count(a => a.ReturnedAt is null) <= 1);
                Assert.Equal(history.Assignments.LastOrDefault(a => a.ReturnedAt is null)?.Account, (await ops.Asset(Local.Operator, run.Tag(tag), Local.Ct)).Value!.Holder);
            }
        }, iter: 200);
    }

    [Fact]
    public async Task Concurrent_assignments_of_one_asset_leave_one_holder()
    {
        Assert.SkipWhen(Db.Missing, Db.Why);
        var ops = Local.Ops(Db.Store());
        var run = new Run(Local.Prefix(), Start);
        await People(ops, run, 4);
        await Assets(ops, run, 1);
        var tries = await Task.WhenAll(Enumerable.Range(0, 4).Select(who => Task.Run(() => ops.Assign(Local.Operator, run.Tag(0), run.Account(who), Local.Ct))));
        Assert.Equal(1, tries.Count(t => t.Ok));
        Assert.All(tries.Where(t => !t.Ok), t => Assert.Equal(Fault.Conflict, t.Errors.Max(e => e.Fault)));
        var history = (await ops.History(Local.Operator, run.Tag(0), Local.Ct)).Value!;
        Assert.Single(history.Assignments);
    }

    [Fact]
    public async Task Concurrent_decisions_on_one_request_leave_one_decision()
    {
        Assert.SkipWhen(Db.Missing, Db.Why);
        var ops = Local.Ops(Db.Store());
        var id = await PendingLeave(ops);
        var tries = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => Task.Run(() => Decide(ops, id, i % 2 == 0))));
        Assert.Equal(1, tries.Count(t => t.Ok));
        Assert.Equal(tries.Single(t => t.Ok).Value!.Status, (await ops.Leave(Local.Operator, id, Local.Ct)).Value!.Status);
    }

    [Fact]
    public async Task Every_write_leaves_a_change_hint_and_reads_leave_none()
    {
        var changes = new ChangeLog();
        var ops = Local.Memory(changes);
        var run = new Run(Local.Prefix(), Start);
        await People(ops, run, 1);
        await Assets(ops, run, 1);
        await ops.Assign(Local.Operator, run.Tag(0), run.Account(0), Local.Ct);
        await ops.People(Local.Operator, null, Local.Ct);
        Assert.Equal([("office", "people", run.Account(0)), ("office", "assets", run.Tag(0)), ("office", "assets", run.Tag(0))], changes.Seen);
    }

    static async Task Follows(Func<IOfficeStore> store, int iterations) =>
        await Step.Scripts.SampleAsync(async script =>
        {
            var run = new Run(Local.Prefix(), Start);
            var model = new Model(run);
            var ops = Local.Ops(store());
            foreach (var step in script)
            {
                Assert.Equal(model.Expect(step).Coarse, (await run.Do(ops, Local.Operator, step, Local.Ct)).Coarse);
                Assert.InRange(model.OpenAssignments(step.What), 0, 1);
            }
        }, iter: iterations, threads: 1);

    static async Task<Guid> PendingLeave(IOffice ops)
    {
        var run = new Run(Local.Prefix(), Start);
        await People(ops, run, 1);
        return (await ops.RequestLeave(Local.Operator, new NewLeave(run.Account(0), Start, Start.AddDays(2), LeaveKind.Holiday, null), Local.Ct)).Value!.Id;
    }

    static Task<Result<Leave>> Decide(IOffice ops, Guid id, bool approve) =>
        approve ? ops.Approve(Local.Operator, id, Local.Ct) : ops.Decline(Local.Operator, id, Local.Ct);

    static async Task People(IOffice ops, Run run, int count)
    {
        for (var who = 0; who < count; who++)
        {
            Assert.True((await ops.AddPerson(Local.Operator, new NewPerson(run.Account(who), "Person " + who, "team", "p" + who + "@example.org"), Local.Ct)).Ok);
        }
    }

    static async Task Assets(IOffice ops, Run run, int count)
    {
        for (var tag = 0; tag < count; tag++)
        {
            Assert.True((await ops.AddAsset(Local.Operator, new NewAsset(run.Tag(tag), AssetKind.Laptop), Local.Ct)).Ok);
        }
    }
}
