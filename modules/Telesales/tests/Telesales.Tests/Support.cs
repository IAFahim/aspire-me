using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Platform.Cli;
using Platform.Core;
using Platform.Migrate;
using Platform.Modules;
using Platform.Sql;
using Telesales.Cli;
using Telesales.Core;
using Telesales.Postgres;

namespace Telesales.Tests;

public static class Db
{
    public const string ServerVariable = "PLATFORM_TEST_SERVER";
    public const string AdminVariable = "PLATFORM_TEST_ADMIN";

    static readonly Lazy<Task> Migrated = new(Migrate);
    static readonly Lazy<NpgsqlDataSource> Shared = new(() => Open(8));

    public static string Server => Required(ServerVariable);

    public static string Secret => Required(Logins.SecretKey);

    public static string App => Logins.AppConnectionString(Server, Secret, Sales.Module);

    public static Task Ready() => Migrated.Value;

    public static async Task<TelesalesStore> Store()
    {
        await Ready();
        return new TelesalesStore(Shared.Value);
    }

    public static NpgsqlDataSource Open(int pool) =>
        Sources.Open(new NpgsqlConnectionStringBuilder(App) { MaxPoolSize = pool }.ConnectionString);

    public static async Task<long> Scalar(string sql, params (string Name, object Value)[] parameters)
    {
        await Ready();
        await using var command = Shared.Value.CreateCommand(sql);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    static async Task Migrate()
    {
        var admin = Environment.GetEnvironmentVariable(AdminVariable);
        if (!string.IsNullOrEmpty(admin))
        {
            Assert.Equal(0, await new Migrator(admin, Secret, TextWriter.Null).RunAsync(MigrationSet.Load()));
        }
    }

    static string Required(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException(
                "Telesales tests need Postgres: set " + ServerVariable + " (Host=...;Port=...), " + Logins.SecretKey + " and, to migrate first, " + AdminVariable + ".");
}

public sealed class SetClock(DateTimeOffset start) : IClock
{
    long ticks = start.UtcTicks;

    public DateTimeOffset Now => new(Interlocked.Read(ref ticks), TimeSpan.Zero);

    public void Advance(TimeSpan by) => Interlocked.Add(ref ticks, by.Ticks);
}

public sealed class UtcClock : IClock
{
    public DateTimeOffset Now => DateTimeOffset.UtcNow;
}

public sealed class SeqIds : IIds
{
    readonly uint run = (uint)Random.Shared.Next();
    long next;

    public Guid Next() => Guid.Parse(run.ToString("x8") + "-0000-7000-8000-" + Interlocked.Increment(ref next).ToString("x12"));
}

public sealed class V7Ids : IIds
{
    public Guid Next() => Guid.CreateVersion7();
}

public sealed class ChangeLog : IChanges
{
    readonly ConcurrentQueue<(string Module, string Topic, string Subject)> seen = new();

    public IReadOnlyList<(string Module, string Topic, string Subject)> Seen => [.. seen];

    public void Changed(string module, string topic, string subject) => seen.Enqueue((module, topic, subject));
}

public static class Callers
{
    public static Caller Agent(string account) => new(account, [Sales.Agent], false);

    public static Caller Lead(string account) => new(account, [Sales.Lead, Sales.Agent], false);

    public static Caller Nobody(string account) => new(account, [], false);

    public static string Run() => "t" + Guid.NewGuid().ToString("N")[..8] + "-";
}

public sealed class TelesalesHost : WebApplicationFactory<Program>
{
    public const string Key = "telesales-test-operator-key-0123";

    readonly ConcurrentDictionary<string, AgentToken> tokens = new(StringComparer.Ordinal);
    readonly ConcurrentDictionary<string, ImmutableArray<string>> roles = new(StringComparer.Ordinal);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        Db.Ready().GetAwaiter().GetResult();
        builder.UseEnvironment("Development");
        builder.UseSetting("Platform:ApiKey", Key);
        builder.UseSetting("ConnectionStrings:platform-server", Db.Server);
        builder.UseSetting(Logins.SecretKey, Db.Secret);
        builder.UseSetting("Platform:Orleans:SiloPort", "21115");
        builder.UseSetting("Platform:Orleans:GatewayPort", "40004");
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IAgentTokens>(new Tokens(tokens));
            services.AddSingleton<IIdentityProvider>(new Identity(roles));
        });
    }

    public HttpClient Operator() => With(Key);

    public HttpClient As(Caller caller)
    {
        var token = "tok-" + Guid.NewGuid().ToString("N");
        roles[caller.Account] = caller.Roles;
        tokens[Digest(token)] = new AgentToken(caller.Account, "test", DateTimeOffset.MaxValue);
        return With(token);
    }

    public ITelesales Remote(Caller? caller = null) => new TelesalesHttp(new PlatHttp(caller is null || caller.IsOperator ? Operator() : As(caller)));

    HttpClient With(string token)
    {
        var http = CreateClient();
        http.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return http;
    }

    static string Digest(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    sealed class Tokens(ConcurrentDictionary<string, AgentToken> tokens) : IAgentTokens
    {
        public Task<AgentToken?> Find(string digest, CancellationToken ct) => Task.FromResult(tokens.GetValueOrDefault(digest));

        public Task Issue(string digest, AgentToken token, CancellationToken ct) => Task.CompletedTask;

        public Task<int> Revoke(string account, string label, CancellationToken ct) => Task.FromResult(0);
    }

    sealed class Identity(ConcurrentDictionary<string, ImmutableArray<string>> roles) : IIdentityProvider
    {
        public Task<bool> SignIn(string account, string password, CancellationToken ct) => Task.FromResult(false);

        public Task<ImmutableArray<string>> Roles(string account, CancellationToken ct) => Task.FromResult(roles.GetValueOrDefault(account, []));

        public Task<Apps> Apps(string account, CancellationToken ct) => Task.FromResult(Platform.Modules.Apps.All);
    }
}

public static class Local
{
    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static async Task<TelesalesOps> Ops(IClock? clock = null, IIds? ids = null, IChanges? changes = null) =>
        new(await Db.Store(), clock ?? new UtcClock(), ids ?? new V7Ids(), changes ?? new ChangeLog());

    public static string Show<T>(Result<T> result, Func<T, string> value) =>
        result.Ok
            ? "ok " + value(result.Value!)
            : "no " + result.Errors.Max(e => e.Fault) + " " + string.Join(";", result.Errors.Select(e => e.Field + ":" + e.Code).Order(StringComparer.Ordinal));
}

[CollectionDefinition(Name)]
public sealed class HostGroup : ICollectionFixture<TelesalesHost>
{
    public const string Name = "telesales-host";
}
