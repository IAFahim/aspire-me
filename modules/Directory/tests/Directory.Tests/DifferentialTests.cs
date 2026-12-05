using System.Collections.Immutable;
using Regex = System.Text.RegularExpressions.Regex;
using RegexOptions = System.Text.RegularExpressions.RegexOptions;
using CsCheck;
using Directory.Core;
using Platform.Core;

namespace Directory.Tests;

public sealed record Step(int Kind, int A, int B, int C, bool Flag);

[Collection(OneHost.Name)]
public sealed class DifferentialTests(DirectoryHost host)
{
    const string Password = "Correct-horse-1";
    static readonly string[] Ous = ["", "sales", "sales/eu", "it"];
    static readonly string[] Accounts = ["ann", "bob", "Bad Name", "cy"];
    static readonly string[] Groups = ["sales", "staff", "all", "Bad Group"];
    static readonly string[] Computers = ["pc1", "pc2", "bad pc", "pc3"];
    static readonly string[] Policies = ["base", "tight", "open", "Bad Policy"];
    static readonly string[] Roles = ["pingpong.admin", "directory.admin", "bad role", "office.viewer"];

    static readonly PolicySettings[] Settings =
    [
        new(MinPasswordLength: 12, Apps: ["pingpong"]),
        new(ScreenLockMinutes: 5, UsbStorage: false, Wallpaper: "https://example.com/w.png"),
        new(Apps: ["*"], MinPasswordLength: 4),
        new(MinPasswordLength: 0, Wallpaper: "ftp://nope"),
    ];

    static readonly Gen<Step[]> Scripts = Gen.Select(Gen.Int[0, 20], Gen.Int[0, 3], Gen.Int[0, 3], Gen.Int[0, 3], Gen.Bool)
        .Select((kind, a, b, c, flag) => new Step(kind, a, b, c, flag)).Array[8, 30];

    static readonly Step[] Company =
    [
        new(0, 1, 0, 0, true), new(0, 2, 0, 0, false), new(0, 3, 0, 0, false),
        new(2, 0, 1, 1, true), new(2, 1, 0, 2, true), new(2, 3, 0, 3, true),
        new(3, 0, 1, 0, false), new(3, 1, 0, 0, false), new(3, 2, 0, 0, false),
        new(8, 0, 0, 0, false), new(8, 1, 1, 0, false),
        new(15, 0, 1, 0, false), new(15, 1, 3, 0, true),
    ];

    sealed class Side(IDirectory directory, string prefix)
    {
        readonly Dictionary<string, string> secrets = [];

        static Caller Me => Caller.Operator;

        public string Prefix => prefix;

        string Ou(int i) => Ous[i].Length == 0 ? prefix : prefix + "/" + Ous[i];

        string Name(string[] pool, int i) => prefix + "-" + pool[i];

        string Account(int i) => Accounts[i].Contains(' ', StringComparison.Ordinal) ? Accounts[i] : prefix + Accounts[i];

        string Computer(int i) => Computers[i].Contains(' ', StringComparison.Ordinal) ? Computers[i] : prefix[..8] + Computers[i];

        public async Task<string> Setup(CancellationToken ct)
        {
            var root = Show.Of(await directory.CreateOu(Me, new NewOu(prefix), ct), Text);
            var rest = new List<string>();
            foreach (var step in Company)
            {
                rest.Add(await Run(step, ct));
            }

            return root + "\n" + string.Join("\n", rest);
        }

        public async Task<string> Run(Step s, CancellationToken ct) => s.Kind switch
        {
            0 => Show.Of(await directory.CreateOu(Me, new NewOu(Ou(s.A), s.Flag ? "desc" : null), ct), Text),
            1 => Show.Of(await directory.RemoveOu(Me, Ou(s.A), ct), Done),
            2 => Show.Of(await directory.CreateUser(Me, new NewUser(Account(s.A), "User " + s.A, s.Flag ? Password : "short", s.B == 0 ? null : "u@example.com", Ou(s.C)), ct), Text),
            3 => Show.Of(await directory.CreateGroup(Me, new NewGroup(Name(Groups, s.A), Ou(s.B)), ct), Text),
            4 => Show.Of(await directory.AddMember(Me, Name(Groups, s.A), Member(s), ct), Done),
            5 => Show.Of(await directory.RemoveMember(Me, Name(Groups, s.A), Member(s), ct), Done),
            6 => Show.Of(await directory.GrantRole(Me, Name(Groups, s.A), Roles[s.B], ct), Done),
            7 => Show.Of(await directory.RevokeRole(Me, Name(Groups, s.A), Roles[s.B], ct), Done),
            8 => Show.Of(await directory.PutPolicy(Me, Name(Policies, s.A), Settings[s.B], ct), Text),
            9 => Show.Of(await directory.Link(Me, Name(Policies, s.A), Ou(s.B), ct), Done),
            10 => Show.Of(await directory.Unlink(Me, Name(Policies, s.A), Ou(s.B), ct), Done),
            11 => Show.Of(await directory.User(Me, Account(s.A), ct), Text),
            12 => Show.Of(await directory.Group(Me, Name(Groups, s.A), ct), Text),
            13 => Show.Of(await directory.EffectiveFor(Me, s.Flag ? Names.UserKind : Names.ComputerKind, s.Flag ? Account(s.A) : Computer(s.A), ct), Text),
            14 => Show.Of(await directory.SetEnabled(Me, Account(s.A), s.Flag, ct), Text),
            15 => await Join(s, ct),
            16 => Show.Of(await directory.Desk(Me, Computer(s.A), Account(s.B), ct), Text),
            17 => Show.Of(await directory.Computer(Me, Computer(s.A), ct), Text),
            18 => Show.Of(await directory.Users(Me, Ou(s.A), ct), l => string.Join(" ", l.Items.Select(Text))),
            19 => await Logon(s, ct),
            _ => Show.Of(await directory.Unlock(Me, Account(s.A), ct), Text),
        };

        NewMember Member(Step s) => s.Flag ? new NewMember(Names.UserKind, Account(s.B)) : new NewMember(Names.GroupKind, Name(Groups, s.B));

        async Task<string> Join(Step s, CancellationToken ct)
        {
            var joined = await directory.Join(Me, new NewComputer(Computer(s.A), s.Flag ? "Ubuntu 24.04" : null, Ou(s.B)), ct);
            if (joined.Ok)
            {
                secrets[joined.Value!.Computer.Name] = joined.Value.Secret;
            }

            return Show.Of(joined, j => Text(j.Computer) + " secret:" + (j.Secret.Length >= 32));
        }

        async Task<string> Logon(Step s, CancellationToken ct)
        {
            var computer = Computer(s.A);
            var secret = s.C == 0 ? "wrong" : secrets.GetValueOrDefault(Names.Computer(computer), "none");
            var logon = await directory.Logon(Me, new LogonRequest(computer, secret, Account(s.B), s.Flag ? Password : "nope-nope-1"), ct);
            return Show.Of(logon, l => string.Join("|", l.Computer, l.Account, l.Dn, List(l.Groups), List(l.Roles), List(l.Apps), Text(l.ComputerPolicy), Text(l.UserPolicy)));
        }
    }

    static string Done(Done _) => "done";

    static string List(IEnumerable<string> values) => string.Join(",", values);

    static string Text(OrgUnit o) => string.Join("|", o.Path, o.Name, o.Parent, o.Dn, o.Description);

    static string Text(User u) => string.Join("|", u.Account, u.DisplayName, u.Mail, u.Ou, u.Dn, u.Enabled, u.LockedUntil is null);

    static string Text(UserDetail d) => string.Join("|", Text(d.User), List(d.MemberOf), List(d.Groups), List(d.Roles));

    static string Text(Group g) => string.Join("|", g.Name, g.Ou, g.Dn, g.Description);

    static string Text(GroupDetail d) => string.Join("|", Text(d.Group), List(d.Members.Select(m => m.Kind + ":" + m.Name + ":" + m.Dn)), List(d.Roles));

    static string Text(Computer c) => string.Join("|", c.Name, c.Os, c.Ou, c.Dn, c.LastUser, c.LastLogon is null);

    static string Text(PolicySettings s) => string.Join("|", s.MinPasswordLength, s.ScreenLockMinutes, s.UsbStorage, s.Wallpaper, s.Apps is { } a ? List(a) : "-");

    static string Text(Policy p) => string.Join("|", p.Name, Text(p.Settings), List(p.Links));

    static string Text<T>(Sourced<T>? s) => s is null ? "-" : (s.Value is ImmutableArray<string> a ? List(a) : s.Value?.ToString()) + "@" + s.Ou + "/" + s.Policy;

    static string Text(Effective e) => string.Join("|", e.Kind, e.Name, e.Ou, Text(e.MinPasswordLength), Text(e.ScreenLockMinutes), Text(e.UsbStorage), Text(e.Wallpaper), Text(e.Apps));

    static string Text(Desk d) => string.Join("|", d.Computer, d.User, List(d.Steps.Select(s => s.Stage + ":" + List(s.Allowed) + ":" + s.Shown + ":" + s.Source)), List(d.Usable));

    static string Neutral(string text, string prefix) => Regex.Replace(text, Regex.Escape(prefix), "P", RegexOptions.IgnoreCase);

    [Fact]
    public async Task Random_scripts_give_the_same_answers_in_process_and_over_http()
    {
        Assert.SkipWhen(Env.Missing, Env.Why);
        await Env.Migrate();
        var local = Env.Ops(Env.Store());
        var oks = 0;
        var refusals = 0;
        var remote = host.Remote();
        await Scripts.SampleAsync(async script =>
        {
            var left = new Side(local, Env.Prefix("l"));
            var right = new Side(remote, Env.Prefix("r"));
            Assert.Equal(Neutral(await left.Setup(Env.Ct), left.Prefix), Neutral(await right.Setup(Env.Ct), right.Prefix));
            foreach (var (step, index) in script.Select((s, i) => (s, i)))
            {
                var expected = Neutral(await left.Run(step, Env.Ct), left.Prefix);
                var actual = Neutral(await right.Run(step, Env.Ct), right.Prefix);
                Assert.True(expected == actual, $"step {index} {step}:\n in process: {expected}\n over http:  {actual}");
                Interlocked.Increment(ref expected.StartsWith("ok ", StringComparison.Ordinal) ? ref oks : ref refusals);
            }
        }, iter: 15, threads: 1);
        Assert.True(oks > 20 && refusals > 20, $"{oks} answers and {refusals} refusals");
    }

}
