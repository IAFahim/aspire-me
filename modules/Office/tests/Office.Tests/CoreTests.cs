using System.Collections.Immutable;
using CsCheck;
using Office.Core;
using Platform.Core;

namespace Office.Tests;

public sealed class CoreTests
{
    const int Origin = 700_000;

    static readonly Gen<(int[] From, int[] To, int Week)> Intervals =
        Gen.Select(Gen.Select(Gen.Int[0, 300], Gen.Int[0, 100]).Array[0, 70], Gen.Int[-20, 320], (pairs, week) =>
            (pairs.Select(p => Origin + p.Item1).ToArray(), pairs.Select(p => Origin + p.Item1 + p.Item2).ToArray(), Origin + week));

    [Fact]
    public void The_scalar_scan_finds_exactly_the_intervals_that_touch_the_week() =>
        Intervals.Sample(t =>
        {
            var hits = new int[t.From.Length];
            var count = Overlap.Scalar(t.From, t.To, t.Week, hits);
            Assert.Equal(BruteForce(t.From, t.To, t.Week), hits[..count]);
        }, iter: 5000);

    [Fact]
    public void The_vector_scan_agrees_with_the_scalar_scan() =>
        Intervals.Sample(t =>
        {
            var scalar = new int[t.From.Length];
            var vector = new int[t.From.Length];
            var count = Overlap.Scalar(t.From, t.To, t.Week, scalar);
            Assert.Equal(count, Overlap.Vectorized(t.From, t.To, t.Week, vector));
            Assert.Equal(scalar[..count], vector[..count]);
        }, iter: 5000);

    [Fact]
    public void Out_this_week_equals_a_brute_force_overlap_of_days() =>
        Gen.Select(Gen.Select(Gen.Int[0, 120], Gen.Int[0, 12]).Array[0, 40], Gen.Int[0, 130], (leaves, day) => (leaves, day)).Sample(t =>
        {
            var origin = new DateOnly(2027, 1, 1);
            var away = t.leaves.Select((l, i) => new Away("p" + i, "P " + i, "P", origin.AddDays(l.Item1), origin.AddDays(l.Item1 + l.Item2), LeaveKind.Holiday)).ToImmutableArray();
            var day = origin.AddDays(t.day);
            var week = Week.Out(Week.Start(day), away);
            var days = Enumerable.Range(0, 7).Select(d => week.Week.AddDays(d)).ToList();
            var expected = away.Where(a => days.Any(d => a.From <= d && d <= a.To)).Select(a => a.Account).Order(StringComparer.Ordinal);
            Assert.Equal(expected, week.People.Select(a => a.Account).Order(StringComparer.Ordinal));
            Assert.Equal(DayOfWeek.Monday, week.Week.DayOfWeek);
            Assert.InRange(day.DayNumber - week.Week.DayNumber, 0, 6);
            Assert.Equal(week.Week.AddDays(6), week.Until);
        }, iter: 2000);

    [Theory]
    [InlineData("Ada Lovelace", "AL")]
    [InlineData("grace", "G")]
    [InlineData("  Alan  Mathison   Turing ", "AT")]
    [InlineData("", "")]
    public void Initials_are_the_first_letters_of_the_first_and_last_words(string name, string initials) =>
        Assert.Equal(initials, PersonFile.Initials(name));

    [Theory]
    [InlineData("ann@example.org", true)]
    [InlineData("a.b-c@mail.example.co", true)]
    [InlineData("ann@example", false)]
    [InlineData("ann@@example.org", false)]
    [InlineData("@example.org", false)]
    [InlineData("ann@.org", false)]
    [InlineData("ann@example.org.", false)]
    [InlineData("an n@example.org", false)]
    [InlineData("", false)]
    public void An_email_address_has_one_at_and_a_dotted_domain(string email, bool valid) =>
        Assert.Equal(valid, Mail.IsAddress(email));

    [Fact]
    public void Rules_collect_every_error_and_name_each_field()
    {
        var errors = Rules.AddPerson(new Caller("ann", [], false), new NewPerson("bad name", " ", new string('t', 65), "nope"));
        Assert.Equal(["", "account", "displayName", "team", "email"], errors.Select(e => e.Field));
        Assert.Equal(Fault.Forbidden, errors.Max(e => e.Fault));
    }

    [Fact]
    public void Leave_runs_forward_and_at_most_a_year()
    {
        var day = new DateOnly(2027, 5, 3);
        Assert.Empty(Rules.RequestLeave(Caller.Operator, new NewLeave("ann", day, day, LeaveKind.Sick, null)));
        Assert.Equal("before_from", Assert.Single(Rules.RequestLeave(Caller.Operator, new NewLeave("ann", day, day.AddDays(-1), LeaveKind.Sick, null))).Code);
        Assert.Equal("too_long", Assert.Single(Rules.RequestLeave(Caller.Operator, new NewLeave("ann", day, day.AddDays(366), LeaveKind.Sick, null))).Code);
        Assert.Empty(Rules.RequestLeave(Caller.Operator, new NewLeave("ann", day, day.AddDays(365), LeaveKind.Sick, null)));
    }

    [Fact]
    public void A_caller_requests_leave_for_themselves_unless_they_administer_the_office()
    {
        var day = new DateOnly(2027, 5, 3);
        var leave = new NewLeave("bob", day, day, LeaveKind.Other, null);
        Assert.Empty(Rules.RequestLeave(new Caller("bob", [], false), leave));
        Assert.Equal(Fault.Forbidden, Assert.Single(Rules.RequestLeave(new Caller("ann", [Staff.Approver], false), leave)).Fault);
        Assert.Empty(Rules.RequestLeave(new Caller("ann", [Staff.Admin], false), leave));
    }

    [Fact]
    public void Times_are_kept_to_the_microsecond_postgres_stores()
    {
        var now = new DateTimeOffset(2027, 1, 2, 3, 4, 5, TimeSpan.Zero).AddTicks(1234567);
        Assert.Equal(now.AddTicks(-7), Stamp.Of(now));
        Assert.Equal(TimeSpan.Zero, Stamp.Of(now.ToOffset(TimeSpan.FromHours(2))).Offset);
    }

    static int[] BruteForce(int[] from, int[] to, int week) =>
        [.. Enumerable.Range(0, from.Length).Where(i => Enumerable.Range(week, 7).Any(d => from[i] <= d && d <= to[i]))];
}
