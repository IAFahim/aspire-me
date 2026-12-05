using System.Collections.Concurrent;
using CsCheck;
using Platform.Core;
using Telesales.Core;
using Telesales.Postgres;

namespace Telesales.Tests;

public sealed class QueueTests
{
    static readonly DateTimeOffset Start = new(2031, 3, 2, 9, 0, 0, TimeSpan.Zero);

    sealed class ModelLead(Guid id, DateTimeOffset createdAt)
    {
        public Guid Id { get; } = id;
        public DateTimeOffset CreatedAt { get; } = createdAt;
        public LeadStatus Status { get; set; }
        public DateTimeOffset? CallbackAt { get; set; }
        public string? HeldBy { get; set; }
        public DateTimeOffset? LeaseUntil { get; set; }
        public DateTimeOffset? LastCalledAt { get; set; }

        public string Show(DateTimeOffset now) =>
            Kinds.Name(Status) + "|" + CallbackAt?.ToString("O") + "|" + (LeaseUntil > now ? HeldBy + "@" + LeaseUntil?.ToString("O") : "") + "|" + LastCalledAt?.ToString("O");
    }

    sealed class Model
    {
        public List<ModelLead> Leads { get; } = [];
        public bool Active { get; set; } = true;

        public ModelLead? Next(string agent, DateTimeOffset now)
        {
            var mine = Leads.Where(l => l.HeldBy == agent && l.LeaseUntil > now).OrderByDescending(l => l.LeaseUntil).ThenBy(l => l.Id.ToString(), StringComparer.Ordinal).FirstOrDefault();
            if (mine is not null || !Active)
            {
                return mine;
            }

            var pick = Leads
                .Where(l => Queue.IsOpen(l.Status) && (l.Status != LeadStatus.Callback || l.CallbackAt <= now) && !(l.LeaseUntil > now))
                .OrderByDescending(l => l.Status == LeadStatus.Callback)
                .ThenBy(l => l.CallbackAt ?? DateTimeOffset.MaxValue)
                .ThenBy(l => l.LastCalledAt ?? DateTimeOffset.MinValue)
                .ThenBy(l => l.CreatedAt)
                .ThenBy(l => l.Id.ToString(), StringComparer.Ordinal)
                .FirstOrDefault();
            if (pick is not null)
            {
                pick.HeldBy = agent;
                pick.LeaseUntil = Queue.LeaseUntil(now);
            }

            return pick;
        }

        public string Log(string agent, ModelLead lead, Outcome outcome, DateTimeOffset? callbackAt, DateTimeOffset now)
        {
            if (Rules.Callback(outcome, callbackAt, now) is not null)
            {
                return "no Invalid";
            }

            if (lead.HeldBy != agent || !(lead.LeaseUntil > now))
            {
                return "no Conflict";
            }

            lead.Status = Queue.StatusAfter(outcome);
            lead.CallbackAt = outcome == Outcome.Callback ? callbackAt : null;
            lead.HeldBy = null;
            lead.LeaseUntil = null;
            lead.LastCalledAt = now;
            return "ok " + Kinds.Name(lead.Status);
        }
    }

    sealed record Step(int Kind, int Agent, int Lead, Outcome Outcome, int Minutes, int Extra);

    static readonly Gen<Step> Steps = Gen.Select(Gen.Int[0, 11], Gen.Int[0, 2], Gen.Int[0, 30], Gen.Enum<Outcome>(), Gen.Int[-5, 90], Gen.Int[0, 9])
        .Select((kind, agent, lead, outcome, minutes, extra) => new Step(kind, agent, lead, outcome, minutes, extra));

    [Fact]
    public async Task The_store_serves_leads_in_the_order_of_a_reference_model()
    {
        await Steps.Array[1, 40].SampleAsync(async steps =>
        {
            var run = Callers.Run();
            var clock = new SetClock(Start);
            var ops = await Local.Ops(clock, new SeqIds());
            var campaign = (await ops.AddCampaign(Caller.Operator, new CampaignRequest(run + "queue"), Local.Ct)).Value!;
            var model = new Model();
            var lastHeld = new Dictionary<string, ModelLead>();
            foreach (var step in steps)
            {
                var agent = run + "a" + step.Agent;
                var me = Callers.Agent(agent);
                var now = clock.Now;
                switch (step.Kind)
                {
                    case 0 or 1:
                        var added = await ops.AddLead(Caller.Operator, new LeadRequest(campaign.Id, "lead " + model.Leads.Count, null, "555 0100"), Local.Ct);
                        model.Leads.Add(new ModelLead(added.Value!.Id, now));
                        break;
                    case 2 or 3 or 4:
                        var expected = model.Next(agent, now);
                        var got = await ops.Next(me, null, campaign.Id, Local.Ct);
                        Assert.Equal(expected?.Id, got.Value?.Id);
                        Assert.Equal(expected is null, !got.Ok && got.Errors.Single().Fault == Fault.NotFound);
                        if (expected is not null)
                        {
                            lastHeld[agent] = expected;
                        }

                        break;
                    case 5 or 6 or 7 when model.Leads.Count > 0:
                        var target = step.Kind < 7 && lastHeld.TryGetValue(agent, out var held) ? held : model.Leads[step.Lead % model.Leads.Count];
                        DateTimeOffset? callback = step.Outcome == Outcome.Callback || step.Extra == 0 ? now.AddMinutes(step.Minutes) : null;
                        var want = model.Log(agent, target, step.Outcome, callback, now);
                        var logged = await ops.Log(me, null, new CallRequest(target.Id, Kinds.Name(step.Outcome), step.Extra * 30, null, callback), Local.Ct);
                        Assert.Equal(want, logged.Ok ? "ok " + Kinds.Name(logged.Value!.Lead.Status) : "no " + logged.Errors.Max(e => e.Fault));
                        break;
                    case 8 or 9:
                        clock.Advance(TimeSpan.FromMinutes(Math.Abs(step.Minutes) % 16));
                        break;
                    case 10:
                        model.Active = !model.Active;
                        await ops.SetCampaign(Caller.Operator, campaign.Id, new CampaignRequest(campaign.Name, model.Active), Local.Ct);
                        break;
                }
            }

            var stored = (await ops.Leads(Caller.Operator, new LeadQuery(campaign.Id, Limit: 500), Local.Ct)).Value!.Leads;
            var at = clock.Now;
            Assert.Equal(model.Leads.Select(l => l.Id), stored.Select(l => l.Id));
            Assert.Equal(model.Leads.Select(l => l.Show(at)), stored.Select(l => Show(l, at)));
        }, iter: 80);
    }

    static string Show(Lead lead, DateTimeOffset now) =>
        Kinds.Name(lead.Status) + "|" + lead.CallbackAt?.ToString("O") + "|" + (lead.LeaseUntil > now ? lead.HeldBy + "@" + lead.LeaseUntil?.ToString("O") : "") + "|" + lead.LastCalledAt?.ToString("O");

    sealed record Hold(string Agent, Guid Lead, long From, long To);

    sealed record Logged(Guid Lead, Outcome Outcome, long At);

    [Fact]
    public async Task Under_concurrent_next_lead_no_two_agents_hold_one_lead_and_nobody_holds_two()
    {
        var scripts = Gen.Int[0, 9].Array[3, 16].Array[8];
        await Gen.Select(Gen.Int[1, 20], Gen.Int[2, 8], scripts).SampleAsync(async (leadCount, agentCount, plans) =>
        {
            await using var source = Db.Open(32);
            var run = Callers.Run();
            var clock = new SetClock(Start);
            var ops = new TelesalesOps(new TelesalesStore(source), clock, new V7Ids(), new ChangeLog());
            var campaign = (await ops.AddCampaign(Caller.Operator, new CampaignRequest(run + "race"), Local.Ct)).Value!;
            for (var i = 0; i < leadCount; i++)
            {
                await ops.AddLead(Caller.Operator, new LeadRequest(campaign.Id, "lead " + i, null, "555 0100"), Local.Ct);
            }

            var sequence = 0L;
            var holds = new ConcurrentBag<Hold>();
            var logs = new ConcurrentBag<Logged>();
            using var go = new ManualResetEventSlim();
            var agents = Enumerable.Range(0, agentCount).Select(a => Task.Run(async () =>
            {
                var agent = run + "a" + a;
                var me = Callers.Agent(agent);
                Guid? held = null;
                var from = 0L;
                go.Wait(Local.Ct);
                foreach (var action in plans[a])
                {
                    if (action >= 6)
                    {
                        if (held is not { } lead)
                        {
                            continue;
                        }

                        var outcome = (Outcome)((action + a) % 5);
                        var to = Interlocked.Increment(ref sequence);
                        var result = await ops.Log(me, null, new CallRequest(lead, Kinds.Name(outcome), 60, null, outcome == Outcome.Callback ? clock.Now.AddHours(1) : null), Local.Ct);
                        Assert.True(result.Ok, string.Join(", ", result.Errors));
                        logs.Add(new Logged(lead, outcome, Interlocked.Increment(ref sequence)));
                        holds.Add(new Hold(agent, lead, from, to));
                        held = null;
                        continue;
                    }

                    var tries = action >= 4 ? 3 : 1;
                    var answers = await Task.WhenAll(Enumerable.Range(0, tries).Select(_ => ops.Next(me, null, campaign.Id, Local.Ct)));
                    var stamp = Interlocked.Increment(ref sequence);
                    Assert.All(answers.Where(r => !r.Ok), r => Assert.Equal(Fault.NotFound, r.Errors.Single().Fault));
                    var ids = answers.Where(r => r.Ok).Select(r => r.Value!.Id).Distinct().ToList();
                    Assert.True(ids.Count <= 1, agent + " was given two leads at once: " + string.Join(", ", ids));
                    if (held is { } mine)
                    {
                        Assert.All(answers, r => Assert.Equal(mine, r.Value?.Id));
                    }
                    else if (ids is [var taken])
                    {
                        held = taken;
                        from = stamp;
                    }
                }

                if (held is { } kept)
                {
                    holds.Add(new Hold(agent, kept, from, long.MaxValue));
                }
            }, Local.Ct)).ToList();
            go.Set();
            await Task.WhenAll(agents);

            foreach (var lead in holds.GroupBy(h => h.Lead))
            {
                var spans = lead.OrderBy(h => h.From).ToList();
                for (var i = 1; i < spans.Count; i++)
                {
                    Assert.True(spans[i - 1].To < spans[i].From, "two agents held lead " + lead.Key + " at once: " + spans[i - 1] + " and " + spans[i]);
                }
            }

            var stored = (await ops.Leads(Caller.Operator, new LeadQuery(campaign.Id, Limit: 500), Local.Ct)).Value!.Leads;
            var last = logs.GroupBy(l => l.Lead).ToDictionary(g => g.Key, g => g.MaxBy(l => l.At)!.Outcome);
            Assert.All(stored, l => Assert.Equal(last.TryGetValue(l.Id, out var outcome) ? Queue.StatusAfter(outcome) : LeadStatus.New, l.Status));
            Assert.All(stored.Where(l => l.HeldBy is not null).GroupBy(l => l.HeldBy), g => Assert.Single(g));
            var calls = await Db.Scalar("SELECT count(*) FROM calls c JOIN leads l ON l.id = c.lead_id WHERE l.campaign_id = @campaign", ("campaign", campaign.Id));
            Assert.Equal(logs.Count, calls);
        }, iter: 60, threads: 1);
    }
}
