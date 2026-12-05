using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using PingPong.Host;

namespace PingPong.Tests;

public sealed class StartupGuardTests
{
    private static readonly HostingMode DevOnly = new(HostingMode.Localhost, HostingMode.InMemory, "pingpong");
    private static readonly HostingMode Postgres = new(HostingMode.AdoNetPostgres, HostingMode.AdoNetPostgres, "pingpong");

    [Fact]
    public void Production_with_development_adapters_refuses_to_start()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => StartupGuard.EnsureSafe(Env("Production"), Config(), DevOnly));
        Assert.Contains("Refusing to start", ex.Message);
    }

    [Fact]
    public void Production_with_postgres_starts() => StartupGuard.EnsureSafe(Env("Production"), Config(), Postgres);

    [Fact]
    public void Development_with_development_adapters_starts() => StartupGuard.EnsureSafe(Env("Development"), Config(), DevOnly);

    [Fact]
    public void Explicit_override_allows_a_throwaway_single_node() =>
        StartupGuard.EnsureSafe(Env("Production"), Config((StartupGuard.OverrideKey, "true")), DevOnly);

    [Fact]
    public void Gss_is_disabled_unless_asked_for()
    {
        Assert.Contains("GSS Encryption Mode=Disable", SiloSetup.WithoutGssByDefault("Host=db;Database=x"), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("GSS Encryption Mode=Require", SiloSetup.WithoutGssByDefault("Host=db;Gss Encryption Mode=Require"), StringComparison.OrdinalIgnoreCase);
        Assert.Null(SiloSetup.WithoutGssByDefault(null));
    }

    private static IConfiguration Config(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(v => v.Key, v => (string?)v.Value)).Build();

    private static IHostEnvironment Env(string name) => new FakeEnvironment { EnvironmentName = name };

    private sealed class FakeEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "";
        public string ApplicationName { get; set; } = "PingPong.Host";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
