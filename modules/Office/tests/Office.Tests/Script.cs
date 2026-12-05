using System.Collections.Immutable;
using CsCheck;
using Office.Core;
using Platform.Core;

namespace Office.Tests;

public sealed record Step(int Verb, int Who, int What, int Day, int Len, bool Bad, bool Flag)
{
    static readonly int[] Weighted = [0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 4, 5, 5, 5, 5, 6, 6, 6, 7, 7, 7, 8, 9, 10, 11];

    static readonly Step[] Setup = [.. Enumerable.Range(0, 3).SelectMany(i => new[] { new Step(0, i, i, 0, 0, false, true), new Step(4, i, i, 0, 0, false, i % 2 == 0) })];

    public static readonly Gen<Step> Gen = CsCheck.Gen.Select(CsCheck.Gen.Int[0, Weighted.Length - 1], CsCheck.Gen.Int[0, 3], CsCheck.Gen.Int[0, 3], CsCheck.Gen.Int[0, 20], CsCheck.Gen.Int[0, 9], CsCheck.Gen.Int[0, 9], CsCheck.Gen.Bool,
        (verb, who, what, day, len, bad, flag) => new Step(Weighted[verb], who, what, day, len, bad == 0, flag));

    public static readonly Gen<Step[]> Scripts = Gen.Array[1, 40].Select(steps => (Step[])[.. Setup, .. steps]);
}

public sealed record Outcome(bool Ok, string Value, Fault Worst, string Codes)
{
    public string Full => Ok ? "ok " + Value : "no " + Worst + " " + Codes;

    public string Coarse => Ok ? "ok " + Value : "no " + Worst;

    public static Outcome Yes(string value) => new(true, value, default, "");

    public static Outcome No(Fault fault) => new(false, "", fault, "");

    public static Outcome Of<T>(Result<T> result, Func<T, string> show) => result.Ok
        ? Yes(show(result.Value!))
        : new(false, "", result.Errors.Max(e => e.Fault), string.Join(";", result.Errors.Select(e => e.Field + ":" + e.Code).Order(StringComparer.Ordinal)));
}

public sealed class Run(string prefix, DateOnly start)
{
    static readonly Guid Unknown = Guid.Parse("00000000-0000-7000-8000-000000000001");
    static readonly string[] Kinds = [LeaveKind.Holiday, LeaveKind.Sick, LeaveKind.Other];

    readonly List<Guid> leaves = [];

    public DateOnly Start => start;

    public int Leaves => leaves.Count;

    public string Account(int who, bool bad = false) => bad ? "bad name" : prefix + "a" + who;

    public string Tag(int what, bool bad = false) => bad ? "bad tag!" : prefix + "t" + what;

    public static string Kind(Step s) => s.Bad && s.Flag ? "nap" : Kinds[s.What % 3];

    public static int To(Step s) => s.Bad && !s.Flag ? s.Day - 1 : s.Day + s.Len;

    public static int LeaveIndex(Step s, int count) => s.Day % (count + 1);

    public DateOnly Day(int day) => start.AddDays(day);

    public Guid LeaveId(Step s) => LeaveIndex(s, leaves.Count) is var i && i < leaves.Count ? leaves[i] : Unknown;

    public string Strip(string text) => text.Replace(prefix, "", StringComparison.Ordinal);

    public async Task<Outcome> Do(IOffice ops, Caller caller, Step s, CancellationToken ct) => s.Verb switch
    {
        0 => Show(await ops.AddPerson(caller, new NewPerson(Account(s.Who), "Name " + s.Who, "team" + s.What % 2, s.Bad ? "not-an-email" : "a" + s.Who + "@example.org"), ct), PersonText),
        1 => Show(Keep(await ops.RequestLeave(caller, new NewLeave(Account(s.Who), Day(s.Day), Day(To(s)), Kind(s), null), ct)), LeaveText),
        2 => Show(await ops.Approve(caller, LeaveId(s), ct), LeaveText),
        3 => Show(await ops.Decline(caller, LeaveId(s), ct), LeaveText),
        4 => Show(await ops.AddAsset(caller, new NewAsset(Tag(s.What, s.Bad), s.Flag ? AssetKind.Laptop : AssetKind.Phone), ct), AssetText),
        5 => Show(await ops.Assign(caller, Tag(s.What), Account(s.Who, s.Bad), ct), AssetText),
        6 => Show(await ops.Return(caller, Tag(s.What, s.Bad), ct), AssetText),
        7 => Show(await ops.OutThisWeek(caller, Day(s.Day), ct), WeekText),
        8 => Show(await ops.People(caller, null, ct), p => string.Join(",", p.Items.Where(Mine).Select(x => x.Account))),
        9 => Show(await ops.History(caller, Tag(s.What, s.Bad), ct), HistoryText),
        10 => Show(await ops.Leave(caller, LeaveId(s), ct), LeaveText),
        _ => Show(await ops.ChangePerson(caller, Account(s.Who), new PersonChange(null, "team" + s.What % 2, s.Bad ? "bad" : null), ct), PersonText),
    };

    public static string PersonText(Person p) => p.Account + "|" + p.DisplayName + "|" + p.Team + "|" + p.Email;

    public static string LeaveText(Leave l) => l.Account + "|" + l.From + "|" + l.To + "|" + l.Kind + "|" + l.Status;

    public static string AssetText(Asset a) => a.Tag + "|" + a.Kind + "|" + (a.Holder ?? "-");

    public static string HistoryText(AssetHistory h) => h.Tag + "|" + string.Join(",", h.Assignments.Select(a => a.Account + (a.ReturnedAt is null ? "*" : "")));

    public string WeekText(OutThisWeek w) =>
        w.Week + "|" + string.Join(",", w.People.Where(a => a.Account.StartsWith(prefix, StringComparison.Ordinal)).Select(a => a.Account + ":" + a.From + ":" + a.To).Order(StringComparer.Ordinal));

    bool Mine(Person p) => p.Account.StartsWith(prefix, StringComparison.Ordinal);

    Result<Leave> Keep(Result<Leave> result)
    {
        if (result.Ok)
        {
            leaves.Add(result.Value!.Id);
        }

        return result;
    }

    Outcome Show<T>(Result<T> result, Func<T, string> show)
    {
        var outcome = Outcome.Of(result, show);
        return outcome with { Value = Strip(outcome.Value) };
    }
}

public sealed class Model(Run run)
{
    readonly Dictionary<int, (string Name, string Team, string Email)> people = [];
    readonly List<(int Who, DateOnly From, DateOnly To, string Kind, string Status)> leaves = [];
    readonly Dictionary<int, (string Kind, List<(int Who, bool Open)> History)> assets = [];

    public Outcome Expect(Step s) => s.Verb switch
    {
        0 => AddPerson(s),
        1 => RequestLeave(s),
        2 => Decide(Run.LeaveIndex(s, leaves.Count), LeaveStatus.Approved),
        3 => Decide(Run.LeaveIndex(s, leaves.Count), LeaveStatus.Declined),
        4 => AddAsset(s),
        5 => Assign(s),
        6 => Return(s),
        7 => Out(run.Day(s.Day)),
        8 => Outcome.Yes(string.Join(",", people.Keys.Select(k => "a" + k))),
        9 => History(s),
        10 => Run.LeaveIndex(s, leaves.Count) is var i && i < leaves.Count ? Outcome.Yes(LeaveText(leaves[i])) : Outcome.No(Fault.NotFound),
        _ => ChangeTeam(s),
    };

    public int OpenAssignments(int what) => assets.TryGetValue(what, out var asset) ? asset.History.Count(h => h.Open) : 0;

    Outcome AddPerson(Step s)
    {
        if (s.Bad)
        {
            return Outcome.No(Fault.Invalid);
        }

        if (!people.TryAdd(s.Who, ("Name " + s.Who, "team" + s.What % 2, "a" + s.Who + "@example.org")))
        {
            return Outcome.No(Fault.Conflict);
        }

        return Outcome.Yes(PersonText(s.Who));
    }

    Outcome ChangeTeam(Step s)
    {
        if (s.Bad)
        {
            return Outcome.No(Fault.Invalid);
        }

        if (!people.TryGetValue(s.Who, out var person))
        {
            return Outcome.No(Fault.NotFound);
        }

        people[s.Who] = person with { Team = "team" + s.What % 2 };
        return Outcome.Yes(PersonText(s.Who));
    }

    Outcome RequestLeave(Step s)
    {
        if (s.Bad)
        {
            return Outcome.No(Fault.Invalid);
        }

        if (!people.ContainsKey(s.Who))
        {
            return Outcome.No(Fault.NotFound);
        }

        leaves.Add((s.Who, run.Day(s.Day), run.Day(Run.To(s)), Run.Kind(s), LeaveStatus.Pending));
        return Outcome.Yes(LeaveText(leaves[^1]));
    }

    Outcome Decide(int index, string status)
    {
        if (index >= leaves.Count)
        {
            return Outcome.No(Fault.NotFound);
        }

        if (leaves[index].Status != LeaveStatus.Pending)
        {
            return Outcome.No(Fault.Conflict);
        }

        leaves[index] = leaves[index] with { Status = status };
        return Outcome.Yes(LeaveText(leaves[index]));
    }

    Outcome AddAsset(Step s)
    {
        if (s.Bad)
        {
            return Outcome.No(Fault.Invalid);
        }

        return assets.TryAdd(s.What, (s.Flag ? AssetKind.Laptop : AssetKind.Phone, [])) ? Outcome.Yes(AssetText(s.What)) : Outcome.No(Fault.Conflict);
    }

    Outcome Assign(Step s)
    {
        if (s.Bad)
        {
            return Outcome.No(Fault.Invalid);
        }

        if (assets.TryGetValue(s.What, out var asset) && asset.History.Any(h => h.Open))
        {
            return Outcome.No(Fault.Conflict);
        }

        if (!assets.ContainsKey(s.What) || !people.ContainsKey(s.Who))
        {
            return Outcome.No(Fault.NotFound);
        }

        asset.History.Add((s.Who, true));
        return Outcome.Yes(AssetText(s.What));
    }

    Outcome Return(Step s)
    {
        if (s.Bad)
        {
            return Outcome.No(Fault.Invalid);
        }

        if (!assets.TryGetValue(s.What, out var asset))
        {
            return Outcome.No(Fault.NotFound);
        }

        var open = asset.History.FindIndex(h => h.Open);
        if (open < 0)
        {
            return Outcome.No(Fault.Conflict);
        }

        asset.History[open] = asset.History[open] with { Open = false };
        return Outcome.Yes(AssetText(s.What));
    }

    Outcome History(Step s)
    {
        if (s.Bad)
        {
            return Outcome.No(Fault.Invalid);
        }

        return assets.TryGetValue(s.What, out var asset)
            ? Outcome.Yes("t" + s.What + "|" + string.Join(",", asset.History.Select(h => "a" + h.Who + (h.Open ? "*" : ""))))
            : Outcome.No(Fault.NotFound);
    }

    Outcome Out(DateOnly day)
    {
        var start = day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
        var end = start.AddDays(6);
        var away = leaves.Where(l => l.Status == LeaveStatus.Approved && l.From <= end && l.To >= start)
            .Select(l => "a" + l.Who + ":" + l.From + ":" + l.To).Order(StringComparer.Ordinal);
        return Outcome.Yes(start + "|" + string.Join(",", away));
    }

    string PersonText(int who) => "a" + who + "|" + people[who].Name + "|" + people[who].Team + "|" + people[who].Email;

    static string LeaveText((int Who, DateOnly From, DateOnly To, string Kind, string Status) l) =>
        "a" + l.Who + "|" + l.From + "|" + l.To + "|" + l.Kind + "|" + l.Status;

    string AssetText(int what)
    {
        var asset = assets[what];
        var holder = asset.History.FirstOrDefault(h => h.Open);
        return "t" + what + "|" + asset.Kind + "|" + (asset.History.Any(h => h.Open) ? "a" + holder.Who : "-");
    }
}
