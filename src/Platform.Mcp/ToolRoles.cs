using System;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Platform.Core;

namespace Platform.Mcp;

public static class ToolRoles
{
    public const string Key = "role";

    public static string? Required(Tool tool) => tool.Meta?[Key]?.GetValue<string>();

    public static bool Visible(Tool tool, Caller caller) => Required(tool) is not { } role || caller.Holds(role);

    public static IMcpServerBuilder HideToolsByRole(this IMcpServerBuilder mcp, Func<MessageContext, Caller> caller) =>
        mcp.WithRequestFilters(filters => filters.AddListToolsFilter(next => async (context, ct) =>
        {
            var result = await next(context, ct);
            var who = caller(context);
            result.Tools = [.. result.Tools.Where(tool => Visible(tool, who))];
            return result;
        }));
}
