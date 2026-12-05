using Platform.Migrate;

namespace Platform.Tests;

public sealed class MigrationSetTests
{
    private static readonly IReadOnlyList<DatabaseMigrations> All = MigrationSet.Load();

    [Fact]
    public void Platform_comes_first_with_orleans_clustering_only()
    {
        var platform = All[0];
        Assert.Equal("platform", platform.Database);
        Assert.Equal(["0001_orleans_main.sql", "0002_orleans_clustering.sql"], platform.Files.Select(f => f.Name));
    }

    [Fact]
    public void Ping_pong_keeps_the_file_names_its_old_single_database_recorded()
    {
        var pingpong = All.Single(d => d.Database == "pingpong");
        Assert.Equal(1, All.ToList().IndexOf(pingpong));
        Assert.Equal(
            ["0001_orleans_main.sql", "0003_orleans_persistence.sql", "0004_orleans_storage_one_row_per_grain.sql"],
            pingpong.Files.Select(f => f.Name));
        Assert.All(pingpong.Files, f => Assert.False(string.IsNullOrWhiteSpace(f.Sql)));
    }

    [Theory]
    [InlineData("platform/0001_x.sql", "platform")]
    [InlineData("modules/PingPong/db/migrations/0001_x.sql", "pingpong")]
    [InlineData("modules/Office/db/migrations/0002_y.sql", "office")]
    public void Database_is_the_module_folder_in_lower_case(string resource, string database) =>
        Assert.Equal(database, MigrationSet.DatabaseOf(resource));

    [Theory]
    [InlineData("modules/Bad-Name/db/migrations/0001_x.sql")]
    [InlineData("modules/1st/db/migrations/0001_x.sql")]
    [InlineData("elsewhere/0001_x.sql")]
    public void Names_that_cannot_be_a_plain_identifier_are_refused(string resource) =>
        Assert.Throws<InvalidOperationException>(() => MigrationSet.DatabaseOf(resource));
}
