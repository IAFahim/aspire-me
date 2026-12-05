using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Platform.Quality;

public sealed class TransplantTests
{
    static readonly List<SourceFile> Core = [.. Sources.All.Where(f => f.IsCore && !f.IsTest)];

    static readonly MetadataReference[] Bcl =
        [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Where(IsBase).Select(p => MetadataReference.CreateFromFile(p))];

    public static TheoryData<string> Files => [.. Core.Select(f => f.Path)];

    [Theory]
    [MemberData(nameof(Files))]
    public void Each_core_file_compiles_with_the_base_library_and_only_the_files_it_names(string path)
    {
        var closure = Closure(Core.Single(f => f.Path == path));
        var compilation = CSharpCompilation.Create("transplant", closure.Select(f => f.Tree), Bcl,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        CSharpGeneratorDriver.Create([JsonGenerator()], parseOptions: (CSharpParseOptions)closure[0].Tree.Options).RunGeneratorsAndUpdateCompilation(compilation, out var generated, out _, TestContext.Current.CancellationToken);
        var errors = generated.GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).ToList();
        Assert.True(errors.Count == 0, string.Join(", ", closure.Select(f => f.Path)) + "\n" + string.Join("\n", errors));
    }

    [Fact]
    public void Core_holds_no_mutable_static_state_and_its_records_are_immutable()
    {
        var types = new[] { typeof(Platform.Core.Errors).Assembly, typeof(PingPong.Core.Game).Assembly, typeof(global::Directory.Core.Names).Assembly, typeof(Office.Core.Staff).Assembly, typeof(Telesales.Core.Sales).Assembly }.SelectMany(a => a.GetTypes()).ToList();
        var mutable = types.SelectMany(t => t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .Where(f => !f.IsInitOnly && !f.IsLiteral && !f.Name.StartsWith('<') && !t.Name.StartsWith('<'))
                .Select(f => t.Name + "." + f.Name))
            .Concat(types.Where(IsValue).SelectMany(t => t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .Where(f => !f.IsInitOnly)
                .Select(f => t.Name + "." + f.Name)))
            .ToList();
        Assert.True(mutable.Count == 0, string.Join("\n", mutable));
    }

    static bool IsValue(Type type) => !type.Name.StartsWith('<') && (type.GetMethod("<Clone>$") is not null || type.IsValueType && !type.IsEnum);

    static bool IsBase(string path) => Path.GetFileName(path) is "System.dll" or "netstandard.dll" or "mscorlib.dll"
        || Path.GetFileName(path).StartsWith("System.", StringComparison.Ordinal);

    static ISourceGenerator JsonGenerator()
    {
        var packs = Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "..", "..", "..", "packs", "Microsoft.NETCore.App.Ref");
        var version = System.IO.Directory.GetDirectories(packs).Order(StringComparer.Ordinal).Last();
        var assembly = Assembly.LoadFrom(Path.Combine(version, "analyzers", "dotnet", "cs", "System.Text.Json.SourceGeneration.dll"));
        return ((IIncrementalGenerator)Activator.CreateInstance(assembly.GetTypes().Single(t => t.Name == "JsonSourceGenerator"))!).AsSourceGenerator();
    }

    static List<SourceFile> Closure(SourceFile start)
    {
        var pool = Core.Where(f => f.Project == start.Project || f.Project == "Platform.Core").ToList();
        var declares = pool.SelectMany(f => Declared(f).Select(name => (name, f))).ToLookup(p => p.name, p => p.f);
        var found = new List<SourceFile> { start };
        for (var i = 0; i < found.Count; i++)
        {
            found.AddRange(Named(found[i]).SelectMany(n => declares[n]).Distinct().Where(f => !found.Contains(f)).ToList());
        }

        return found;
    }

    static IEnumerable<string> Declared(SourceFile file) =>
        file.Tree.GetRoot().DescendantNodes().OfType<BaseTypeDeclarationSyntax>().Select(t => t.Identifier.Text)
            .Concat(file.Tree.GetRoot().DescendantNodes().OfType<DelegateDeclarationSyntax>().Select(d => d.Identifier.Text));

    static HashSet<string> Named(SourceFile file) =>
        [.. file.Tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>().Select(n => n.Identifier.Text)];
}
