using System.Collections.Immutable;
using System.Text.Json;
using CsCheck;
using Platform.Core;
using Telesales.Core;

namespace Telesales.Tests;

public sealed class CoreTests
{
    static readonly Dictionary<string, string> StatusAfter = new()
    {
        ["no-answer"] = "contacted",
        ["connected"] = "contacted",
        ["callback"] = "callback",
        ["won"] = "won",
        ["lost"] = "lost",
    };

    static readonly DateTimeOffset Noon = new(2030, 6, 1, 12, 0, 0, TimeSpan.Zero);
    static readonly Gen<Outcome> Outcomes = Gen.Enum<Outcome>();
    static readonly Gen<string> Accounts = Gen.Char["abcdefghij"].Array[1, 3].Select(c => new string(c));
    static readonly Gen<ImmutableArray<string>> RoleSets = Gen.Int[0, 3].Select(i => i switch
    {
        0 => ImmutableArray<string>.Empty,
        1 => [Sales.Agent],
        2 => [Sales.Lead],
        _ => [Sales.Agent, Sales.Lead],
    });

    static readonly Gen<Caller> Callers = Gen.Select(Accounts, RoleSets, Gen.Int[0, 9]).Select((account, roles, op) => op == 0 ? Caller.Operator : new Caller(account, roles, false));

    [Fact]
    public void Status_follows_the_outcome_per_the_table()
    {
        Assert.Equal(StatusAfter.Keys.Order(), Kinds.Outcomes.Order());
        Outcomes.Sample(outcome => Assert.Equal(StatusAfter[Kinds.Name(outcome)], Kinds.Name(Queue.StatusAfter(outcome))));
    }

    [Fact]
    public void Status_and_outcome_names_round_trip_and_match_the_json()
    {
        Gen.Enum<LeadStatus>().Sample(s => Assert.Equal(s, Kinds.ParseStatus(Kinds.Name(s))));
        Outcomes.Sample(o => Assert.Equal(o, Kinds.ParseOutcome(Kinds.Name(o))));
        Outcomes.Sample(o => Assert.Equal("\"" + Kinds.Name(o) + "\"", JsonSerializer.Serialize(o, TelesalesJson.Default.Outcome)));
        Gen.String.Where(s => !Kinds.Outcomes.Contains(s)).Sample(s => Assert.Null(Kinds.ParseOutcome(s)));
    }

    [Fact]
    public void Acting_as_another_agent_is_for_the_operator_and_telesales_lead_only()
    {
        Gen.Select(Callers, Accounts).Sample((caller, agent) =>
        {
            var self = agent == caller.Account;
            var mayWork = caller.IsOperator || (self ? caller.Roles.Contains(Sales.Agent) : caller.Roles.Contains(Sales.Lead));
            var mayWatch = self || caller.IsOperator || caller.Roles.Contains(Sales.Lead);
            Assert.Equal(mayWork, Rules.Next(caller, agent).IsEmpty);
            Assert.Equal(mayWatch, Rules.Card(caller, agent).IsEmpty);
            Assert.Equal(mayWork, Rules.Log(caller, agent, new CallRequest(Guid.Empty, "connected", 30), Noon).IsEmpty);
        });
    }

    [Fact]
    public void A_plain_agent_asking_for_agent_is_refused_with_a_reason()
    {
        Gen.Select(Accounts, Accounts).Where((me, other) => me != other).Sample((me, other) =>
        {
            var plain = new Caller(me, [Sales.Agent], false);
            var refused = Rules.Next(plain, other).Single();
            Assert.Equal((Fault.Forbidden, "agent", "acting_as"), (refused.Fault, refused.Field, refused.Code));
            Assert.Equal("acting_as", Rules.Card(plain, other).Single().Code);
            Assert.Empty(Rules.Next(plain, me));
            Assert.Equal(me, Can.Agent(plain, null));
            Assert.Equal(me, Can.Agent(plain, "  "));
        });
    }

    [Fact]
    public void Callback_time_is_required_for_a_callback_in_the_future_and_refused_otherwise()
    {
        Gen.Select(Outcomes, Gen.Int[-120, 120], Gen.Bool).Sample((outcome, minutes, given) =>
        {
            DateTimeOffset? at = given ? Noon.AddMinutes(minutes) : null;
            var error = Rules.Callback(outcome, at, Noon);
            var expected = (outcome == Outcome.Callback, given, minutes > 0) switch
            {
                (true, false, _) => "required",
                (true, true, false) => "past",
                (false, true, _) => "only_for_callback",
                _ => null,
            };
            Assert.Equal(expected, error?.Code);
        });
    }

    [Fact]
    public void Phones_names_and_seconds_follow_their_rules()
    {
        Gen.Char["0123456789"].Array[3, 15].Select(c => "+" + new string(c)).Sample(p => Assert.Null(Rules.Phone(p)));
        Assert.Equal("phone", Rules.Phone("12")!.Code);
        Assert.Equal("phone", Rules.Phone("call me")!.Code);
        Assert.Equal("phone", Rules.Phone("+-()- ")!.Code);
        Assert.Equal("required", Rules.Name("   ")!.Code);
        Assert.Null(Rules.Name(new string('n', 100)));
        Assert.Equal("required", Rules.Name(new string('n', 101))!.Code);
        Gen.Int.Sample(s => Assert.Equal(s is >= 0 and <= Sales.MaxSeconds, Rules.Seconds(s) is null));
    }

    [Fact]
    public void A_lease_lasts_ten_minutes_and_an_expired_one_is_not_shown()
    {
        Gen.Int[-30, 30].Sample(minutes =>
        {
            var lead = new Lead(Guid.Empty, Guid.Empty, "n", null, "123", LeadStatus.New, null, "ann", Noon.AddMinutes(minutes), null, Noon);
            var visible = Queue.Visible(lead, Noon);
            Assert.Equal(minutes > 0, visible.HeldBy is not null);
            Assert.Equal(minutes > 0, Queue.Holds(lead, "ann", Noon));
        });
        Assert.Equal(Noon.AddMinutes(10), Queue.LeaseUntil(Noon));
    }

    static readonly Gen<CallSet> CallSets =
        Gen.Frequency((5, Gen.Int[0, 300]), (2, Gen.Int[0, 3000]), (1, Gen.Int[8000, 20000])).Array[0, 5].SelectMany(sizes =>
        {
            var total = sizes.Sum();
            return Gen.Select(Gen.Byte[0, 4].Array[total], Gen.Byte[0, 23].Array[total], Gen.Int[0, Sales.MaxSeconds].Array[total])
                .Select((outcomes, hours, seconds) => new CallSet(
                    [.. sizes.Select((_, i) => "agent" + i)],
                    Panels.Starts(sizes),
                    [.. outcomes],
                    [.. hours],
                    [.. seconds]));
        });

    [Fact]
    public void Simd_sums_equal_scalar_sums()
    {
        CallSets.Sample(set =>
        {
            var scalar = ScalarSums.Of(set);
            var simd = SimdSums.Of(set);
            Assert.Equal(scalar.Total, simd.Total);
            Assert.Equal(scalar.Agents, simd.Agents);
            Assert.Equal(scalar.Hours, simd.Hours);
            Assert.Equal(set.Count, simd.Hours.Sum());
        }, iter: 300);
    }

    [Fact]
    public void Simd_counts_and_sums_equal_a_plain_loop_at_every_length()
    {
        Gen.Select(Gen.Byte[0, 3].Array[0, 20000], Gen.Byte[0, 3]).Sample((values, target) =>
            Assert.Equal(values.LongCount(v => v == target), SimdSums.Count(values, target)), iter: 300);
        Gen.Int[0, int.MaxValue].Array[0, 5000].Sample(values =>
            Assert.Equal(values.Sum(v => (long)v), SimdSums.Sum(values)), iter: 300);
    }

    [Fact]
    public void The_panel_equals_a_reference_built_with_linq()
    {
        var rows = Gen.Select(Gen.Int[0, 4], Outcomes, Gen.Int[0, 86_399], Gen.Int[0, 3600])
            .Select((agent, outcome, second, seconds) => new CallRow("a" + agent, outcome, new DateTimeOffset(Noon.Date, TimeSpan.Zero).AddSeconds(second), seconds))
            .Array[0, 400];
        Gen.Select(rows, Gen.Long[0, 50]).Sample((calls, due) =>
        {
            var day = DateOnly.FromDateTime(Noon.UtcDateTime);
            var panel = Panels.Build(day, new PanelData([.. calls], due));
            var connects = calls.Count(c => c.Outcome != Outcome.NoAnswer);
            var wins = calls.Count(c => c.Outcome == Outcome.Won);
            Assert.Equal((calls.Length, connects, wins, due), ((int)panel.Calls, (int)panel.Connects, (int)panel.Wins, panel.CallbacksDue));
            Assert.Equal(connects == 0 ? 0 : Math.Round((double)wins / connects, 4), panel.Conversion);
            Assert.Equal(Enumerable.Range(0, 24).Select(h => (long)calls.Count(c => c.At.Hour == h)), panel.PerHour);
            var agents = calls.GroupBy(c => c.Agent).OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => (g.Key, g.LongCount(), g.LongCount(c => c.Outcome != Outcome.NoAnswer), g.LongCount(c => c.Outcome == Outcome.Won), g.Sum(c => (long)c.Seconds)));
            Assert.Equal(agents, panel.Agents.Select(a => (a.Agent, a.Calls, a.Connects, a.Wins, a.TalkSeconds)));
        });
    }

    [Fact]
    public void Roles_are_declared_once()
    {
        Assert.Equal([Sales.Agent, Sales.Lead], Sales.Roles.Select(r => r.Name));
    }
}
