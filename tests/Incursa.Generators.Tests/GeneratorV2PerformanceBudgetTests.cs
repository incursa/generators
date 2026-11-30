namespace Incursa.Generators.Tests;

using System.Collections.Immutable;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Incursa.Generators.Engine;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

[Trait("Category", "ExtendedTest")]
public sealed class GeneratorV2PerformanceBudgetTests(ITestOutputHelper output)
{
    private static readonly MetadataReference[] PlatformReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
        .Split(Path.PathSeparator)
        .Select(static path => MetadataReference.CreateFromFile(path))
        .ToArray();

    [Fact]
    public void Catalog_generation_and_downstream_compilation_stay_within_versioned_budgets()
    {
        var budgets = LoadBudgets();
        foreach (var budget in budgets.CatalogScenarios)
        {
            var definition = CreateCatalogDefinition(budget.Name, budget.Members, budget.Metadata);
            var inputBytes = Encoding.UTF8.GetByteCount(definition);
            inputBytes.ShouldBeLessThanOrEqualTo(budget.MaxDefinitionBytes, $"{budget.Name} definition budget");

            _ = GenerateCatalog(definition);
            var before = GC.GetAllocatedBytesForCurrentThread();
            var cpuStart = Process.GetCurrentProcess().TotalProcessorTime;
            var wall = Stopwatch.StartNew();
            var generated = GenerateCatalog(definition);
            wall.Stop();
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            var cpu = Process.GetCurrentProcess().TotalProcessorTime - cpuStart;
            var outputBytes = Encoding.UTF8.GetByteCount(generated);
            outputBytes.ShouldBeLessThanOrEqualTo(budget.MaxOutputBytes, $"{budget.Name} output budget");
            allocated.ShouldBeLessThanOrEqualTo(budget.MaxAllocatedBytes, $"{budget.Name} allocation budget");

            var compilation = CSharpCompilation.Create(
                "Performance_" + budget.Name.Replace('-', '_'),
                [CSharpSyntaxTree.ParseText(generated, new CSharpParseOptions(LanguageVersion.Latest), cancellationToken: TestContext.Current.CancellationToken)],
                PlatformReferences,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release));
            using var pe = new MemoryStream();
            var emit = compilation.Emit(pe, cancellationToken: TestContext.Current.CancellationToken);
            emit.Success.ShouldBeTrue(string.Join(Environment.NewLine, emit.Diagnostics));
            pe.Length.ShouldBeLessThanOrEqualTo(budget.MaxPeBytes, $"{budget.Name} downstream PE budget");

            generated.Contains("public void Switch(", StringComparison.Ordinal).ShouldBe(budget.ExhaustiveMatching);
            output.WriteLine(JsonSerializer.Serialize(new
            {
                scenario = budget.Name,
                budgetVersion = budgets.Version,
                budget.Members,
                budget.Metadata,
                inputBytes,
                outputBytes,
                allocatedBytes = allocated,
                peBytes = pe.Length,
                cpuMilliseconds = cpu.TotalMilliseconds,
                wallMilliseconds = wall.Elapsed.TotalMilliseconds,
                exhaustiveMatching = budget.ExhaustiveMatching,
            }));
        }
    }

    [Fact]
    public void No_op_and_single_definition_edit_have_bounded_incremental_effects()
    {
        var budgets = LoadBudgets();
        _ = new CSharpAtomicValueBackend(); // Load the analyzer's sibling backend into the test host load context.
        var first = new TextInput("first.atomic.json", Atomic("Fixtures.Performance.First", "int32"));
        var second = new TextInput("second.atomic.json", Atomic("Fixtures.Performance.Second", "int32"));
        var compilation = CSharpCompilation.Create(
            "IncrementalBudget",
            references: PlatformReferences,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var driverOptions = new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true);
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new AtomicValueSourceGenerator().AsSourceGenerator()],
            [first, second],
            CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest),
            optionsProvider: null,
            driverOptions);

        driver = Run(driver, compilation);
        var cold = Sources(driver);
        output.WriteLine(JsonSerializer.Serialize(new
        {
            coldDiagnostics = driver.GetRunResult().Diagnostics.Select(static item => item.ToString()).ToArray(),
            trackedSteps = driver.GetRunResult().Results.Single().TrackedSteps.Keys.OrderBy(static item => item, StringComparer.Ordinal).ToArray(),
        }));
        driver = Run(driver, compilation);
        var noOpResult = driver.GetRunResult().Results.Single();
        var noOp = Sources(driver);
        noOp.ShouldBe(cold);
        var noOpModified = TrackedReasons(noOpResult).Count(static reason => reason is IncrementalStepRunReason.Modified or IncrementalStepRunReason.New);
        noOpModified.ShouldBeLessThanOrEqualTo(budgets.Incremental.MaxNoOpModifiedBatchOutputs);

        var changed = new TextInput(first.Path, Atomic("Fixtures.Performance.First", "int64"));
        driver = Run(driver.ReplaceAdditionalText(first, changed), compilation);
        var edited = Sources(driver);
        var changedArtifacts = cold.Keys.Union(edited.Keys, StringComparer.Ordinal)
            .Count(key => !cold.TryGetValue(key, out var left) || !edited.TryGetValue(key, out var right) || !string.Equals(left, right, StringComparison.Ordinal));
        output.WriteLine(JsonSerializer.Serialize(new
        {
            coldArtifacts = cold.Keys.OrderBy(static item => item, StringComparer.Ordinal).ToArray(),
            editedArtifacts = edited.Keys.OrderBy(static item => item, StringComparer.Ordinal).ToArray(),
            changedArtifacts,
            editTrackedReasons = TrackedReasons(driver.GetRunResult().Results.Single()).Select(static item => item.ToString()).ToArray(),
        }));
        changedArtifacts.ShouldBeLessThanOrEqualTo(budgets.Incremental.MaxSingleEditChangedArtifacts);
        changedArtifacts.ShouldBe(1);

        output.WriteLine(JsonSerializer.Serialize(new
        {
            scenario = "incremental",
            budgetVersion = budgets.Version,
            coldArtifacts = cold.Count,
            noOpModifiedBatchOutputs = noOpModified,
            singleEditChangedArtifacts = changedArtifacts,
            editTrackedReasons = TrackedReasons(driver.GetRunResult().Results.Single()).Select(static item => item.ToString()).ToArray(),
        }));
    }

    [Fact]
    public void Representative_legacy_dto_and_multi_value_outputs_stay_bounded()
    {
        var budgets = LoadBudgets().AdjacentScenarios.ToDictionary(static item => item.Name, StringComparer.Ordinal);
        const string dto = """
            {"name":"BudgetDto","namespace":"Fixtures.Performance","properties":[{"name":"Code","type":"string","required":true},{"name":"Count","type":"int","required":true}]}
            """;
        const string multi = """
            {"name":"BudgetKey","namespace":"Fixtures.Performance","separator":":","parts":[{"name":"Code","type":"string"},{"name":"Sequence","type":"int"}]}
            """;
        var dtoOutput = new DtoEntitySourceGenerator().GenerateFromFiles("Budget.dto.json", dto, TestContext.Current.CancellationToken)!.Sum(static item => Encoding.UTF8.GetByteCount(item.source));
        var multiOutput = new MultiValueBackedTypeSourceGenerator().GenerateFromFiles("Budget.multi.json", multi, TestContext.Current.CancellationToken)!.Sum(static item => Encoding.UTF8.GetByteCount(item.source));
        dtoOutput.ShouldBeLessThanOrEqualTo(budgets["representative-dto"].MaxOutputBytes);
        multiOutput.ShouldBeLessThanOrEqualTo(budgets["representative-multi-value"].MaxOutputBytes);
        output.WriteLine(JsonSerializer.Serialize(new { scenario = "adjacent", dtoOutputBytes = dtoOutput, multiValueOutputBytes = multiOutput }));
    }

    private static PerformanceBudgets LoadBudgets() => JsonSerializer.Deserialize<PerformanceBudgets>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "GeneratorV2PerformanceBudgets.json")),
        new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

    private static string GenerateCatalog(string definition)
    {
        var engine = new DeterministicGenerationEngine<SemanticIrModel>(new SemanticIrFrontend(), new CSharpCatalogValueBackend());
        var result = engine.Generate(new GenerationRequest(new DefinitionBatch([new DefinitionInput("budget.catalog.json", definition)])), TestContext.Current.CancellationToken);
        result.Success.ShouldBeTrue(string.Join(Environment.NewLine, result.Diagnostics.Select(static item => item.Message)));
        return result.Artifacts.Single().Content;
    }

    private static string CreateCatalogDefinition(string name, int members, bool metadata)
    {
        var values = string.Join(",", Enumerable.Range(0, members).Select(index => metadata
            ? $"\"Value{index:D4}\":{{\"identity\":\"V{index:D4}\",\"properties\":{{\"code\":{index},\"enabled\":true}}}}"
            : $"\"Value{index:D4}\":{{\"identity\":\"V{index:D4}\"}}"));
        var metadataShape = metadata ? "\"metadata\":{\"code\":{\"type\":\"int32\",\"required\":true},\"enabled\":{\"type\":\"boolean\",\"required\":true}}," : string.Empty;
        return $"{{\"schemaVersion\":\"2.0\",\"family\":\"catalog\",\"id\":\"Fixtures.Performance.{name.Replace('-', '_')}\",{metadataShape}\"values\":{{{values}}}}}";
    }

    private static string Atomic(string id, string storage) => $"{{\"schemaVersion\":\"2.0\",\"family\":\"atomic\",\"id\":\"{id}\",\"storage\":\"{storage}\"}}";

    private static Dictionary<string, string> Sources(GeneratorDriver driver) => driver.GetRunResult().Results.Single().GeneratedSources
        .ToDictionary(static item => item.HintName, static item => item.SourceText.ToString(), StringComparer.Ordinal);

    private static GeneratorDriver Run(GeneratorDriver driver, CSharpCompilation compilation) =>
        driver.RunGeneratorsAndUpdateCompilation(compilation, out _, out _, TestContext.Current.CancellationToken);

    private static IEnumerable<IncrementalStepRunReason> TrackedReasons(GeneratorRunResult result) =>
        result.TrackedSteps.Values.SelectMany(static steps => steps).SelectMany(static step => step.Outputs).Select(static output => output.Reason);

    private sealed class TextInput(string path, string content) : AdditionalText
    {
        public override string Path { get; } = path;
        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(content, Encoding.UTF8);
    }

    private sealed record PerformanceBudgets(int Version, CatalogBudget[] CatalogScenarios, AdjacentBudget[] AdjacentScenarios, IncrementalBudget Incremental);
    private sealed record CatalogBudget(string Name, int Members, bool Metadata, bool ExhaustiveMatching, int MaxDefinitionBytes, int MaxOutputBytes, long MaxAllocatedBytes, int MaxPeBytes);
    private sealed record AdjacentBudget(string Name, int MaxOutputBytes);
    private sealed record IncrementalBudget(int MaxNoOpModifiedBatchOutputs, int MaxSingleEditChangedArtifacts);
}
