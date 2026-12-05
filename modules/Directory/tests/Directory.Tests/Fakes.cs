using System.Collections.Immutable;
using System.Net;
using Directory.Cli;
using Directory.Core;
using Directory.Postgres;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Platform.Cli;
using Platform.Core;
using Platform.Migrate;
using Platform.Sql;

namespace Directory.Tests;

public sealed class StepClock : IClock
{
    long ticks = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).UtcTicks;

    public DateTimeOffset Now => new(Interlocked.Add(ref ticks, TimeSpan.TicksPerMillisecond), TimeSpan.Zero);
}

public sealed class UtcClock : IClock
{
    public DateTimeOffset Now => DateTimeOffset.UtcNow;
}

public sealed class NewIds : IIds
{
    public Guid Next() => Guid.CreateVersion7();
}

public sealed class ChangeLog : IChanges
{
    public List<(string Module, string Topic, string Subject)> Seen { get; } = [];

    public void Changed(string module, string topic, string subject)
    {
        lock (Seen)
        {
            Seen.Add((module, topic, subject));
        }
    }
}

public static class Env
{
    public static readonly string? Server = Environment.GetEnvironmentVariable("PLATFORM_TEST_SERVER");
    public static readonly string? Secret = Environment.GetEnvironmentVariable(Logins.SecretKey);
    public static readonly string? Admin = Environment.GetEnvironmentVariable("PLATFORM_TEST_ADMIN");

    public static bool Missing => string.IsNullOrEmpty(Server) || string.IsNullOrEmpty(Secret) || string.IsNullOrEmpty(Admin);

    public static string Why => "PLATFORM_TEST_SERVER, PLATFORM_DB_SECRET and PLATFORM_TEST_ADMIN are needed";

    public static string App => Logins.AppConnectionString(Server!, Secret!, Names.Module);

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static string Prefix(string letter) => letter + Guid.NewGuid().ToString("N")[..7];

    static readonly Lazy<Task> Migrated = new(() => new Migrator(Admin!, Secret!, TextWriter.Null).RunAsync(MigrationSet.Load()));

    public static Task Migrate() => Migrated.Value;

    public static DirectoryStore Store() => new(Sources.Open(App));

    public static DirectoryOps Ops(IDirectoryStore store, IClock? clock = null) =>
        new(store, new Pbkdf2Passwords(), new Secrets(), clock ?? new UtcClock(), new NewIds(), new ChangeLog(), ["directory", "pingpong"]);
}

[CollectionDefinition(Name)]
public sealed class OneHost : ICollectionFixture<DirectoryHost>
{
    public const string Name = "one directory host";
}

public sealed class DirectoryHost : WebApplicationFactory<Program>
{
    public const string Key = "directory-test-operator-key";
    public const int LdapPort = 38914;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        Env.Migrate().GetAwaiter().GetResult();
        builder.UseEnvironment("Development");
        builder.UseSetting("Platform:ApiKey", Key);
        builder.UseSetting("Platform:Modules", "directory,pingpong");
        builder.UseSetting("ConnectionStrings:platform-server", Env.Server);
        builder.UseSetting(Logins.SecretKey, Env.Secret);
        builder.UseSetting("Directory:Ldap:Enabled", "true");
        builder.UseSetting("Directory:Ldap:Port", LdapPort.ToString(System.Globalization.CultureInfo.InvariantCulture));
        builder.UseSetting("Platform:Orleans:SiloPort", "21114");
        builder.UseSetting("Platform:Orleans:GatewayPort", "40003");
        builder.UseSetting("Platform:Orleans:ClusterId", "directory-tests-" + Guid.NewGuid().ToString("N")[..8]);
        builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter, OneAddressPerRequest>());
    }

    public HttpClient With(string? token)
    {
        var http = CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        if (token is not null)
        {
            http.DefaultRequestHeaders.Authorization = new("Bearer", token);
        }

        return http;
    }

    public DirectoryHttp Remote(string token = Key) => new(new PlatHttp(With(token)));

    sealed class OneAddressPerRequest : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((HttpContext http, RequestDelegate call) =>
            {
                http.Connection.RemoteIpAddress = new IPAddress(Random.Shared.NextInt64(1, uint.MaxValue));
                return call(http);
            });
            next(app);
        };
    }
}

public static class Show
{
    public static string Of<T>(Result<T> result, Func<T, string> value) =>
        result.Ok ? "ok " + value(result.Value!) : "no " + HttpDoorFault(result.Errors) + " " + string.Join(";", result.Errors.Select(e => e.Field + ":" + e.Code).Order(StringComparer.Ordinal));

    static Fault HttpDoorFault(ImmutableArray<Error> errors) => errors.Max(e => e.Fault);
}
