using CsCheck;
using Platform.Core;
using Telesales.Core;

namespace Telesales.Tests;

[Collection(HostGroup.Name)]
public sealed class DiffTests(TelesalesHost host)
{
    public sealed record Step(int Kind, int Who, int A, int B, Outcome Outcome, int V);

    static readonly Gen<Step> Steps = Gen.Select(Gen.Int[0, 11], Gen.Int[0, 3], Gen.Int[0, 2], Gen.Int[0, 7], Gen.Enum<Outcome>(), Gen.Int[-2, 3])
        .Select((kind, who, a, b, outcome, v) => new Step(kind, who, a, b, outcome, v));

    [Fact]
    public async Task Ops_over_the_store_and_http_against_the_host_give_equal_answers()
    {
        var store = await Db.Store();
        await Steps.Array[1, 30].SampleAsync(async script =>
        {
            var local = new Runner(Callers.Run(), (_, caller) => Local.Ops().GetAwaiter().GetResult());
            var remote = new Runner(Callers.Run(), (_, caller) => host.Remote(caller));
            foreach (var step in script)
            {
                Assert.Equal(await local.Run(step), await remote.Run(step));
            }
        }, iter: 40, threads: 1);
    }

    sealed class Runner(string prefix, Func<int, Caller, ITelesales> door)
    {
        readonly Dictionary<int, ITelesales> doors = [];
        readonly List<Guid> campaigns = [];
        readonly List<Guid> leads = [];
        readonly Dictionary<string, Guid> held = [];
        readonly Dictionary<Guid, int> seen = [];

        static CancellationToken Ct => Local.Ct;

        public async Task<string> Run(Step s)
        {
            var caller = Caller(s.Who);
            var ops = Door(s.Who, caller);
            var agent = s.Who == 0 || s.V < 1 ? prefix + "a" + s.A : null;
            var who = agent ?? caller.Account;
            var text = s.Kind switch
            {
                0 => Show(await ops.AddCampaign(caller, new CampaignRequest(prefix + "c" + s.A, s.V >= 0), Ct), Remember<Telesales.Core.Campaign>(campaigns)),
                1 => Show(await ops.SetCampaign(caller, Campaign(s), new CampaignRequest(prefix + "c" + (s.A + s.V % 2), s.V > 0), Ct), Campaign),
                2 => Show(await ops.AddLead(caller, new LeadRequest(Campaign(s), s.V == -1 ? " " : "lead " + s.B, s.V == 2 ? "Acme" : null, s.V == 3 ? "x" : "555 01" + s.B), Ct), Remember<Telesales.Core.Lead>(leads)),
                3 => Show(await ops.EditLead(caller, Lead(s), new LeadEdit("edited " + s.B, s.V == 1 ? "Initech" : null, s.V == -2 ? "" : "555 0199"), Ct), Lead),
                4 => Show(await ops.Next(caller, agent, Campaign(s), Ct), l => Hold(who, l)),
                5 => Show(await ops.Card(caller, agent, Ct), Card),
                6 => Show(await ops.Log(caller, agent, Call(s, who), Ct), l => Logged(who, l)),
                7 => Show(await ops.Leads(caller, new LeadQuery(Campaign(s), s.V == 3 ? "bogus" : s.V == 2 ? "new" : null, null, s.V == -2 ? 0 : 50), Ct), l => List(l.Leads.Select(Lead)) + "|" + Id(l.Next)),
                8 => Show(await ops.Calls(caller, new CallQuery(Lead(s), s.V == 3 ? "bad name" : null, null, null, 50), Ct), l => List(l.Calls.Select(Call))),
                9 => Show(await ops.Lead(caller, Lead(s), Ct), Lead),
                10 => Show(await ops.Campaign(caller, Campaign(s), Ct), Campaign),
                _ => Show(await ops.Panel(caller, null, Ct), Panel),
            };
            return text.Replace(prefix, "", StringComparison.Ordinal);
        }

        Caller Caller(int who) => who switch
        {
            0 => Platform.Core.Caller.Operator,
            1 => Callers.Agent(prefix + "u1"),
            2 => Callers.Lead(prefix + "u2"),
            _ => Callers.Nobody(prefix + "u3"),
        };

        ITelesales Door(int who, Caller caller)
        {
            if (!doors.TryGetValue(who, out var ops))
            {
                doors[who] = ops = door(who, caller);
            }

            return ops;
        }

        Guid Campaign(Step s) => s.V == -2 || campaigns.Count == 0 ? Missing(s) : campaigns[s.A % campaigns.Count];

        Guid Lead(Step s) => s.V == -2 || leads.Count == 0 ? Missing(s) : leads[s.B % leads.Count];

        static Guid Missing(Step s) => new(s.B + 1, (short)s.A, (short)0x7000, 0, 0, 0, 0, 0, 0, 0, 1);

        CallRequest Call(Step s, string who)
        {
            var lead = s.V >= 0 && held.TryGetValue(who, out var mine) ? mine : Lead(s);
            DateTimeOffset? callback = s.Outcome == Outcome.Callback || s.V == 3 ? DateTimeOffset.UtcNow.AddHours(s.V) : null;
            return new CallRequest(lead, s.V == -1 ? "maybe" : Kinds.Name(s.Outcome), s.V == -2 ? -5 : 30 * s.B, s.V == 1 ? "spoke to " + s.B : null, callback);
        }

        Func<T, string> Remember<T>(List<Guid> into) where T : class => value =>
        {
            var id = value switch { Telesales.Core.Campaign c => c.Id, Telesales.Core.Lead l => l.Id, _ => Guid.Empty };
            into.Add(id);
            return value switch { Telesales.Core.Campaign c => Campaign(c), Telesales.Core.Lead l => Lead(l), _ => "" };
        };

        string Hold(string who, Lead lead)
        {
            held[who] = lead.Id;
            return Lead(lead);
        }

        string Logged(string who, CallLogged logged)
        {
            held.Remove(who);
            return Call(logged.Call) + " => " + Lead(logged.Lead);
        }

        string Id(Guid? id)
        {
            if (id is not { } known)
            {
                return "-";
            }

            if (!seen.TryGetValue(known, out var n))
            {
                seen[known] = n = seen.Count;
            }

            return "#" + n;
        }

        string Campaign(Campaign c) => Id(c.Id) + " " + c.Name + " " + c.Active;

        string Lead(Lead l) => string.Join(" ", Id(l.Id), Id(l.Campaign), l.Name, l.Company, l.Phone, Kinds.Name(l.Status), l.CallbackAt is null ? "" : "cb", l.HeldBy, l.LeaseUntil is null ? "" : "leased", l.LastCalledAt is null ? "" : "called");

        string Call(Call c) => string.Join(" ", Id(c.Id), Id(c.Lead), c.Agent, Kinds.Name(c.Outcome), c.Seconds, c.Notes, c.CallbackAt is null ? "" : "cb");

        string Card(LeadCard c) => string.Join(" ", c.Agent, c.Holding, c.Headline, c.Campaign, c.Company, c.Phone, c.Status, Id(c.Lead), List(c.History.Select(h => h.Agent + ":" + Kinds.Name(h.Outcome) + ":" + h.Seconds)));

        string Panel(Panel p) => List(p.Agents.Where(a => a.Agent.StartsWith(prefix, StringComparison.Ordinal)).Select(a => string.Join(" ", a.Agent, a.Calls, a.Connects, a.Wins, a.TalkSeconds, a.Conversion)));

        static string List(IEnumerable<string> items) => "[" + string.Join(", ", items) + "]";

        static string Show<T>(Result<T> result, Func<T, string> value) => Local.Show(result, value);
    }
}
