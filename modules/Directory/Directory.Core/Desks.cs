using System.Collections.Immutable;
using System.Linq;

namespace Directory.Core;

public static class Desks
{
    public const string Everything = "*";

    public static Desk Funnel(string computer, string user, ImmutableArray<string> installed, Effective pc, Effective person)
    {
        var all = installed.Order(System.StringComparer.Ordinal).ToImmutableArray();
        var afterPc = Keep(all, pc.Apps);
        var afterUser = Keep(afterPc, person.Apps);
        return new Desk(computer, user,
            [Step("installed", [Everything], all, "Platform:Modules"), Step("computer", pc.Apps, afterPc), Step("user", person.Apps, afterUser)],
            afterUser);
    }

    public static ImmutableArray<string> Keep(ImmutableArray<string> modules, Sourced<ImmutableArray<string>>? apps) =>
        apps is null ? modules : [.. modules.Where(m => Allows(apps.Value, m))];

    public static bool Allows(ImmutableArray<string> apps, string module) => apps.Contains(Everything) || apps.Contains(module);

    static DeskStep Step(string stage, Sourced<ImmutableArray<string>>? apps, ImmutableArray<string> modules) =>
        Step(stage, apps is null ? [Everything] : apps.Value, modules, Policies.Source(apps));

    static DeskStep Step(string stage, ImmutableArray<string> allowed, ImmutableArray<string> modules, string source) =>
        new(stage, allowed, modules, modules.IsEmpty ? "(none)" : string.Join(", ", modules), source);
}
