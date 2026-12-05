using System.Collections.Immutable;
using CsCheck;
using Directory.Core;
using Platform.Core;

namespace Directory.Tests;

public sealed class CoreProperties
{
    static readonly Guid[] Nodes = [.. Enumerable.Range(1, 8).Select(i => new Guid(i, 0, 0, new byte[8]))];
    static readonly Gen<(int Member, int Group)[]> Graphs = Gen.Select(Gen.Int[0, 7], Gen.Int[0, 7]).Array[0, 24];
    static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    static ImmutableArray<Edge> EdgesOf((int Member, int Group)[] pairs) =>
        [.. pairs.Select(p => new Edge(Nodes[p.Member], Nodes[p.Group], "g" + p.Group))];

    static HashSet<Guid> FixedPoint(ImmutableArray<Edge> edges, Guid start)
    {
        var reached = new HashSet<Guid>();
        var grew = true;
        while (grew)
        {
            var next = edges.Where(e => e.Member == start || reached.Contains(e.Member)).Select(e => e.Group).ToList();
            grew = next.Count(reached.Add) > 0;
        }

        return reached;
    }

    [Fact]
    public void Membership_reaches_exactly_the_fixed_point_of_any_graph_even_with_cycles() =>
        Gen.Select(Graphs, Gen.Int[0, 7]).Sample((pairs, start) =>
        {
            var edges = EdgesOf(pairs);
            Assert.True(FixedPoint(edges, Nodes[start]).SetEquals(Membership.Reach(edges, Nodes[start])));
        });

    [Fact]
    public void Adding_only_what_the_cycle_check_allows_never_makes_a_group_reach_itself() =>
        Graphs.Sample(attempts =>
        {
            var edges = ImmutableArray<Edge>.Empty;
            foreach (var (member, group) in attempts)
            {
                var refused = Membership.Cycle(edges, Nodes[group], Nodes[member]) is not null;
                var wouldLoop = member == group || FixedPoint(edges, Nodes[group]).Contains(Nodes[member]);
                Assert.Equal(wouldLoop, refused);
                edges = refused ? edges : edges.Add(new Edge(Nodes[member], Nodes[group], "g" + group));
            }

            Assert.All(Nodes, n => Assert.DoesNotContain(n, Membership.Reach(edges, n)));
        });

    [Fact]
    public void Roles_come_from_every_reached_group_by_id() =>
        Gen.Select(Graphs, Gen.Int[0, 7], Gen.Select(Gen.Int[0, 7], Gen.OneOf("a.read", "b.admin", "c.x")).Array[0, 10]).Sample((pairs, start, grants) =>
        {
            var edges = EdgesOf(pairs);
            var reached = Membership.Reach(edges, Nodes[start]);
            var expected = grants.Where(g => FixedPoint(edges, Nodes[start]).Contains(Nodes[g.Item1])).Select(g => g.Item2).Distinct().Order(StringComparer.Ordinal);
            Assert.Equal(expected, Membership.Roles([.. grants.Select(g => new Grant(Nodes[g.Item1], g.Item2))], reached));
        });

    static readonly string[] Ous = ["", "a", "a/b", "a/b/c", "a/d", "e"];

    static readonly Gen<PolicySettings> Settings = Gen.Select(
        Gen.Int[6, 20].Nullable(),
        Gen.Int[0, 60].Nullable(),
        Gen.Bool.Nullable(),
        Gen.OneOf("https://x/1.png", "https://x/2.png").Null(),
        Gen.OneOf("*", "pingpong", "directory").Array[1, 2].Select(a => a.Distinct().ToImmutableArray()).Nullable(),
        (min, screen, usb, wall, apps) => new PolicySettings(min, screen, usb, wall, apps));

    static readonly Gen<Link[]> Links = Gen.Select(Gen.Int[0, Ous.Length - 1], Gen.Int[0, 3], Settings, Gen.Int[0, 5], Gen.Int[1, 1000])
        .Select((ou, policy, settings, minute, id) => new Link(new Guid(id, 0, 0, new byte[8]), Ous[ou], "p" + policy, settings, Start.AddMinutes(minute)))
        .Array[0, 10];

    static Sourced<T>? Walk<T>(string ou, Link[] links, Func<PolicySettings, T?> pick)
    {
        for (var at = ou; ; at = Paths.Parent(at))
        {
            var here = links.Where(l => l.Ou == at).OrderBy(l => l.LinkedAt).ThenBy(l => l.Id).FirstOrDefault(l => pick(l.Settings) is not null);
            if (here is not null || at.Length == 0)
            {
                return here is null ? null : new Sourced<T>(pick(here.Settings)!, here.Ou, here.Policy);
            }
        }
    }

    static string Text<T>(Sourced<T>? s) => s is null ? "-" : s.Value is ImmutableArray<string> a ? string.Join(",", a) + "@" + s.Ou + "/" + s.Policy : s.Value + "@" + s.Ou + "/" + s.Policy;

    [Fact]
    public void Effective_policy_is_what_a_walk_from_the_ou_to_the_root_finds_first() =>
        Gen.Select(Gen.Int[0, Ous.Length - 1], Links).Sample((at, links) =>
        {
            var ou = Ous[at];
            var merged = Policies.Merge(Names.UserKind, "alice", ou, links);
            Assert.Equal(Text(Walk(ou, links, s => s.MinPasswordLength)), Text(merged.MinPasswordLength));
            Assert.Equal(Text(Walk(ou, links, s => s.ScreenLockMinutes)), Text(merged.ScreenLockMinutes));
            Assert.Equal(Text(Walk(ou, links, s => s.UsbStorage)), Text(merged.UsbStorage));
            Assert.Equal(Text(Walk(ou, links, s => s.Wallpaper)), Text(merged.Wallpaper));
            Assert.Equal(Text(Walk(ou, links, s => s.Apps)), Text(merged.Apps));
        });

    [Fact]
    public void Desk_keeps_what_is_installed_and_allowed_by_both_the_computer_and_the_user() =>
        Gen.Select(Gen.Int[0, Ous.Length - 1], Gen.Int[0, Ous.Length - 1], Links).Sample((pcAt, userAt, links) =>
        {
            ImmutableArray<string> installed = ["pingpong", "directory", "office"];
            var pc = Policies.Merge(Names.ComputerKind, "PC-1", Ous[pcAt], links);
            var person = Policies.Merge(Names.UserKind, "alice", Ous[userAt], links);
            var desk = Desks.Funnel("PC-1", "alice", installed, pc, person);
            bool Allowed(Sourced<ImmutableArray<string>>? apps, string m) => apps is null || apps.Value.Contains("*") || apps.Value.Contains(m);
            Assert.Equal(installed.Where(m => Allowed(pc.Apps, m) && Allowed(person.Apps, m)).Order(StringComparer.Ordinal), desk.Usable);
            Assert.Equal(["installed", "computer", "user"], desk.Steps.Select(s => s.Stage));
            Assert.True(desk.Steps[2].Modules.All(desk.Steps[1].Modules.Contains) && desk.Steps[1].Modules.All(desk.Steps[0].Modules.Contains));
        });

    sealed class Model
    {
        readonly List<DateTimeOffset> failures = [];
        DateTimeOffset? lockedUntil;

        public bool Locked(DateTimeOffset now) => lockedUntil > now;

        public bool Try(bool ok, DateTimeOffset now)
        {
            if (Locked(now))
            {
                return false;
            }

            if (ok)
            {
                failures.Clear();
                lockedUntil = null;
                return true;
            }

            if (failures.Count == 0 || now - failures[0] >= TimeSpan.FromMinutes(15))
            {
                failures.Clear();
            }

            failures.Add(now);
            lockedUntil = failures.Count >= 5 ? now.AddMinutes(15) : lockedUntil;
            return false;
        }

        public int Failures => failures.Count;
    }

    public static readonly Gen<(bool Ok, int Seconds)[]> Attempts = Gen.Select(
        Gen.Frequency((4, Gen.Const(false)), (1, Gen.Const(true))),
        Gen.Frequency((6, Gen.Int[0, 120]), (2, Gen.Int[100, 600]), (1, Gen.Int[600, 1200]))).Array[1, 40];

    [Fact]
    public void Lockout_matches_a_list_of_failures_model_over_random_attempts() =>
        Attempts.Sample(steps =>
        {
            var model = new Model();
            var state = LockState.Clear;
            var now = Start;
            foreach (var (ok, seconds) in steps)
            {
                now = now.AddSeconds(seconds);
                var counted = !Lockout.IsLocked(state, now);
                var allowed = Lockout.Allows(new Credential(Guid.Empty, "a", true, new PasswordHash(1, [], []), state), ok, new Attempt(counted, state));
                state = Lockout.Next(state, ok, now);
                Assert.Equal(model.Try(ok, now), allowed);
                Assert.Equal(model.Locked(now), Lockout.IsLocked(state, now));
                Assert.Equal(model.Failures, state.Failures);
            }
        });

    [Fact]
    public void A_correct_password_does_not_get_past_a_lock_or_a_disabled_account()
    {
        var locked = new LockState(5, Start, Start.AddMinutes(15));
        var credential = new Credential(Guid.Empty, "a", true, new PasswordHash(1, [], []), locked);
        Assert.False(Lockout.Allows(credential, true, new Attempt(false, locked)));
        Assert.False(Lockout.Allows(credential with { Enabled = false }, true, new Attempt(true, LockState.Clear)));
        Assert.False(Lockout.Allows(null, true, new Attempt(true, LockState.Clear)));
        Assert.Equal(1, Lockout.Next(locked, false, Start.AddMinutes(16)).Failures);
    }

    static readonly Gen<string> Paths1 = Gen.OneOf("corp", "sales", "eu", "x-1").Array[0, 4].Select(s => string.Join("/", s));

    [Fact]
    public void Distinguished_names_follow_the_ou_path() =>
        Paths1.Sample(path =>
        {
            var segments = Paths.Segments(path);
            var expected = string.Join(",", segments.Reverse().Select(s => "OU=" + s).Append(Names.Domain));
            Assert.Equal(expected, Dn.OfOu(path));
            Assert.Equal("CN=bob," + expected, Dn.Of("bob", path));
            Assert.Equal(segments.Length + 1, Paths.Chain(path).Length);
            Assert.All(Paths.Chain(path), p => Assert.True(Paths.Within(path, p)));
        });

    [Fact]
    public void Ldif_writes_every_entry_and_encodes_what_is_not_safe()
    {
        var snapshot = new Snapshot(
            [new OrgUnit(Guid.Empty, "corp", "corp", "", Dn.OfOu("corp"), "", Start)],
            [new User(Guid.Empty, "zoe", "Zoë Ångström", null, "corp", Dn.Of("zoe", "corp"), true, null, Start)],
            [], [], []);
        var ldif = Ldif.Write(Entries.Of(snapshot));
        Assert.Contains("dn: DC=plat,DC=local", ldif, StringComparison.Ordinal);
        Assert.Contains("dn: OU=corp,DC=plat,DC=local", ldif, StringComparison.Ordinal);
        Assert.Contains("displayName:: " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("Zoë Ångström")), ldif, StringComparison.Ordinal);
        Assert.Contains("sAMAccountName: zoe", ldif, StringComparison.Ordinal);
    }

    [Fact]
    public void Rules_return_errors_for_bad_input_and_none_for_good()
    {
        Assert.Null(Rules.Account("alice.b-2"));
        Assert.NotNull(Rules.Account("Has Space"));
        Assert.NotNull(Rules.Apps(["*", "pingpong"]));
        Assert.Null(Rules.Apps(["pingpong", "directory"]));
        Assert.NotNull(Rules.Wallpaper("http://plain.example/x.png"));
        Assert.Equal(Fault.Forbidden, Rules.Admin(new Caller("bob", [], false))!.Fault);
        Assert.Null(Rules.Admin(new Caller("bob", [Names.Admin], false)));
    }

    static readonly Gen<string> Short = Gen.Char["abA"].Array[0, 3].Select(c => new string(c));

    [Fact]
    public void Ldap_substring_matching_agrees_with_a_regular_expression() =>
        Gen.Select(Gen.Char["abA"].Array[0, 8].Select(c => new string(c)), Short.Null(), Short.Array[0, 2], Short.Null()).Sample((value, initial, middle, final) =>
        {
            var pattern = "^" + System.Text.RegularExpressions.Regex.Escape(initial ?? "") + string.Concat(middle.Select(m => ".*" + System.Text.RegularExpressions.Regex.Escape(m))) + ".*" + System.Text.RegularExpressions.Regex.Escape(final ?? "") + "$";
            var expected = System.Text.RegularExpressions.Regex.IsMatch(value, pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Singleline);
            Assert.Equal(expected, new SubstringFilter("cn", initial, [.. middle], final).Fits(value));
        });

    [Fact]
    public void Ldap_scopes_partition_a_subtree_into_the_base_its_children_and_deeper() =>
        Paths1.Sample(path =>
        {
            var entries = Paths.Chain("corp/sales/eu/x").Select(p => new Entry(Dn.OfOu(p), [new Attr("objectClass", ["top"])])).ToImmutableArray();
            var baseDn = Dn.OfOu(path);
            var sub = entries.Where(e => LdapQuery.InScope(e.Dn, baseDn, Scope.Sub)).ToList();
            Assert.All(entries.Where(e => LdapQuery.InScope(e.Dn, baseDn, Scope.Base)), e => Assert.Contains(e, sub));
            Assert.All(entries.Where(e => LdapQuery.InScope(e.Dn, baseDn, Scope.One)), e => Assert.Contains(e, sub));
            Assert.All(sub, e => Assert.True(e.Dn == baseDn || e.Dn.EndsWith("," + baseDn, StringComparison.Ordinal)));
        });
}
