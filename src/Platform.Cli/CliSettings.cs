using Platform.Core;
using Platform.Sql;

namespace Platform.Cli;

public sealed record CliSettings(Uri Url, string? Token, string? DbSecret)
{
    public const string UrlVariable = "PLAT_URL";
    public const string KeyVariable = "PLAT_KEY";
    public const string TokenVariable = "PLAT_TOKEN";
    public static readonly Uri DefaultUrl = new("http://localhost:5100");

    public bool IsLocal => Url.Scheme is "postgres" or "postgresql";

    public string Server => Logins.FromUrl(Url);

    public static CliSettings FromEnvironment() => new(
        Env(UrlVariable) is { } url ? new Uri(url, UriKind.Absolute) : DefaultUrl,
        Env(KeyVariable) ?? Env(TokenVariable) ?? SessionFile.Read(),
        Env(Logins.SecretKey));

    public string Connection(string database) =>
        Logins.AppConnectionString(Server, DbSecret ?? throw new InvalidOperationException("Set " + Logins.SecretKey + " to use a postgres:// PLAT_URL."), database);

    static string? Env(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value.Trim() : null;
}

public static class SessionFile
{
    public static string Path => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "plat", "session");

    public static string? Read() => File.Exists(Path) ? File.ReadAllText(Path).Trim() : null;

    public static void Write(string token)
    {
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        File.WriteAllText(Path, token);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(Path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    public static bool Delete()
    {
        var existed = File.Exists(Path);
        File.Delete(Path);
        return existed;
    }
}

public sealed class CliServices(CliSettings settings) : IServiceProvider
{
    readonly Dictionary<Type, Func<CliServices, object>> factories = [];
    readonly Dictionary<Type, object> made = [];
    readonly List<string> modules = [];

    public CliSettings Settings => settings;

    public List<Action<Microsoft.Extensions.DependencyInjection.IMcpServerBuilder, CliServices>> Tools { get; } = [];

    public IReadOnlyList<string> Modules => modules;

    public CliServices Module<T>() where T : ICliModule
    {
        modules.Add(typeof(T).Name.Replace("Cli", "", StringComparison.Ordinal).ToLowerInvariant());
        T.Bind(this);
        Tools.Add(T.Tools);
        return this;
    }

    public void Add<T>(Func<CliServices, T> factory) where T : class => factories[typeof(T)] = s => factory(s);

    public T Get<T>() where T : class => (T)GetService(typeof(T))!;

    public Npgsql.NpgsqlDataSource Source(string database) => Sources.Open(settings.Connection(database));

    public object? GetService(Type type)
    {
        if (made.TryGetValue(type, out var value))
        {
            return value;
        }

        return factories.TryGetValue(type, out var factory) ? made[type] = factory(this) : null;
    }

    public static CliServices Create(CliSettings settings)
    {
        var services = new CliServices(settings);
        services.Add(s => s);
        services.Add(_ => settings);
        services.Add(_ => PlatHttp.Create(settings));
        services.Add<ICallerSource>(_ => new FixedCaller(Caller.Operator));
        services.Add<IClock>(_ => new LocalClock());
        services.Add<IIds>(_ => new LocalIds());
        services.Add<IChanges>(_ => new NoChanges());
        return services;
    }
}

public interface ICliModule
{
    static abstract void Bind(CliServices services);

    static abstract void Tools(Microsoft.Extensions.DependencyInjection.IMcpServerBuilder mcp, CliServices cli);
}

public sealed class FixedCaller(Caller caller) : ICallerSource
{
    public Caller Current => caller;
}

public sealed class LocalClock : IClock
{
    public DateTimeOffset Now => DateTimeOffset.UtcNow;
}

public sealed class LocalIds : IIds
{
    public Guid Next() => Guid.CreateVersion7();
}

public sealed class NoChanges : IChanges
{
    public void Changed(string module, string topic, string subject)
    {
    }
}
