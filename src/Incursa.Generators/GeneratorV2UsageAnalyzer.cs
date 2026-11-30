namespace Incursa.Generators;

using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

/// <summary>Reports statically detectable misuse of Generator v2 value types.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class GeneratorV2UsageAnalyzer : DiagnosticAnalyzer
{
    public const string InvalidDefaultId = "IGV1001";
    public const string DirectConstructionId = "IGV1002";
    public const string UnsafeImplicitConversionId = "IGV1003";
    public const string IncompleteCatalogMatchId = "IGV1004";
    public const string MissingPartialId = "IGV1005";
    public const string ObsoleteV1PatternId = "IGV1006";

    private const string Category = "Incursa.Generators.Usage";

    private static readonly DiagnosticDescriptor InvalidDefault = Rule(
        InvalidDefaultId, "Do not create an invalid generated value",
        "'{0}' reserves default as an invalid sentinel; use a named value, Create, TryCreate, Parse, or TryParse",
        DiagnosticSeverity.Warning);

    private static readonly DiagnosticDescriptor DirectConstruction = Rule(
        DirectConstructionId, "Do not bypass generated validation",
        "Constructing '{0}' directly bypasses its generated creation and validation contract",
        DiagnosticSeverity.Warning);

    private static readonly DiagnosticDescriptor UnsafeImplicitConversion = Rule(
        UnsafeImplicitConversionId, "Avoid unsafe implicit conversions",
        "Implicit conversion involving generated value '{0}' can bypass validation or hide an invalid default",
        DiagnosticSeverity.Warning);

    private static readonly DiagnosticDescriptor IncompleteCatalogMatch = Rule(
        IncompleteCatalogMatchId, "Catalog match is incomplete",
        "Switch over closed catalog '{0}' is not exhaustive; handle every named value or add an explicit fallback",
        DiagnosticSeverity.Warning);

    private static readonly DiagnosticDescriptor MissingPartial = Rule(
        MissingPartialId, "Generated type extensions must be partial",
        "Declaration extending generated type '{0}' must include the partial modifier",
        DiagnosticSeverity.Error);

    private static readonly DiagnosticDescriptor ObsoleteV1Pattern = Rule(
        ObsoleteV1PatternId, "Use Generator v2 parsing APIs",
        "'{0}' is a legacy Generator v1 parsing API; use '{1}'",
        DiagnosticSeverity.Warning);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(
        InvalidDefault, DirectConstruction, UnsafeImplicitConversion, IncompleteCatalogMatch, MissingPartial, ObsoleteV1Pattern);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeDefault, SyntaxKind.DefaultExpression, SyntaxKind.DefaultLiteralExpression);
        context.RegisterSyntaxNodeAction(AnalyzeConstruction, SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression);
        context.RegisterSyntaxNodeAction(AnalyzeConversion, SyntaxKind.ConversionOperatorDeclaration);
        context.RegisterSyntaxNodeAction(AnalyzeSwitch, SyntaxKind.SwitchExpression, SyntaxKind.SwitchStatement);
        context.RegisterSyntaxNodeAction(AnalyzeTypeDeclaration, SyntaxKind.StructDeclaration);
        context.RegisterSyntaxNodeAction(AnalyzeInvocation, SyntaxKind.InvocationExpression);
    }

    private static void AnalyzeDefault(SyntaxNodeAnalysisContext context)
    {
        var type = context.SemanticModel.GetTypeInfo(context.Node, context.CancellationToken).ConvertedType as INamedTypeSymbol;
        if (IsV2Type(type))
            context.ReportDiagnostic(Diagnostic.Create(InvalidDefault, context.Node.GetLocation(), type!.Name));
    }

    private static void AnalyzeConstruction(SyntaxNodeAnalysisContext context)
    {
        var type = context.SemanticModel.GetTypeInfo(context.Node, context.CancellationToken).Type as INamedTypeSymbol;
        if (!IsV2Type(type)) return;

        var arguments = context.Node switch
        {
            ObjectCreationExpressionSyntax explicitCreation => explicitCreation.ArgumentList?.Arguments.Count ?? 0,
            ImplicitObjectCreationExpressionSyntax implicitCreation => implicitCreation.ArgumentList.Arguments.Count,
            _ => -1,
        };
        if (arguments == 0)
            context.ReportDiagnostic(Diagnostic.Create(DirectConstruction, context.Node.GetLocation(), type!.Name));
    }

    private static void AnalyzeConversion(SyntaxNodeAnalysisContext context)
    {
        var declaration = (ConversionOperatorDeclarationSyntax)context.Node;
        if (!declaration.ImplicitOrExplicitKeyword.IsKind(SyntaxKind.ImplicitKeyword)) return;
        if (context.SemanticModel.GetDeclaredSymbol(declaration, context.CancellationToken) is not IMethodSymbol method) return;

        var generated = IsV2Type(method.ReturnType as INamedTypeSymbol)
            ? method.ReturnType as INamedTypeSymbol
            : method.Parameters.Select(static p => p.Type).OfType<INamedTypeSymbol>().FirstOrDefault(IsV2Type);
        if (generated is not null)
            context.ReportDiagnostic(Diagnostic.Create(UnsafeImplicitConversion, declaration.ImplicitOrExplicitKeyword.GetLocation(), generated.Name));
    }

    private static void AnalyzeSwitch(SyntaxNodeAnalysisContext context)
    {
        ExpressionSyntax expression;
        bool hasFallback;
        if (context.Node is SwitchExpressionSyntax switchExpression)
        {
            expression = switchExpression.GoverningExpression;
            hasFallback = switchExpression.Arms.Any(static arm => arm.Pattern is DiscardPatternSyntax && arm.WhenClause is null);
        }
        else
        {
            var statement = (SwitchStatementSyntax)context.Node;
            expression = statement.Expression;
            hasFallback = statement.Sections.SelectMany(static section => section.Labels).Any(static label => label.IsKind(SyntaxKind.DefaultSwitchLabel));
        }

        var type = context.SemanticModel.GetTypeInfo(expression, context.CancellationToken).Type as INamedTypeSymbol;
        if (IsCatalog(type) && !hasFallback)
            context.ReportDiagnostic(Diagnostic.Create(IncompleteCatalogMatch, context.Node.GetLocation(), type!.Name));
    }

    private static void AnalyzeTypeDeclaration(SyntaxNodeAnalysisContext context)
    {
        var declaration = (StructDeclarationSyntax)context.Node;
        if (declaration.Modifiers.Any(SyntaxKind.PartialKeyword)) return;
        if (context.SemanticModel.GetDeclaredSymbol(declaration, context.CancellationToken) is not INamedTypeSymbol type || !IsV2Type(type)) return;
        if (type.DeclaringSyntaxReferences.Length > 1)
            context.ReportDiagnostic(Diagnostic.Create(MissingPartial, declaration.Identifier.GetLocation(), type.Name));
    }

    private static void AnalyzeInvocation(SyntaxNodeAnalysisContext context)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        if (context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol is not IMethodSymbol method) return;
        if (!IsLegacyV1Type(method.ContainingType)) return;
        var replacement = method.Name switch { "FromName" => "Parse", "TryFromName" => "TryParse", _ => null };
        if (replacement is not null)
            context.ReportDiagnostic(Diagnostic.Create(ObsoleteV1Pattern, invocation.Expression.GetLocation(), method.Name, replacement));
    }

    internal static bool IsV2Type(INamedTypeSymbol? type) => type?.GetAttributes().Any(static attribute =>
        string.Equals(attribute.AttributeClass?.ToDisplayString(), "System.CodeDom.Compiler.GeneratedCodeAttribute", StringComparison.Ordinal)
        && attribute.ConstructorArguments.Length == 2
        && string.Equals(attribute.ConstructorArguments[0].Value as string, "Incursa.Generators", StringComparison.Ordinal)
        && (attribute.ConstructorArguments[1].Value as string)?.StartsWith("2.", StringComparison.Ordinal) == true) == true;

    private static bool IsCatalog(INamedTypeSymbol? type) => IsV2Type(type)
        && type!.GetMembers("AllValues").OfType<IPropertySymbol>().Any(static property => property.IsStatic)
        && type.GetMembers("Map").OfType<IMethodSymbol>().Any();

    private static bool IsLegacyV1Type(INamedTypeSymbol type) => type.GetAttributes().Any(static attribute =>
        string.Equals(attribute.AttributeClass?.ToDisplayString(), "System.CodeDom.Compiler.GeneratedCodeAttribute", StringComparison.Ordinal)
        && attribute.ConstructorArguments.Length == 2
        && string.Equals(attribute.ConstructorArguments[0].Value as string, "StringBackedEnumGenerator", StringComparison.Ordinal));

    private static DiagnosticDescriptor Rule(string id, string title, string message, DiagnosticSeverity severity) =>
        new(id, title, message, Category, severity, isEnabledByDefault: true,
            description: "See docs/guides/analyzers-and-code-fixes.md for safe generated-value usage and suppression guidance.",
            helpLinkUri: $"https://github.com/incursa/generators/blob/main/docs/guides/analyzers-and-code-fixes.md#{id.ToLowerInvariant()}");
}
