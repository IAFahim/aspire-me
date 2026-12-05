using Microsoft.Extensions.Configuration;
using Npgsql;
using Platform.Data;

namespace Platform.Tests;

public sealed class ModuleDatabaseTests
{
    [Fact]
    public void Passwords_are_derived_per_database_and_stable()
    {
        var a = ModuleDatabase.AppPassword("secret-one-0123456", "office");
        Assert.Equal(a, ModuleDatabase.AppPassword("secret-one-0123456", "office"));
        Assert.NotEqual(a, ModuleDatabase.AppPassword("secret-one-0123456", "directory"));
        Assert.NotEqual(a, ModuleDatabase.AppPassword("secret-two-0123456", "office"));
        Assert.Matches("^[0-9a-f]{64}$", a);
    }

    [Fact]
    public void Connection_string_uses_the_app_login_and_the_pool_cap()
    {
        var cs = new NpgsqlConnectionStringBuilder(ModuleDatabase.AppConnectionString(Config(("ConnectionStrings:platform-server", "Host=db;Port=5432"), (ModuleDatabase.SecretKey, "s3cret-s3cret-s3cret")), "office"));
        Assert.Equal("office", cs.Database);
        Assert.Equal("office_app", cs.Username);
        Assert.Equal(ModuleDatabase.MaxPoolSize, cs.MaxPoolSize);
        Assert.Equal(0, cs.MinPoolSize);
        Assert.Equal(GssEncryptionMode.Disable, cs.GssEncryptionMode);
    }

    [Fact]
    public void No_server_or_no_secret_means_no_database() =>
        Assert.Null(ModuleDatabase.AppConnectionString(Config(("ConnectionStrings:platform-server", "Host=db")), "office"));

    [Fact]
    public void Privileged_logins_are_described_plainly()
    {
        Assert.True(new DatabaseLogin("postgres", true, true, true, false).IsPrivileged);
        Assert.Equal("is a superuser and can create roles", new DatabaseLogin("x", true, true, false, false).Describe());
        Assert.True(new DatabaseLogin("office_owner", false, false, false, OwnsDatabase: true).IsPrivileged);
        Assert.False(new DatabaseLogin("office_app", false, false, false, false).IsPrivileged);
    }

    internal static IConfiguration Config(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(v => v.Key, v => (string?)v.Value)).Build();
}
