using CsCheck;
using PingPong.Core;
using Platform.Core;

namespace PingPong.Tests;

public sealed class CoreTests
{
    static readonly Gen<string> Names = Gen.Char["abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-_."].Array[1, Game.MaxName].Select(c => new string(c));
    static readonly Gen<string> BadNames = Gen.OneOf(
        Gen.Const(""),
        Gen.Char[" /\\?#%@!é"].Array[1, 8].Select(c => "a" + new string(c)),
        Gen.Const(new string('a', Game.MaxName + 1)));
    static readonly Gen<string?> Messages = Gen.Frequency((1, Gen.Const((string?)null)), (4, Gen.String[0, Game.MaxMessage].Select(s => (string?)s)));

    [Fact]
    public void Valid_names_pass_and_bad_names_fail()
    {
        Names.Sample(name => Assert.Null(Rules.Name(name)));
        BadNames.Sample(name => Assert.Equal("name", Rules.Name(name)!.Code));
    }

    [Fact]
    public void Hit_adds_exactly_one_and_keeps_the_name()
    {
        Gen.Select(Names, Gen.Long[0, long.MaxValue - 1], Messages).Sample((name, count, message) =>
        {
            var before = new Player(name, count, null, null);
            var after = Game.Hit(before, message, DateTimeOffset.UnixEpoch);
            Assert.Equal(count + 1, after.Count);
            Assert.Equal(name, after.Name);
            Assert.Equal(message, after.LastMessage);
        });
    }

    [Fact]
    public void Reply_is_pong_then_the_message()
    {
        Messages.Sample(message => Assert.Equal(message is null ? "pong" : "pong: " + message, Game.Reply(message)));
    }

    [Fact]
    public void Top_is_ranked_sorted_unique_and_bounded()
    {
        var counts = Gen.Dictionary(Names, Gen.Long[0, 1_000_000])[0, 200];
        Gen.Select(counts, Gen.Int[1, Game.MaxTop]).Sample((table, take) =>
        {
            var top = Game.Top(table, take);
            Assert.Equal(Math.Min(take, table.Count), top.Length);
            Assert.Equal(Enumerable.Range(1, top.Length), top.Select(e => e.Rank));
            Assert.Equal(top.Length, top.Select(e => e.Player).Distinct().Count());
            for (var i = 1; i < top.Length; i++)
            {
                var (a, b) = (top[i - 1], top[i]);
                Assert.True(a.Count > b.Count || a.Count == b.Count && string.CompareOrdinal(a.Player, b.Player) < 0);
            }

            Assert.All(top, e => Assert.Equal(table[e.Player], e.Count));
        });
    }

    [Fact]
    public void Error_order_does_not_hide_a_second_error()
    {
        var errors = Rules.Rally("bad name", 0);
        Assert.Equal(["player", "hits"], errors.Select(e => e.Field));
        Assert.All(errors, e => Assert.Equal(Fault.Invalid, e.Fault));
    }

    [Fact]
    public async Task A_valid_ping_adds_one_and_an_invalid_ping_changes_nothing()
    {
        await Gen.Select(Names, Messages, Gen.Bool).SampleAsync(async (name, message, valid) =>
        {
            var changes = new ChangeLog();
            var ops = Local.Ops(changes);
            var sent = valid ? name : name + " ";
            var result = await ops.Ping(Local.Player, sent, message, Local.Ct);
            var stored = await ops.Get(Local.Player, name, Local.Ct);
            Assert.Equal(valid, result.Ok);
            Assert.Equal(valid ? 1 : 0, stored.Ok ? stored.Value!.Count : 0);
            Assert.Equal(valid ? 1 : 0, changes.Seen.Count);
        }, iter: 200);
    }

    [Fact]
    public async Task A_rally_of_n_equals_n_pings()
    {
        await Gen.Select(Names, Gen.Int[1, 50]).SampleAsync(async (name, hits) =>
        {
            var rally = Local.Ops();
            var pings = Local.Ops();
            var score = await rally.Rally(Local.Player, name, hits, Local.Ct);
            for (var i = 1; i <= hits; i++)
            {
                await pings.Ping(Local.Player, name, Game.RallyMessage(i, hits), Local.Ct);
            }

            var a = (await rally.Get(Local.Player, name, Local.Ct)).Value!;
            var b = (await pings.Get(Local.Player, name, Local.Ct)).Value!;
            Assert.Equal(hits, score.Value!.Count);
            Assert.Equal((b.Count, b.LastMessage), (a.Count, a.LastMessage));
        }, iter: 100);
    }

    [Fact]
    public async Task Only_an_admin_removes_or_resets()
    {
        var ops = Local.Ops();
        await ops.Ping(Local.Player, "ann", null, Local.Ct);
        var refused = await ops.Remove(Local.Player, "ann", Local.Ct);
        Assert.Equal(Fault.Forbidden, refused.Errors.Single().Fault);
        Assert.Equal(Fault.Forbidden, (await ops.ResetAll(Local.Player, Local.Ct)).Errors.Single().Fault);
        Assert.True((await ops.Get(Local.Player, "ann", Local.Ct)).Ok);

        Assert.True((await ops.Remove(Local.Admin, "ann", Local.Ct)).Ok);
        Assert.Equal(Fault.NotFound, (await ops.Get(Local.Player, "ann", Local.Ct)).Errors.Single().Fault);
    }

    [Fact]
    public void Roles_are_declared_once()
    {
        Assert.Equal([Game.Admin], Game.Roles.Select(r => r.Name));
    }
}
