using System;
using System.Collections.Immutable;

namespace Office.Core;

public sealed record Person(Guid Id, string Account, string DisplayName, string Team, string Email, DateTimeOffset CreatedAt);

public sealed record NewPerson(string Account, string DisplayName, string Team, string Email);

public sealed record PersonChange(string? DisplayName, string? Team, string? Email);

public sealed record People(ImmutableArray<Person> Items);

public sealed record Leave(
    Guid Id,
    string Account,
    DateOnly From,
    DateOnly To,
    string Kind,
    string? Note,
    string Status,
    string? DecidedBy,
    DateTimeOffset? DecidedAt,
    DateTimeOffset CreatedAt);

public sealed record NewLeave(string Account, DateOnly From, DateOnly To, string Kind, string? Note);

public sealed record Leaves(ImmutableArray<Leave> Items);

public sealed record Away(string Account, string DisplayName, string Initials, DateOnly From, DateOnly To, string Kind);

public sealed record OutThisWeek(DateOnly Week, DateOnly Until, ImmutableArray<Away> People);

public sealed record Asset(Guid Id, string Tag, string Kind, string? Holder, DateTimeOffset? Since, DateTimeOffset CreatedAt);

public sealed record NewAsset(string Tag, string Kind);

public sealed record Assets(ImmutableArray<Asset> Items);

public sealed record Assignment(Guid Id, string Tag, string Account, DateTimeOffset AssignedAt, DateTimeOffset? ReturnedAt);

public sealed record AssetHistory(string Tag, ImmutableArray<Assignment> Assignments);
