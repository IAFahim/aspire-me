using Platform.Core;
using Platform.Mcp;
using ModelContextProtocol.Server;
using Platform.Modules;

namespace Platform.Host;

internal static class Mcp
{
    public const string Path = "/mcp";

    public static WebApplicationBuilder AddPlatformMcp(this WebApplicationBuilder builder)
    {
        builder.Services.AddMcpServer().WithHttpTransport(o => o.Stateless = true).AddAuthorizationFilters()
            .HideTools(Sight);
        return builder;
    }

    static async ValueTask<Sight> Sight(MessageContext context, CancellationToken ct)
    {
        var caller = context.User?.ToCaller() ?? new Caller("", [], false);
        return caller.IsOperator
            ? Platform.Mcp.Sight.Everything(caller)
            : new(caller, (await context.Services!.GetRequiredService<Lookup>().Apps(caller.Account, ct)).Modules);
    }

    public static WebApplication UseMcpOriginGuard(this WebApplication app)
    {
        app.UseWhen(http => http.Request.Path.StartsWithSegments(Path) && Origins.ForeignOrigin(http), branch => branch.Run(http =>
            TypedResults.Problem(title: "Foreign origin", statusCode: StatusCodes.Status403Forbidden).ExecuteAsync(http)));
        return app;
    }

    public static WebApplication MapPlatformMcp(this WebApplication app)
    {
        app.MapMcp(Path).RequireAuthorization(PlatformClaims.AgentPolicy);
        return app;
    }
}
