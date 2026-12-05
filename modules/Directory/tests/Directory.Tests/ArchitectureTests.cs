using System.Reflection;
using Directory.Core;
using Directory.Mcp;
using ModelContextProtocol.Server;

namespace Directory.Tests;

public sealed class ArchitectureTests
{
    static readonly Assembly Core = typeof(DirectoryOps).Assembly;
    static readonly Assembly Postgres = typeof(Directory.Postgres.DirectoryStore).Assembly;
    static readonly Assembly Module = typeof(Directory.Module.DirectoryModule).Assembly;
    static readonly Assembly Cli = typeof(Platform.Cli.PlatHttp).Assembly;

    static bool IsBase(string name) => name is "netstandard" or "mscorlib" or "System" || name.StartsWith("System.", StringComparison.Ordinal);

    static List<string> Direct(Assembly assembly) =>
        [.. assembly.GetReferencedAssemblies().Select(a => a.Name!).Where(n => !IsBase(n)).Order(StringComparer.Ordinal)];

    [Fact]
    public void Core_needs_only_the_base_library_and_the_platform_core() =>
        Assert.Equal(["Platform.Core"], Direct(Core));

    [Fact]
    public void The_store_knows_postgres_but_no_door() =>
        Assert.DoesNotContain(Direct(Postgres), n => n.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal) || n.StartsWith("ModelContextProtocol", StringComparison.Ordinal));

    [Fact]
    public void The_module_assembly_shows_only_its_module() =>
        Assert.Equal(["DirectoryModule"], Module.GetExportedTypes().Select(t => t.Name));

    [Fact]
    public void The_cli_carries_the_directory_without_a_web_host() =>
        Assert.DoesNotContain(Direct(Cli), n => n is "Directory.Module" or "Platform.Host" or "Platform.Modules" || n.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));

    static IEnumerable<(MethodInfo Method, CustomAttributeData Tool)> Tools() =>
        typeof(DirectoryTools).GetMethods().SelectMany(m => m.GetCustomAttributesData().Where(a => a.AttributeType == typeof(McpServerToolAttribute)).Select(a => (m, a)));

    [Fact]
    public void Every_tool_is_a_read_and_says_so_with_all_four_hints()
    {
        var tools = Tools().ToList();
        Assert.Equal(10, tools.Count);
        Assert.All(tools, t =>
        {
            var named = t.Tool.NamedArguments.ToDictionary(a => a.MemberName, a => a.TypedValue.Value);
            Assert.StartsWith("directory_", (string)named["Name"]!, StringComparison.Ordinal);
            Assert.Equal(true, named["ReadOnly"]);
            Assert.Equal(false, named["Destructive"]);
            Assert.Equal(true, named["Idempotent"]);
            Assert.Equal(false, named["OpenWorld"]);
        });
    }

    [Fact]
    public void No_tool_can_change_who_someone_is_or_what_they_may_do()
    {
        string[] writes = ["create", "add", "remove", "grant", "revoke", "set", "join", "link", "unlink", "enable", "disable", "unlock", "password", "logon", "put"];
        Assert.All(Tools(), t => Assert.DoesNotContain(writes, w => t.Method.Name.StartsWith(w, StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void The_audit_tool_is_only_for_directory_admins()
    {
        var audit = Tools().Single(t => (string)t.Tool.NamedArguments.Single(a => a.MemberName == "Name").TypedValue.Value! == "directory_audit").Method;
        var meta = audit.GetCustomAttributes<McpMetaAttribute>().Single(m => m.Name == "role");
        Assert.Contains(Names.Admin, meta.JsonValue, StringComparison.Ordinal);
    }
}
