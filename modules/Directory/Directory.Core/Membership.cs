using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Platform.Core;

namespace Directory.Core;

public static class Membership
{
    public static ImmutableHashSet<Guid> Reach(IEnumerable<Edge> edges, Guid start)
    {
        var up = edges.ToLookup(e => e.Member, e => e.Group);
        var seen = ImmutableHashSet.CreateBuilder<Guid>();
        var queue = new Queue<Guid>([start]);
        while (queue.TryDequeue(out var node))
        {
            Visit(up[node], seen, queue);
        }

        return seen.ToImmutable();
    }

    public static ImmutableArray<string> GroupNames(IEnumerable<Edge> edges, ImmutableHashSet<Guid> groups) =>
        [.. edges.Where(e => groups.Contains(e.Group)).Select(e => e.GroupName).Distinct().Order(StringComparer.Ordinal)];

    public static ImmutableArray<string> Roles(IEnumerable<Grant> grants, ImmutableHashSet<Guid> groups) =>
        [.. grants.Where(g => groups.Contains(g.GroupId)).Select(g => g.Role).Distinct().Order(StringComparer.Ordinal)];

    public static Error? Cycle(IEnumerable<Edge> upwardFromGroup, Guid group, Guid member) =>
        member == group || Reach(upwardFromGroup, group).Contains(member)
            ? Errors.Conflict("member", "cycle", "That would make a group a member of itself, through the groups it already belongs to.")
            : null;

    static void Visit(IEnumerable<Guid> next, ImmutableHashSet<Guid>.Builder seen, Queue<Guid> queue)
    {
        foreach (var group in next.Where(seen.Add))
        {
            queue.Enqueue(group);
        }
    }
}
