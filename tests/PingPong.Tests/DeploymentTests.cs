namespace PingPong.Tests;

/// <summary>Checks over the committed deploy files, so a regenerated Compose file cannot quietly regress.</summary>
public sealed class DeploymentTests
{
    private static readonly string ComposeFile = Path.Combine(RepositoryRoot(), "deploy", "compose", "docker-compose.yaml");

    [Fact]
    public void Host_connects_as_the_app_login_and_never_sees_the_admin_password()
    {
        var host = Service("host");
        Assert.Contains("Username=pingpong_app;Password=${PINGPONG_APP_PASSWORD}", host);
        Assert.DoesNotContain("POSTGRES_PASSWORD", host);
        Assert.DoesNotContain("Username=postgres", host);
    }

    [Fact]
    public void Only_migrate_gets_the_admin_login()
    {
        Assert.Contains("ConnectionStrings__pingpong-admin-db", Service("migrate"));
        Assert.Contains("PINGPONG_APP_PASSWORD", Service("migrate"));
    }

    // The text of one top-level service block: from "  name:" up to the next two-space-indented key.
    private static string Service(string name)
    {
        var lines = File.ReadAllLines(ComposeFile);
        var start = Array.IndexOf(lines, $"  {name}:");
        Assert.True(start >= 0, $"no service '{name}' in {ComposeFile}");
        var block = lines.Skip(start + 1).TakeWhile(l => l.StartsWith("    ", StringComparison.Ordinal) || l.Length == 0);
        return string.Join('\n', block);
    }

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "PingPong.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("PingPong.slnx not found above the test output directory");
    }
}
