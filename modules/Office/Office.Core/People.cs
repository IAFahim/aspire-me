using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Office.Core;

public interface IPeopleSource
{
    Task<Person?> FindPerson(string account, CancellationToken ct);

    Task<ImmutableArray<Person>> People(string? team, CancellationToken ct);
}

public sealed class NoOtherPeople : IPeopleSource
{
    public static readonly NoOtherPeople Instance = new();

    public Task<Person?> FindPerson(string account, CancellationToken ct) => Task.FromResult<Person?>(null);

    public Task<ImmutableArray<Person>> People(string? team, CancellationToken ct) => Task.FromResult(ImmutableArray<Person>.Empty);
}

public static class Roster
{
    public static ImmutableArray<Person> Merge(ImmutableArray<Person> own, ImmutableArray<Person> others) =>
        [.. own, .. others.Where(o => !own.Any(p => p.Account == o.Account))];
}
