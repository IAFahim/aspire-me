using System.Globalization;
using ConsoleAppFramework;
using Office.Core;
using Platform.Cli;
using Platform.Core;

namespace Office.Cli;

/// <summary>People in the office: plat office people ...</summary>
[RegisterCommands("office people")]
public sealed class OfficePeopleCommands(IOffice ops, ICallerSource caller)
{
    /// <summary>List people, oldest first.</summary>
    /// <param name="team">-t, Only this team.</param>
    /// <param name="json">Print JSON instead of a table.</param>
    public async Task<int> List(string? team = null, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.People(caller.Current, team, cancellationToken), json, OfficeJson.Default.People,
            p => Output.Table(["account", "name", "team", "email"], p.Items.Select(x => (IReadOnlyList<string?>)[x.Account, x.DisplayName, x.Team, x.Email]), "No people yet."));

    /// <summary>Show one person. Exits 2 if there is no such account.</summary>
    /// <param name="account">Account name.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Get([Argument] string account, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Person(caller.Current, account, cancellationToken), json, OfficeJson.Default.Person, Show.Person);

    /// <summary>Add a person. Needs office.admin. The account name never changes.</summary>
    /// <param name="account">Account name: letters, digits, '-', '_' or '.'.</param>
    /// <param name="name">-n, Display name.</param>
    /// <param name="team">-t, Team.</param>
    /// <param name="email">-e, Email address.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Add([Argument] string account, string name, string team, string email, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.AddPerson(caller.Current, new NewPerson(account, name, team, email), cancellationToken), json, OfficeJson.Default.Person, Show.Person);

    /// <summary>Change a person's name, team or email. Needs office.admin.</summary>
    /// <param name="account">Account name.</param>
    /// <param name="name">-n, New display name.</param>
    /// <param name="team">-t, New team.</param>
    /// <param name="email">-e, New email address.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Change([Argument] string account, string? name = null, string? team = null, string? email = null, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.ChangePerson(caller.Current, account, new PersonChange(name, team, email), cancellationToken), json, OfficeJson.Default.Person, Show.Person);
}

/// <summary>Leave: plat office leave ...</summary>
[RegisterCommands("office leave")]
public sealed class OfficeLeaveCommands(IOffice ops, ICallerSource caller)
{
    /// <summary>Request leave from one day to another, both included.</summary>
    /// <param name="account">Account name of the person going on leave.</param>
    /// <param name="from">First day, yyyy-mm-dd.</param>
    /// <param name="to">Last day, yyyy-mm-dd.</param>
    /// <param name="kind">-k, holiday, sick or other.</param>
    /// <param name="note">Optional note, at most 200 characters.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Request([Argument] string account, DateOnly from, DateOnly to, string kind = LeaveKind.Holiday, string? note = null, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.RequestLeave(caller.Current, new NewLeave(account, from, to, kind, note), cancellationToken), json, OfficeJson.Default.Leave, Show.Leave);

    /// <summary>List leave requests, oldest first.</summary>
    /// <param name="account">-a, Only this person.</param>
    /// <param name="status">-s, Only pending, approved or declined.</param>
    /// <param name="json">Print JSON instead of a table.</param>
    public async Task<int> List(string? account = null, string? status = null, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Leaves(caller.Current, account, status, cancellationToken), json, OfficeJson.Default.Leaves,
            l => Output.Table(["id", "account", "from", "to", "kind", "status"], l.Items.Select(Show.LeaveRow), "No leave requests."));

    /// <summary>Show one leave request. Exits 2 if there is none with that id.</summary>
    /// <param name="id">Leave request id.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Get([Argument] Guid id, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Leave(caller.Current, id, cancellationToken), json, OfficeJson.Default.Leave, Show.Leave);

    /// <summary>Approve a pending request. Needs office.approver. A decision is final: a second one exits 3.</summary>
    /// <param name="id">Leave request id.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Approve([Argument] Guid id, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Approve(caller.Current, id, cancellationToken), json, OfficeJson.Default.Leave, Show.Leave);

    /// <summary>Decline a pending request. Needs office.approver. A decision is final: a second one exits 3.</summary>
    /// <param name="id">Leave request id.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Decline([Argument] Guid id, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Decline(caller.Current, id, cancellationToken), json, OfficeJson.Default.Leave, Show.Leave);

    /// <summary>Who is on approved leave in a week, Monday to Sunday.</summary>
    /// <param name="week">-w, Any day in the week, yyyy-mm-dd. Default: today.</param>
    /// <param name="json">Print JSON instead of a table.</param>
    public async Task<int> Out(DateOnly? week = null, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.OutThisWeek(caller.Current, week, cancellationToken), json, OfficeJson.Default.OutThisWeek, Show.Week);
}

/// <summary>Laptops and phones: plat office assets ...</summary>
[RegisterCommands("office assets")]
public sealed class OfficeAssetCommands(IOffice ops, ICallerSource caller)
{
    /// <summary>List assets and who holds each, oldest first.</summary>
    /// <param name="json">Print JSON instead of a table.</param>
    public async Task<int> List(bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Assets(caller.Current, cancellationToken), json, OfficeJson.Default.Assets,
            a => Output.Table(["tag", "kind", "holder", "since"], a.Items.Select(x => (IReadOnlyList<string?>)[x.Tag, x.Kind, x.Holder ?? "-", Output.When(x.Since)]), "No assets yet."));

    /// <summary>Show one asset. Exits 2 if there is no such tag.</summary>
    /// <param name="tag">Asset tag.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Get([Argument] string tag, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Asset(caller.Current, tag, cancellationToken), json, OfficeJson.Default.Asset, Show.Asset);

    /// <summary>Add a laptop or phone. Needs office.admin.</summary>
    /// <param name="tag">Asset tag: letters, digits, '-', '_' or '.'.</param>
    /// <param name="kind">-k, laptop or phone.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Add([Argument] string tag, string kind = AssetKind.Laptop, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.AddAsset(caller.Current, new NewAsset(tag, kind), cancellationToken), json, OfficeJson.Default.Asset, Show.Asset);

    /// <summary>Give an asset to a person. Needs office.admin. Exits 3 if it is already assigned.</summary>
    /// <param name="tag">Asset tag.</param>
    /// <param name="account">Account name of the new holder.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Assign([Argument] string tag, [Argument] string account, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Assign(caller.Current, tag, account, cancellationToken), json, OfficeJson.Default.Asset, Show.Asset);

    /// <summary>Take an asset back. Needs office.admin. Exits 3 if no one holds it.</summary>
    /// <param name="tag">Asset tag.</param>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Return([Argument] string tag, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.Return(caller.Current, tag, cancellationToken), json, OfficeJson.Default.Asset, Show.Asset);

    /// <summary>Show every assignment of one asset, oldest first.</summary>
    /// <param name="tag">Asset tag.</param>
    /// <param name="json">Print JSON instead of a table.</param>
    public async Task<int> History([Argument] string tag, bool json = false, CancellationToken cancellationToken = default) =>
        Output.Show(await ops.History(caller.Current, tag, cancellationToken), json, OfficeJson.Default.AssetHistory,
            h => Output.Table(["account", "assigned", "returned"], h.Assignments.Select(s => (IReadOnlyList<string?>)[s.Account, Output.When(s.AssignedAt), Output.When(s.ReturnedAt)]), "Never assigned."));
}

static class Show
{
    public static void Person(Person p) =>
        Output.Fields(("account", p.Account), ("name", p.DisplayName), ("team", p.Team), ("email", p.Email), ("added", Output.When(p.CreatedAt)));

    public static void Leave(Leave l) =>
        Output.Fields(("id", l.Id.ToString()), ("account", l.Account), ("days", Day(l.From) + " to " + Day(l.To)), ("kind", l.Kind), ("note", l.Note),
            ("status", l.Status), ("decided by", l.DecidedBy), ("decided", Output.When(l.DecidedAt)));

    public static IReadOnlyList<string?> LeaveRow(Leave l) => [l.Id.ToString(), l.Account, Day(l.From), Day(l.To), l.Kind, l.Status];

    public static void Asset(Asset a) =>
        Output.Fields(("tag", a.Tag), ("kind", a.Kind), ("holder", a.Holder ?? "-"), ("since", Output.When(a.Since)), ("added", Output.When(a.CreatedAt)));

    public static void Week(OutThisWeek w)
    {
        Console.WriteLine("week of " + Day(w.Week) + " to " + Day(w.Until));
        Output.Table(["", "account", "name", "from", "to", "kind"], w.People.Select(a => (IReadOnlyList<string?>)[a.Initials, a.Account, a.DisplayName, Day(a.From), Day(a.To), a.Kind]), "No one is out.");
    }

    static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
