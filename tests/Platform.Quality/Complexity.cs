using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Platform.Quality;

public sealed record Measured(SourceFile File, string Member, int Line, int Value);

public static class Complexity
{
    public static int Of(SyntaxNode body) => 1 + body.DescendantNodes(Descend).Sum(Decisions);

    public static IEnumerable<Measured> Members(SourceFile file) =>
        file.Tree.GetRoot().DescendantNodes().Where(IsUnit).Select(node => new Measured(file, NameOf(node), Line(node), Of(node)));

    static bool Descend(SyntaxNode node) => node is not LocalFunctionStatementSyntax;

    static bool IsUnit(SyntaxNode node) => node is BaseMethodDeclarationSyntax or AccessorDeclarationSyntax or LocalFunctionStatementSyntax
        or PropertyDeclarationSyntax { ExpressionBody: not null } or IndexerDeclarationSyntax { ExpressionBody: not null }
        or GlobalStatementSyntax { Parent: CompilationUnitSyntax };

    static int Decisions(SyntaxNode node) => node.Kind() switch
    {
        SyntaxKind.IfStatement or SyntaxKind.ConditionalExpression or SyntaxKind.ForStatement or SyntaxKind.ForEachStatement
            or SyntaxKind.WhileStatement or SyntaxKind.DoStatement or SyntaxKind.CatchClause or SyntaxKind.CaseSwitchLabel
            or SyntaxKind.CasePatternSwitchLabel or SyntaxKind.LogicalAndExpression or SyntaxKind.LogicalOrExpression
            or SyntaxKind.CoalesceExpression or SyntaxKind.CoalesceAssignmentExpression or SyntaxKind.ConditionalAccessExpression
            or SyntaxKind.AndPattern or SyntaxKind.OrPattern => 1,
        SyntaxKind.SwitchExpression => ((SwitchExpressionSyntax)node).Arms.Count - 1,
        _ => 0,
    };

    static int Line(SyntaxNode node) => node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

    static string NameOf(SyntaxNode node) => node switch
    {
        MethodDeclarationSyntax m => Owner(m) + m.Identifier.Text,
        ConstructorDeclarationSyntax c => Owner(c) + "ctor",
        AccessorDeclarationSyntax a => Owner(a) + a.Parent!.Parent switch { PropertyDeclarationSyntax p => p.Identifier.Text, _ => "this" } + "." + a.Keyword.Text,
        LocalFunctionStatementSyntax l => Owner(l) + l.Identifier.Text,
        PropertyDeclarationSyntax p => Owner(p) + p.Identifier.Text,
        GlobalStatementSyntax => "<top-level>",
        _ => Owner(node) + node.Kind(),
    };

    static string Owner(SyntaxNode node) =>
        node.Ancestors().OfType<BaseTypeDeclarationSyntax>().FirstOrDefault() is { } type ? type.Identifier.Text + "." : "";
}
