namespace Incursa.Generators.CodeFixes;

using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>Offers semantics-preserving repairs for Generator v2 usage diagnostics.</summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(GeneratorV2UsageCodeFixProvider)), Shared]
public sealed class GeneratorV2UsageCodeFixProvider : CodeFixProvider
{
    private const string IncompleteCatalogMatchId = "IGV1004";
    private const string MissingPartialId = "IGV1005";
    private const string ObsoleteV1PatternId = "IGV1006";

    public override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create(
        IncompleteCatalogMatchId, MissingPartialId, ObsoleteV1PatternId);

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null) return;

        foreach (var diagnostic in context.Diagnostics)
        {
            var node = root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true);
            switch (diagnostic.Id)
            {
                case MissingPartialId:
                    var declaration = node.FirstAncestorOrSelf<StructDeclarationSyntax>();
                    if (declaration is not null)
                        context.RegisterCodeFix(CodeAction.Create("Add partial modifier", token => AddPartialAsync(context.Document, declaration, token), "IGV1005.AddPartial"), diagnostic);
                    break;
                case ObsoleteV1PatternId:
                    var memberAccess = node.FirstAncestorOrSelf<MemberAccessExpressionSyntax>();
                    if (memberAccess is not null)
                    {
                        var replacement = string.Equals(memberAccess.Name.Identifier.ValueText, "FromName", System.StringComparison.Ordinal) ? "Parse" : "TryParse";
                        context.RegisterCodeFix(CodeAction.Create($"Use {replacement}", token => RenameMemberAsync(context.Document, memberAccess, replacement, token), "IGV1006.UseV2Parsing"), diagnostic);
                    }
                    break;
                case IncompleteCatalogMatchId:
                    var switchExpression = node.FirstAncestorOrSelf<SwitchExpressionSyntax>() ?? node as SwitchExpressionSyntax;
                    if (switchExpression is not null)
                        context.RegisterCodeFix(CodeAction.Create("Generate missing catalog match arms", token => CompleteSwitchExpressionAsync(context.Document, switchExpression, token), "IGV1004.CompleteCatalogMatch"), diagnostic);
                    else
                    {
                        var switchStatement = node.FirstAncestorOrSelf<SwitchStatementSyntax>() ?? node as SwitchStatementSyntax;
                        if (switchStatement is not null)
                            context.RegisterCodeFix(CodeAction.Create("Add explicit catalog fallback", token => AddDefaultSectionAsync(context.Document, switchStatement, token), "IGV1004.AddFallback"), diagnostic);
                    }
                    break;
            }
        }
    }

    private static async Task<Document> AddPartialAsync(Document document, StructDeclarationSyntax declaration, CancellationToken cancellationToken)
    {
        var root = (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false))!;
        var modifier = SyntaxFactory.Token(SyntaxKind.PartialKeyword).WithTrailingTrivia(SyntaxFactory.Space);
        return document.WithSyntaxRoot(root.ReplaceNode(declaration, declaration.WithModifiers(declaration.Modifiers.Add(modifier))));
    }

    private static async Task<Document> RenameMemberAsync(Document document, MemberAccessExpressionSyntax access, string replacement, CancellationToken cancellationToken)
    {
        var root = (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false))!;
        var identifier = SyntaxFactory.IdentifierName(replacement).WithTriviaFrom(access.Name);
        return document.WithSyntaxRoot(root.ReplaceNode(access, access.WithName(identifier)));
    }

    private static async Task<Document> CompleteSwitchExpressionAsync(Document document, SwitchExpressionSyntax expression, CancellationToken cancellationToken)
    {
        var root = (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false))!;
        var model = (await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false))!;
        var type = model.GetTypeInfo(expression.GoverningExpression, cancellationToken).Type as INamedTypeSymbol;
        if (type is null) return document;

        var typeName = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var valueText = expression.GoverningExpression.WithoutTrivia().ToString();
        var existing = expression.Arms.ToFullString();
        var arms = expression.Arms;
        foreach (var member in type.GetMembers().OfType<IPropertySymbol>()
            .Where(property => property.IsStatic && SymbolEqualityComparer.Default.Equals(property.Type, type))
            .OrderBy(static property => property.Name, System.StringComparer.Ordinal))
        {
            if (existing.IndexOf("." + member.Name, System.StringComparison.Ordinal) >= 0) continue;
            var result = SyntaxFactory.ThrowExpression(SyntaxFactory.ObjectCreationExpression(
                SyntaxFactory.ParseTypeName("global::System.NotImplementedException"),
                SyntaxFactory.ArgumentList(SyntaxFactory.SingletonSeparatedList(
                    SyntaxFactory.Argument(SyntaxFactory.LiteralExpression(
                        SyntaxKind.StringLiteralExpression,
                        SyntaxFactory.Literal($"Handle {member.Name}."))))), null));
            arms = arms.Add(SyntaxFactory.SwitchExpressionArm(
                SyntaxFactory.DiscardPattern(),
                SyntaxFactory.WhenClause(SyntaxFactory.ParseExpression($"{valueText} == {typeName}.{member.Name}")),
                result));
        }

        arms = arms.Add(SyntaxFactory.SwitchExpressionArm(
            SyntaxFactory.DiscardPattern(),
            SyntaxFactory.ThrowExpression(SyntaxFactory.ObjectCreationExpression(
                SyntaxFactory.ParseTypeName("global::System.ArgumentOutOfRangeException"),
                SyntaxFactory.ArgumentList(), null))));
        var updated = expression.WithArms(arms).WithAdditionalAnnotations(Microsoft.CodeAnalysis.Formatting.Formatter.Annotation);
        return document.WithSyntaxRoot(root.ReplaceNode(expression, updated));
    }

    private static async Task<Document> AddDefaultSectionAsync(Document document, SwitchStatementSyntax statement, CancellationToken cancellationToken)
    {
        var root = (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false))!;
        var section = SyntaxFactory.SwitchSection(
            SyntaxFactory.SingletonList<SwitchLabelSyntax>(SyntaxFactory.DefaultSwitchLabel()),
            SyntaxFactory.SingletonList<StatementSyntax>(SyntaxFactory.ThrowStatement(
                SyntaxFactory.ObjectCreationExpression(SyntaxFactory.ParseTypeName("global::System.ArgumentOutOfRangeException"), SyntaxFactory.ArgumentList(), null))));
        var updated = statement.AddSections(section).WithAdditionalAnnotations(Microsoft.CodeAnalysis.Formatting.Formatter.Annotation);
        return document.WithSyntaxRoot(root.ReplaceNode(statement, updated));
    }
}
