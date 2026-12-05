using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Office.Core;
using Office.Mcp;
using Office.Postgres;
using Platform.Cli;
using Platform.Core;

namespace Office.Cli;

public sealed class OfficeCli : ICliModule
{
    public static void Bind(CliServices services) =>
        services.Add<IOffice>(s => s.Settings.IsLocal
            ? new OfficeOps(new OfficeStore(s.Source(Staff.Module)), s.Get<IClock>(), s.Get<IIds>(), s.Get<IChanges>())
            : new OfficeHttp(s.Get<PlatHttp>()));

    public static void Tools(IMcpServerBuilder mcp, CliServices cli)
    {
        mcp.Services.AddSingleton(cli.Get<IOffice>());
        mcp.WithTools<OfficeTools>().WithResources<OfficeSurfaces>();
    }
}

public sealed class OfficeHttp(PlatHttp http) : IOffice
{
    const string Root = "/api/office/";
    const string People = Root + "people/";
    const string Leave = Root + "leave/";
    const string Assets = Root + "assets/";

    public Task<Result<Person>> AddPerson(Caller caller, NewPerson person, CancellationToken ct) =>
        http.Post(People, person, OfficeJson.Default.NewPerson, OfficeJson.Default.Person, ct);

    public Task<Result<Person>> ChangePerson(Caller caller, string account, PersonChange change, CancellationToken ct) =>
        http.Put(People + PlatHttp.Segment(account), change, OfficeJson.Default.PersonChange, OfficeJson.Default.Person, ct);

    public Task<Result<Person>> Person(Caller caller, string account, CancellationToken ct) =>
        http.Get(People + PlatHttp.Segment(account), OfficeJson.Default.Person, ct);

    Task<Result<Core.People>> IOffice.People(Caller caller, string? team, CancellationToken ct) =>
        http.Get(People + Query(("team", team)), OfficeJson.Default.People, ct);

    public Task<Result<Leave>> RequestLeave(Caller caller, NewLeave leave, CancellationToken ct) =>
        http.Post(Leave, leave, OfficeJson.Default.NewLeave, OfficeJson.Default.Leave, ct);

    public Task<Result<Leave>> Approve(Caller caller, Guid id, CancellationToken ct) =>
        http.Post(Leave + id + "/approve", OfficeJson.Default.Leave, ct);

    public Task<Result<Leave>> Decline(Caller caller, Guid id, CancellationToken ct) =>
        http.Post(Leave + id + "/decline", OfficeJson.Default.Leave, ct);

    Task<Result<Leave>> IOffice.Leave(Caller caller, Guid id, CancellationToken ct) =>
        http.Get(Leave + id, OfficeJson.Default.Leave, ct);

    public Task<Result<Leaves>> Leaves(Caller caller, string? account, string? status, CancellationToken ct) =>
        http.Get(Leave + Query(("account", account), ("status", status)), OfficeJson.Default.Leaves, ct);

    public Task<Result<OutThisWeek>> OutThisWeek(Caller caller, DateOnly? week, CancellationToken ct) =>
        http.Get(Root + "out-this-week" + Query(("week", week?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))), OfficeJson.Default.OutThisWeek, ct);

    public Task<Result<Asset>> AddAsset(Caller caller, NewAsset asset, CancellationToken ct) =>
        http.Post(Assets, asset, OfficeJson.Default.NewAsset, OfficeJson.Default.Asset, ct);

    public Task<Result<Asset>> Asset(Caller caller, string tag, CancellationToken ct) =>
        http.Get(Assets + PlatHttp.Segment(tag), OfficeJson.Default.Asset, ct);

    Task<Result<Core.Assets>> IOffice.Assets(Caller caller, CancellationToken ct) =>
        http.Get(Assets, OfficeJson.Default.Assets, ct);

    public Task<Result<Asset>> Assign(Caller caller, string tag, string account, CancellationToken ct) =>
        http.Post(Assets + PlatHttp.Segment(tag) + "/assign" + Query(("account", account)), OfficeJson.Default.Asset, ct);

    public Task<Result<Asset>> Return(Caller caller, string tag, CancellationToken ct) =>
        http.Post(Assets + PlatHttp.Segment(tag) + "/return", OfficeJson.Default.Asset, ct);

    public Task<Result<AssetHistory>> History(Caller caller, string tag, CancellationToken ct) =>
        http.Get(Assets + PlatHttp.Segment(tag) + "/history", OfficeJson.Default.AssetHistory, ct);

    static string Query(params (string Name, string? Value)[] pairs)
    {
        var given = pairs.Where(p => p.Value is not null).Select(p => p.Name + "=" + Uri.EscapeDataString(p.Value!)).ToList();
        return given.Count == 0 ? "" : "?" + string.Join("&", given);
    }
}
