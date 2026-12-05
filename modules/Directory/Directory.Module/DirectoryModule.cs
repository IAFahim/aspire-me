using System.Collections.Immutable;
using Directory.Core;
using Directory.Mcp;
using Directory.Module.Ldap;
using Directory.Postgres;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Platform.Core;
using Platform.Data;
using Platform.Modules;

namespace Directory.Module;

public sealed class DirectoryModule : IModule
{
    public const string SignInRateLimit = "sign-in";

    public static string Name => Names.Module;

    public static ImmutableArray<ModuleRole> Roles => Names.Roles;

    public static void AddServices(IHostApplicationBuilder builder)
    {
        var services = builder.Services;
        builder.UseModuleDatabase(Names.Module, source => new DirectoryDb(source));
        services.AddSingleton(sp => new DirectoryStore(sp.GetRequiredService<DirectoryDb>().Source, ct => Forget(sp, ct)));
        services.AddSingleton<IDirectoryStore>(sp => sp.GetRequiredService<DirectoryStore>());
        services.AddSingleton<IPasswords, Pbkdf2Passwords>();
        services.AddSingleton<ISecrets, Secrets>();
        services.AddSingleton(sp => new DirectoryOps(
            sp.GetRequiredService<IDirectoryStore>(), sp.GetRequiredService<IPasswords>(), sp.GetRequiredService<ISecrets>(),
            sp.GetRequiredService<IClock>(), sp.GetRequiredService<IIds>(), sp.GetRequiredService<IChanges>(),
            [.. sp.GetServices<ModuleInfo>().Select(m => m.Name)]));
        services.AddSingleton<IDirectory>(sp => sp.GetRequiredService<DirectoryOps>());
        services.AddSingleton<IDirectoryIdentity>(sp => sp.GetRequiredService<DirectoryOps>());
        services.AddSingleton<IIdentityProvider, DirectoryIdentity>();
        services.AddSingleton<IAgentTokens, DirectoryTokens>();
        services.AddMcpServer().WithTools<DirectoryTools>().WithResources<DirectorySurfaces>();
        services.ConfigureHttpJsonOptions(o => o.SerializerOptions.TypeInfoResolverChain.Insert(0, DirectoryJson.Default));
        if (LdapServer.Enabled(builder.Configuration))
        {
            services.AddHostedService<LdapServer>();
        }
    }

    public static void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        Endpoints.MapOus(endpoints.MapGroup("/ous"));
        Endpoints.MapUsers(endpoints.MapGroup("/users"));
        Endpoints.MapGroups(endpoints.MapGroup("/groups"));
        Endpoints.MapComputers(endpoints);
        Endpoints.MapPolicies(endpoints);
        Endpoints.MapViews(endpoints);
    }

    static Task Forget(IServiceProvider services, CancellationToken ct) =>
        services.GetRequiredService<HybridCache>().RemoveByTagAsync(IdentityCache.Tag, ct).AsTask();
}

internal sealed record DirectoryDb(NpgsqlDataSource Source);

internal static class Endpoints
{
    public static void MapOus(RouteGroupBuilder ous)
    {
        ous.MapGet("/", (IDirectory ops, HttpContext http, CancellationToken ct) => ops.Ous(http.Caller(), ct).ToHttp());
        ous.MapPost("/", (NewOu body, IDirectory ops, HttpContext http, CancellationToken ct) => ops.CreateOu(http.Caller(), body, ct).ToHttp());
        ous.MapDelete("/", ([FromQuery] string path, IDirectory ops, HttpContext http, CancellationToken ct) => ops.RemoveOu(http.Caller(), path, ct).ToHttp());
    }

    public static void MapUsers(RouteGroupBuilder users)
    {
        users.MapGet("/", ([FromQuery] string? ou, IDirectory ops, HttpContext http, CancellationToken ct) => ops.Users(http.Caller(), ou, ct).ToHttp());
        users.MapGet("/{account}", (string account, IDirectory ops, HttpContext http, CancellationToken ct) => ops.User(http.Caller(), account, ct).ToHttp());
        users.MapPost("/", (NewUser body, IDirectory ops, HttpContext http, CancellationToken ct) => ops.CreateUser(http.Caller(), body, ct).ToHttp());
        users.MapPut("/{account}/password", (string account, NewPassword body, IDirectory ops, HttpContext http, CancellationToken ct) =>
            ops.SetPassword(http.Caller(), account, body.Password, ct).ToHttp());
        users.MapPost("/{account}/enable", (string account, IDirectory ops, HttpContext http, CancellationToken ct) => ops.SetEnabled(http.Caller(), account, true, ct).ToHttp());
        users.MapPost("/{account}/disable", (string account, IDirectory ops, HttpContext http, CancellationToken ct) => ops.SetEnabled(http.Caller(), account, false, ct).ToHttp());
        users.MapPost("/{account}/unlock", (string account, IDirectory ops, HttpContext http, CancellationToken ct) => ops.Unlock(http.Caller(), account, ct).ToHttp());
    }

    public static void MapGroups(RouteGroupBuilder groups)
    {
        groups.MapGet("/", (IDirectory ops, HttpContext http, CancellationToken ct) => ops.Groups(http.Caller(), ct).ToHttp());
        groups.MapGet("/{name}", (string name, IDirectory ops, HttpContext http, CancellationToken ct) => ops.Group(http.Caller(), name, ct).ToHttp());
        groups.MapPost("/", (NewGroup body, IDirectory ops, HttpContext http, CancellationToken ct) => ops.CreateGroup(http.Caller(), body, ct).ToHttp());
        groups.MapPost("/{name}/members", (string name, NewMember body, IDirectory ops, HttpContext http, CancellationToken ct) =>
            ops.AddMember(http.Caller(), name, body, ct).ToHttp());
        groups.MapDelete("/{name}/members/{kind}/{member}", (string name, string kind, string member, IDirectory ops, HttpContext http, CancellationToken ct) =>
            ops.RemoveMember(http.Caller(), name, new NewMember(kind, member), ct).ToHttp());
        groups.MapPost("/{name}/roles/{role}", (string name, string role, IDirectory ops, HttpContext http, CancellationToken ct) =>
            ops.GrantRole(http.Caller(), name, role, ct).ToHttp());
        groups.MapDelete("/{name}/roles/{role}", (string name, string role, IDirectory ops, HttpContext http, CancellationToken ct) =>
            ops.RevokeRole(http.Caller(), name, role, ct).ToHttp());
    }

    public static void MapComputers(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/computers", (IDirectory ops, HttpContext http, CancellationToken ct) => ops.Computers(http.Caller(), ct).ToHttp());
        endpoints.MapGet("/computers/{name}", (string name, IDirectory ops, HttpContext http, CancellationToken ct) => ops.Computer(http.Caller(), name, ct).ToHttp());
        endpoints.MapPost("/computers", (NewComputer body, IDirectory ops, HttpContext http, CancellationToken ct) => ops.Join(http.Caller(), body, ct).ToHttp());
        endpoints.MapPost("/logon", (LogonRequest body, IDirectory ops, HttpContext http, CancellationToken ct) => ops.Logon(http.Caller(), body, ct).ToHttp())
            .AllowAnonymous().RequireRateLimiting(DirectoryModule.SignInRateLimit);
    }

    public static void MapPolicies(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/policies", (IDirectory ops, HttpContext http, CancellationToken ct) => ops.Policies(http.Caller(), ct).ToHttp());
        endpoints.MapPut("/policies/{name}", (string name, PolicySettings body, IDirectory ops, HttpContext http, CancellationToken ct) =>
            ops.PutPolicy(http.Caller(), name, body, ct).ToHttp());
        endpoints.MapPost("/policies/{name}/links", (string name, [FromQuery] string? ou, IDirectory ops, HttpContext http, CancellationToken ct) =>
            ops.Link(http.Caller(), name, ou ?? "", ct).ToHttp());
        endpoints.MapDelete("/policies/{name}/links", (string name, [FromQuery] string? ou, IDirectory ops, HttpContext http, CancellationToken ct) =>
            ops.Unlink(http.Caller(), name, ou ?? "", ct).ToHttp());
        endpoints.MapGet("/effective/{kind}/{name}", (string kind, string name, IDirectory ops, HttpContext http, CancellationToken ct) =>
            ops.EffectiveFor(http.Caller(), kind, name, ct).ToHttp());
    }

    public static void MapViews(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/desk/{computer}/{user}", (string computer, string user, IDirectory ops, HttpContext http, CancellationToken ct) =>
            ops.Desk(http.Caller(), computer, user, ct).ToHttp());
        endpoints.MapGet("/audit", ([FromQuery] int? limit, IDirectory ops, HttpContext http, CancellationToken ct) =>
            ops.Audit(http.Caller(), limit ?? 50, ct).ToHttp());
        endpoints.MapGet("/export", (IDirectory ops, HttpContext http, CancellationToken ct) => ops.Export(http.Caller(), ct).ToHttp());
        endpoints.MapGet("/agent/desk", async ([FromQuery] string computer, [FromQuery] string user, IDirectory ops, HttpContext http, CancellationToken ct) =>
            Agent.Payload(DirectoryTools.DeskSurface, await ops.Desk(http.Caller(), computer, user, ct), DirectoryJson.Default.Desk));
    }
}

internal sealed class DirectoryIdentity(IDirectoryIdentity identity) : IIdentityProvider
{
    public Task<bool> SignIn(string account, string password, CancellationToken ct) => identity.SignIn(account, password, ct);

    public Task<ImmutableArray<string>> Roles(string account, CancellationToken ct) => identity.Roles(account, ct);

    public async Task<Apps> Apps(string account, CancellationToken ct) =>
        await identity.Policy(account, ct) is { Apps: { } apps } ? new Apps(apps.Value, Policies.Source(apps)) : Platform.Modules.Apps.All;
}

internal sealed class DirectoryTokens(DirectoryStore store, IClock clock, IIds ids) : IAgentTokens
{
    public async Task<AgentToken?> Find(string digest, CancellationToken ct) =>
        await store.FindToken(digest, ct) is { } row ? new AgentToken(row.Account, row.Label, row.Expires) : null;

    public async Task Issue(string digest, AgentToken token, CancellationToken ct)
    {
        var label = Label(token.Label);
        var issued = await store.IssueToken(digest, new TokenRow(token.Account, label, token.Expires), Entry(token.Account, "token.issue", label), ct);
        if (!issued.Ok)
        {
            throw new InvalidOperationException(issued.Errors[0].Message);
        }
    }

    public Task<int> Revoke(string account, string label, CancellationToken ct) =>
        store.RevokeTokens(account, label, Entry(account, "token.revoke", Label(label)), ct);

    AuditEntry Entry(string account, string action, string label) => new(ids.Next(), clock.Now, Audit.Clip(account, Audit.MaxActor), action, label, true);

    static string Label(string label) => Audit.Clip(string.IsNullOrWhiteSpace(label) ? "token" : label.Trim(), Rules.MaxLabel);
}
