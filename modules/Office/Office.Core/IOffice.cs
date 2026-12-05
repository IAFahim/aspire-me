using System;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Platform.Core;

namespace Office.Core;

public interface IOffice
{
    Task<Result<Person>> AddPerson(Caller caller, NewPerson person, CancellationToken ct);

    Task<Result<Person>> ChangePerson(Caller caller, string account, PersonChange change, CancellationToken ct);

    Task<Result<Person>> Person(Caller caller, string account, CancellationToken ct);

    Task<Result<People>> People(Caller caller, string? team, CancellationToken ct);

    Task<Result<Leave>> RequestLeave(Caller caller, NewLeave leave, CancellationToken ct);

    Task<Result<Leave>> Approve(Caller caller, Guid id, CancellationToken ct);

    Task<Result<Leave>> Decline(Caller caller, Guid id, CancellationToken ct);

    Task<Result<Leave>> Leave(Caller caller, Guid id, CancellationToken ct);

    Task<Result<Leaves>> Leaves(Caller caller, string? account, string? status, CancellationToken ct);

    Task<Result<OutThisWeek>> OutThisWeek(Caller caller, DateOnly? week, CancellationToken ct);

    Task<Result<Asset>> AddAsset(Caller caller, NewAsset asset, CancellationToken ct);

    Task<Result<Asset>> Asset(Caller caller, string tag, CancellationToken ct);

    Task<Result<Assets>> Assets(Caller caller, CancellationToken ct);

    Task<Result<Asset>> Assign(Caller caller, string tag, string account, CancellationToken ct);

    Task<Result<Asset>> Return(Caller caller, string tag, CancellationToken ct);

    Task<Result<AssetHistory>> History(Caller caller, string tag, CancellationToken ct);
}

public interface IOfficeStore
{
    Task<bool> AddPerson(Person person, CancellationToken ct);

    Task<Person?> FindPerson(string account, CancellationToken ct);

    Task SavePerson(Person person, CancellationToken ct);

    Task<ImmutableArray<Person>> People(string? team, CancellationToken ct);

    Task AddLeave(Leave leave, CancellationToken ct);

    Task<Leave?> FindLeave(Guid id, CancellationToken ct);

    Task<bool> DecideLeave(Leave decided, CancellationToken ct);

    Task<ImmutableArray<Leave>> Leaves(string? account, string? status, CancellationToken ct);

    Task<ImmutableArray<Away>> Away(DateOnly first, DateOnly last, CancellationToken ct);

    Task<bool> AddAsset(Asset asset, CancellationToken ct);

    Task<Asset?> FindAsset(string tag, CancellationToken ct);

    Task<ImmutableArray<Asset>> Assets(CancellationToken ct);

    Task<bool> Assign(Asset asset, Assignment assignment, CancellationToken ct);

    Task<bool> Return(Asset asset, DateTimeOffset at, CancellationToken ct);

    Task<ImmutableArray<Assignment>> History(Asset asset, CancellationToken ct);
}
