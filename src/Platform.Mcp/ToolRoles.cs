using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Platform.Core;

namespace Platform.Mcp;

public sealed record Sight(Caller Caller, ImmutableArray<string> Modules)
{
    public static Sight Everything(Caller caller) => new(caller, ["*"]);

    public bool Shows(Tool tool) => (Modules.Contains("*") || Modules.Contains(ToolRoles.Module(tool))) && ToolRoles.Visible(tool, Caller);
}

public static class ToolRoles
{
    public const string Key = "role";

    public static string? Required(Tool tool) => tool.Meta?[Key]?.GetValue<string>();

    public static string Module(Tool tool) => tool.Name.Split('_', 2)[0];

    public static bool Visible(Tool tool, Caller caller) => Required(tool) is not { } role || caller.Holds(role);

    public static IMcpServerBuilder HideTools(this IMcpServerBuilder mcp, Func<MessageContext, CancellationToken, ValueTask<Sight>> sight) =>
        mcp.WithRequestFilters(filters => filters.AddListToolsFilter(next => async (context, ct) =>
        {
            var result = await next(context, ct);
            var seen = await sight(context, ct);
            result.Tools = [.. result.Tools.Where(seen.Shows)];
            return result;
        }));
}
