namespace Incursa.Generators.Tests;

#pragma warning disable MA0002
#pragma warning disable MA0004
#pragma warning disable MA0006
#pragma warning disable xUnit1051

using System.Collections.Immutable;
using Incursa.Generators.CodeFixes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

public sealed class GeneratorV2UsageAnalyzerTests
{
    private const string GeneratedCatalog = """
        namespace Demo;
        [global::System.CodeDom.Compiler.GeneratedCode("Incursa.Generators", "2.0")]
        public readonly partial struct Status
        {
            public static Status Open { get; }
            public static Status Closed { get; }
            public static global::System.Collections.Generic.IReadOnlyList<Status> AllValues => throw null!;
            public T Map<T>() => throw null!;
            public static Status Parse(string value) => throw null!;
        }
        """;

    [Fact]
    public async Task Reports_invalid_default_direct_construction_implicit_conversion_and_incomplete_match()
    {
        const string consumer = """
            namespace Demo;
            public readonly partial struct Status
            {
                public static implicit operator Status(string value) => Parse(value);
            }
            public static class Consumer
            {
                public static int Use(Status value)
                {
                    Status invalid = default;
                    Status bypass = new Status();
                    return value switch { _ when value == Status.Open => 1 };
                }
            }
            """;

        var diagnostics = await AnalyzeAsync(GeneratedCatalog, consumer);
        diagnostics.Select(static diagnostic => diagnostic.Id).OrderBy(static id => id).ShouldBe([
            "IGV1001", "IGV1002", "IGV1003", "IGV1004"]);
        diagnostics.ShouldAllBe(static diagnostic => diagnostic.Location.IsInSource);
    }

    [Fact]
    public async Task Explicit_fallback_and_generated_source_are_not_reported()
    {
        const string consumer = """
            namespace Demo;
            public static class Consumer
            {
                public static int Use(Status value) => value switch
                {
                    _ when value == Status.Open => 1,
                    _ => 0,
                };
            }
            """;
        (await AnalyzeAsync(GeneratedCatalog, consumer)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Reports_legacy_v1_parse_pattern()
    {
        const string legacy = """
            namespace Demo;
            [global::System.CodeDom.Compiler.GeneratedCode("StringBackedEnumGenerator", "1.0.0")]
            public readonly struct Legacy
            {
                public static Legacy FromName(string value) => default;
                public static bool TryFromName(string value, out Legacy result) { result = default; return true; }
            }
            public static class Consumer { public static Legacy Use() => Legacy.FromName("A"); }
            """;
        var diagnostic = (await AnalyzeAsync(legacy)).ShouldHaveSingleItem();
        diagnostic.Id.ShouldBe("IGV1006");
    }

    [Fact]
    public async Task Code_fix_adds_partial_modifier()
    {
        const string source = "namespace Demo; public readonly struct Status { }";
        var diagnostic = Diagnostic.Create(
            new DiagnosticDescriptor("IGV1005", "title", "message", "test", DiagnosticSeverity.Error, true),
            CSharpSyntaxTree.ParseText(source).GetRoot().DescendantTokens().Single(token => token.ValueText == "Status").GetLocation());
        var changed = await ApplyFixAsync(source, diagnostic);
        changed.ShouldContain("partial struct Status");
    }

    [Fact]
    public async Task Code_fix_migrates_simple_v1_parse_call()
    {
        const string source = "namespace Demo; public static class C { public static void M() { Legacy.FromName(\"A\"); } }";
        var tree = CSharpSyntaxTree.ParseText(source);
        var location = tree.GetRoot().DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax>().Single().GetLocation();
        var diagnostic = Diagnostic.Create(
            new DiagnosticDescriptor("IGV1006", "title", "message", "test", DiagnosticSeverity.Warning, true), location);
        var changed = await ApplyFixAsync(source, diagnostic);
        changed.ShouldContain("Legacy.Parse(\"A\")");
    }

    [Fact]
    public async Task Code_fix_generates_named_catalog_arms_and_explicit_fallback()
    {
        const string source = """
            namespace Demo;
            [global::System.CodeDom.Compiler.GeneratedCode("Incursa.Generators", "2.0")]
            public readonly partial struct Status
            {
                public static Status Open { get; }
                public static Status Closed { get; }
                public static global::System.Collections.Generic.IReadOnlyList<Status> AllValues => throw null!;
                public T Map<T>() => throw null!;
            }
            public static class C { public static int M(Status value) => value switch { }; }
            """;
        var tree = CSharpSyntaxTree.ParseText(source);
        var location = tree.GetRoot().DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.SwitchExpressionSyntax>().Single().GetLocation();
        var diagnostic = Diagnostic.Create(
            new DiagnosticDescriptor("IGV1004", "title", "message", "test", DiagnosticSeverity.Warning, true), location);
        var changed = await ApplyFixAsync(source, diagnostic);
        changed.ShouldContain("Status.Closed");
        changed.ShouldContain("Status.Open");
        changed.ShouldContain("ArgumentOutOfRangeException");
    }

    private static async Task<ImmutableArray<Diagnostic>> AnalyzeAsync(params string[] sources)
    {
        var compilation = CSharpCompilation.Create(
            "AnalyzerProbe",
            sources.Select(static source => CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Preview))),
            PlatformReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        return await compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new GeneratorV2UsageAnalyzer())).GetAnalyzerDiagnosticsAsync();
    }

    private static async Task<string> ApplyFixAsync(string source, Diagnostic diagnostic)
    {
        using var workspace = new AdhocWorkspace();
        var project = workspace.AddProject("FixProbe", LanguageNames.CSharp)
            .WithParseOptions(new CSharpParseOptions(LanguageVersion.Preview))
            .WithCompilationOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
            .AddMetadataReferences(PlatformReferences());
        var document = workspace.AddDocument(project.Id, "Probe.cs", SourceText.From(source));
        var actions = new List<CodeAction>();
        var provider = new GeneratorV2UsageCodeFixProvider();
        await provider.RegisterCodeFixesAsync(new CodeFixContext(document, diagnostic, (action, _) => actions.Add(action), CancellationToken.None));
        var action = actions.ShouldHaveSingleItem();
        var operations = await action.GetOperationsAsync(CancellationToken.None);
        var changed = operations.OfType<ApplyChangesOperation>().ShouldHaveSingleItem().ChangedSolution.GetDocument(document.Id)!;
        return (await changed.GetTextAsync()).ToString();
    }

    private static IEnumerable<MetadataReference> PlatformReferences() =>
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(static path => MetadataReference.CreateFromFile(path));
}
