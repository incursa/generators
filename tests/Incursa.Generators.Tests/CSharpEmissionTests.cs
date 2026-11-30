namespace Incursa.Generators.Tests;

using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using System.Text;
using Shouldly;

public sealed class CSharpEmissionTests
{
    [Theory]
    [InlineData("Value", true)]
    [InlineData("_value2", true)]
    [InlineData("Δelta", true)]
    [InlineData("class", false)]
    [InlineData("required", false)]
    [InlineData("@class", false)]
    [InlineData("two words", false)]
    [InlineData("value/name", false)]
    public void Identifiers_are_validated_before_emission(string value, bool expected)
    {
        CSharpEmission.IsIdentifier(value).ShouldBe(expected);
    }

    [Fact]
    public void String_and_character_literals_round_trip_hostile_text()
    {
        const string value = "quote=\" slash=\\ controls=\0\b\f\n\r\t separators=\u2028\u2029 emoji=😀";
        var expression = (LiteralExpressionSyntax)SyntaxFactory.ParseExpression(CSharpEmission.StringLiteral(value));
        expression.Token.ValueText.ShouldBe(value);

        var character = (LiteralExpressionSyntax)SyntaxFactory.ParseExpression(CSharpEmission.CharacterLiteral('\n'));
        character.Token.Value.ShouldBe('\n');
    }

    [Fact]
    public void Deterministic_fuzz_literals_always_parse_to_the_original_value()
    {
        var random = new Random(1729);
        for (var sample = 0; sample < 500; sample++)
        {
            var characters = new char[random.Next(0, 80)];
            for (var index = 0; index < characters.Length; index++) characters[index] = (char)random.Next(char.MinValue, char.MaxValue + 1);
            var value = new string(characters);
            var expression = (LiteralExpressionSyntax)SyntaxFactory.ParseExpression(CSharpEmission.StringLiteral(value));
            expression.Token.ValueText.ShouldBe(value);
            expression.ContainsDiagnostics.ShouldBeFalse();
        }
    }

    [Fact]
    public void Documentation_and_hint_names_are_safe_and_deterministic()
    {
        CSharpEmission.XmlDocumentationLines("first <tag> & \"quote\"\nsecond", "    ")
            .ShouldBe("first &lt;tag&gt; &amp; \"quote\"\r\n    /// second");

        var first = CSharpEmission.HintName("folder/unsafe name.g.cs");
        var repeated = CSharpEmission.HintName("folder/unsafe name.g.cs");
        var otherFolder = CSharpEmission.HintName("other/unsafe name.g.cs");
        first.ShouldBe(repeated);
        first.ShouldNotBe(otherFolder);
        first.ShouldNotContain("/");
        first.ShouldNotContain("\\");
        first.ShouldEndWith("unsafe_name.g.cs");
    }

    [Fact]
    public void Numeric_literals_are_culture_invariant_and_file_traversal_is_rejected()
    {
        using var culture = new CultureScope("fr-FR");
        CSharpEmission.TryNumericLiteral("1234.50", "decimal", out var literal, out _).ShouldBeTrue();
        literal.ShouldBe("1234.5M");
        Should.Throw<InvalidDataException>(() => CSharpEmission.GeneratedFileName("../escape.g.cs"));
        Should.Throw<InvalidDataException>(() => CSharpEmission.GeneratedFileName("folder\\escape.g.cs"));
    }

    [Fact]
    public void Hostile_string_and_composite_definition_text_still_emits_valid_syntax()
    {
        const string stringDefinition = """
            {
              "name": "EscapedText",
              "namespace": "Fixtures.Safe",
              "regex": "a\\\"; // <&>\\n"
            }
            """;
        var stringSources = new StringBackedTypeSourceGenerator()
            .GenerateFromFiles("hostile.string.json", stringDefinition, TestContext.Current.CancellationToken)!
            .Select(static item => item.source);

        const string compositeDefinition = """
            {
              "name": "EscapedComposite",
              "namespace": "Fixtures.Safe",
              "separator": "\\\"\\\\",
              "bookend": "{\\\"}",
              "parts": [
                { "name": "Text", "type": "string", "isNullable": true, "nullIdentifier": "{none}\\\"" }
              ]
            }
            """;
        var compositeSources = new MultiValueBackedTypeSourceGenerator()
            .GenerateFromFiles("hostile.multi.json", compositeDefinition, TestContext.Current.CancellationToken)!
            .Select(static item => item.source);

        foreach (var source in stringSources.Concat(compositeSources))
        {
            CSharpSyntaxTree.ParseText(source, cancellationToken: TestContext.Current.CancellationToken)
                .GetDiagnostics(TestContext.Current.CancellationToken)
                .Where(static diagnostic => diagnostic.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
                .ShouldBeEmpty();
        }
    }

    [Fact]
    public void Incremental_catalog_delivery_uses_a_valid_deterministic_hint_name()
    {
        const string definition = """
            { "name":"MatrixCode", "namespace":"Fixtures.Matrix", "values": { "Alpha": { "value":"ALPHA" } } }
            """;
        var compilation = CSharpCompilation.Create("HintProbe", references: [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)]);
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: [new StringBackedEnumTypeSourceGenerator().AsSourceGenerator()],
            additionalTexts: [new AdditionalTextValue("MatrixCode.enum.json", definition)]);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out _, out var diagnostics, TestContext.Current.CancellationToken);

        diagnostics.ShouldBeEmpty(string.Join(Environment.NewLine, diagnostics.Select(static item => item.ToString())));
        var generated = driver.GetRunResult().Results.Single().GeneratedSources;
        generated.Count().ShouldBe(3);
        generated.Select(static item => item.HintName).ShouldAllBe(static hint => !hint.Contains('/') && !hint.Contains('\\'));
    }

    private sealed class CultureScope : IDisposable
    {
        private readonly CultureInfo previousCulture = CultureInfo.CurrentCulture;
        private readonly CultureInfo previousUiCulture = CultureInfo.CurrentUICulture;

        public CultureScope(string name)
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(name);
        }

        public void Dispose()
        {
            CultureInfo.CurrentCulture = previousCulture;
            CultureInfo.CurrentUICulture = previousUiCulture;
        }
    }

    private sealed class AdditionalTextValue(string path, string content) : AdditionalText
    {
        public override string Path { get; } = path;

        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(content, Encoding.UTF8);
    }
}
