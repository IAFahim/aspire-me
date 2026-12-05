using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Platform.Orleans;

namespace Platform.Tests;

public sealed class SiloGuardTests
{
    private static readonly HostingMode DevOnly = new(HostingMode.Localhost, HostingMode.InMemory, "platform", "pingpong");
    private static readonly HostingMode Postgres = new(HostingMode.AdoNetPostgres, HostingMode.AdoNetPostgres, "platform", "pingpong");

    [Fact]
    public void Production_with_development_adapters_refuses_to_start()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => PlatformSilo.EnsureSafe(Env("Production"), ModuleDatabaseTests.Config(), DevOnly));
        Assert.Contains("Refusing to start", ex.Message);
    }

    [Fact]
    public void Production_with_postgres_starts() => PlatformSilo.EnsureSafe(Env("Production"), ModuleDatabaseTests.Config(), Postgres);

    [Fact]
    public void Development_with_development_adapters_starts() => PlatformSilo.EnsureSafe(Env("Development"), ModuleDatabaseTests.Config(), DevOnly);

    [Fact]
    public void Explicit_override_allows_a_throwaway_single_node() =>
        PlatformSilo.EnsureSafe(Env("Production"), ModuleDatabaseTests.Config((PlatformSilo.DevelopmentOverrideKey, "true")), DevOnly);

    [Fact]
    public void Service_id_is_frozen_at_its_pre_module_value() => Assert.Equal("pingpong", PlatformSilo.DefaultServiceId);

    private static IHostEnvironment Env(string name) => new FakeEnvironment { EnvironmentName = name };

    private sealed class FakeEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "";
        public string ApplicationName { get; set; } = "Platform.Host";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
