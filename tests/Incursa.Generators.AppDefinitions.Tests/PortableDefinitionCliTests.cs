namespace Incursa.Generators.AppDefinitions.Tests;

using System.Text.Json;
using Incursa.Generators.AppDefinitions.Tests.Fixtures;
using Incursa.Generators.Tool.Console;

public sealed class PortableDefinitionCliTests
{
    [Fact]
    public async Task Validate_and_explain_use_the_shared_semantic_pipeline_deterministically()
    {
        using var workspace = new TestWorkspace();
        var path = workspace.WriteFile("PortableCode.catalog.json", """
            {"schemaVersion":"2.0","family":"catalog","id":"Fixtures.PortableCode","values":{"A":{"identity":"A"}}}
            """);

        var validation = await Run("validate", "--input", path);
        validation.ExitCode.ShouldBe(0, validation.Stderr);
        validation.Stdout.ShouldContain("Validated 1 portable definition(s); schema/IR 2.0.");
        validation.Stdout.ShouldContain("Input hash:");
        validation.Stderr.ShouldBeEmpty();

        var first = await Run("explain", "--input", workspace.RootPath);
        var second = await Run("explain", "--input", workspace.RootPath);
        first.ExitCode.ShouldBe(0, first.Stderr);
        first.Stdout.ShouldBe(second.Stdout);
        first.Stdout.ShouldContain("profile: catalog.standard@2.0");
        first.Stdout.ShouldContain("parsing.parse=true");
    }

    [Fact]
    public async Task Validate_reports_the_same_stable_source_diagnostic_as_build_time()
    {
        using var workspace = new TestWorkspace();
        var path = workspace.WriteFile("Broken.atomic.json", """
            {"schemaVersion":"2.0","family":"atomic","storage":"string"}
            """);

        var result = await Run("validate", "--input", path);

        result.ExitCode.ShouldBe(1);
        result.Stderr.ShouldContain("Broken.atomic.json");
        result.Stderr.ShouldContain("error GENV2106:");
        result.Stdout.ShouldBeEmpty();
    }

    [Fact]
    public async Task Catalog_migration_preserves_identities_metadata_parsing_and_is_idempotent()
    {
        using var workspace = new TestWorkspace();
        var input = workspace.WriteFile("Currency.enum.json", """
            {
              "name":"CurrencyCode","namespace":"Fixtures","defaultBehavior":"invalid",
              "propertyStorage":"catalog","stringComparison":"ordinalIgnoreCase","trimInput":true,
              "properties":{"MinorUnit":{"type":"int","required":true}},
              "values":{"USD":{"value":"USD","display":"US Dollar","properties":{"MinorUnit":2}},"Credits":{"value":"incursa:CREDITS","properties":{"MinorUnit":2}}}
            }
            """);
        var output = Path.Combine(workspace.RootPath, "Currency.catalog.json");

        var first = await Run("migrate", "--input", input, "--output", output);
        first.ExitCode.ShouldBe(0, first.Stderr);
        var content = File.ReadAllText(output);
        using var document = JsonDocument.Parse(content);
        var root = document.RootElement;
        root.GetProperty("id").GetString().ShouldBe("Fixtures.CurrencyCode");
        root.GetProperty("defaultBehavior").GetString().ShouldBe("invalid");
        root.GetProperty("parsing").GetProperty("trim").GetBoolean().ShouldBeTrue();
        root.GetProperty("metadata").GetProperty("MinorUnit").GetProperty("type").GetString().ShouldBe("int32");
        root.GetProperty("values").GetProperty("Credits").GetProperty("identity").GetString().ShouldBe("incursa:CREDITS");

        var second = await Run("migrate", "--input", input, "--output", output);
        second.ExitCode.ShouldBe(0, second.Stderr);
        second.Stdout.ShouldContain("already current");
        File.ReadAllText(output).ShouldBe(content);

        File.WriteAllText(output, "different");
        var protectedResult = await Run("migrate", "--input", input, "--output", output);
        protectedResult.ExitCode.ShouldBe(1);
        File.ReadAllText(output).ShouldBe("different");
        var forced = await Run("migrate", "--input", input, "--output", output, "--force");
        forced.ExitCode.ShouldBe(0, forced.Stderr);
        File.ReadAllText(output).ShouldBe(content);
    }

    [Theory]
    [InlineData("Priority.number_enum.json", "Priority.catalog.json", "{\"name\":\"Priority\",\"namespace\":\"Fixtures\",\"type\":\"int\",\"values\":{\"Low\":{\"value\":1},\"High\":{\"value\":2}}}", "\"storage\": \"int32\"")]
    [InlineData("Customer.guid.json", "Customer.atomic.json", "{\"name\":\"CustomerId\",\"namespace\":\"Fixtures\",\"defaultFormat\":true}", "\"storage\": \"guid\"")]
    [InlineData("Code.string.json", "Code.atomic.json", "{\"name\":\"Code\",\"namespace\":\"Fixtures\"}", "(?=[\\\\s\\\\S]*\\\\S)")]
    [InlineData("Pair.multi.json", "Pair.composite.json", "{\"name\":\"Pair\",\"namespace\":\"Fixtures\",\"separator\":\"|\",\"parts\":[{\"name\":\"left\",\"type\":\"string\"},{\"name\":\"right\",\"type\":\"int\"}]}", "\"family\": \"composite\"")]
    public async Task Bounded_simple_migrations_emit_valid_v2_definitions(string inputName, string outputName, string legacy, string expected)
    {
        using var workspace = new TestWorkspace();
        var input = workspace.WriteFile(inputName, legacy);
        var output = Path.Combine(workspace.RootPath, outputName);

        var migration = await Run("migrate", "--input", input, "--output", output);
        migration.ExitCode.ShouldBe(0, migration.Stderr);
        File.ReadAllText(output).ShouldContain(expected);
        var validation = await Run("validate", "--input", output);
        validation.ExitCode.ShouldBe(0, validation.Stderr);
    }

    [Theory]
    [InlineData("Unsafe.guid.json", "Unsafe.atomic.json", "{\"name\":\"UnsafeId\",\"namespace\":\"Fixtures\"}", "canonical D format")]
    [InlineData("Pattern.string.json", "Pattern.atomic.json", "{\"name\":\"Pattern\",\"namespace\":\"Fixtures\",\"regex\":\"[A-Z]+\"}", "migrate it manually")]
    [InlineData("Rich.multi.json", "Rich.composite.json", "{\"name\":\"Rich\",\"namespace\":\"Fixtures\",\"parts\":[{\"name\":\"x\",\"type\":\"string\",\"isNullable\":true}]}", "manual review")]
    public async Task Unsafe_migrations_fail_without_writing(string inputName, string outputName, string legacy, string expected)
    {
        using var workspace = new TestWorkspace();
        var input = workspace.WriteFile(inputName, legacy);
        var output = Path.Combine(workspace.RootPath, outputName);

        var result = await Run("migrate", "--input", input, "--output", output);

        result.ExitCode.ShouldBe(1);
        result.Stderr.ShouldContain("CLI2001");
        result.Stderr.ShouldContain(expected);
        File.Exists(output).ShouldBeFalse();
    }

    [Fact]
    public async Task Exit_codes_preserve_success_operation_failure_and_usage_error_contract()
    {
        using var workspace = new TestWorkspace();
        (await Run("migrate", "--input", "missing")).ExitCode.ShouldBe(2);
        (await Run("validate", "--input", workspace.RootPath)).ExitCode.ShouldBe(1);
        (await Run("--help")).ExitCode.ShouldBe(0);
        var help = await Run("explain", "--help");
        help.ExitCode.ShouldBe(0);
        help.Stderr.ShouldBeEmpty();
        help.Stdout.ShouldContain("migrate --input");
    }

    [Fact]
    public async Task Legacy_generate_check_drift_remains_exit_code_one()
    {
        using var workspace = new TestWorkspace();
        workspace.CopyDirectory(TestWorkspace.GetTestDataPath("HappyPath", "Source"));
        var config = Path.Combine(workspace.RootPath, "app-definitions.json");
        var write = await Run("generate", "--config", config, "--write");
        write.ExitCode.ShouldBe(0, write.Stderr);
        File.AppendAllText(Path.Combine(workspace.RootPath, "generated", "contracts", "Customer", "CustomerListContracts.g.cs"), "// drift\n");

        var check = await Run("generate", "--config", config, "--check");

        check.ExitCode.ShouldBe(1);
        check.Stderr.ShouldContain("APPDEF035");
    }

    [Fact]
    public async Task Portable_generate_write_and_check_materialize_all_families_with_a_pinned_manifest()
    {
        using var workspace = new TestWorkspace();
        WritePortableDefinitions(workspace);
        var output = Path.Combine(workspace.RootPath, "generated");

        var write = await Run("generate", "--input", workspace.RootPath, "--output", output, "--write");
        write.ExitCode.ShouldBe(0, write.Stderr);
        Directory.EnumerateFiles(output, "*.g.cs", SearchOption.AllDirectories).Count().ShouldBe(3);
        var source = File.ReadAllText(Path.Combine(output, "Fixtures", "PortableCode.catalog.g.cs"));
        source.ShouldContain("Definition: Fixtures.PortableCode; Source: PortableCode.catalog.json");
        source.ShouldContain("Schema: 2.0; IR: 2.0");
        source.ShouldContain("Backend: csharp.portable@2.0");
        source.ShouldContain("Payload-SHA256:");

        var manifestText = File.ReadAllText(Path.Combine(output, ".incursa-generation.manifest.json"));
        using var manifest = JsonDocument.Parse(manifestText);
        manifest.RootElement.GetProperty("Version").GetInt32().ShouldBe(2);
        manifest.RootElement.GetProperty("Inputs").GetArrayLength().ShouldBe(3);
        manifest.RootElement.GetProperty("Definitions").GetArrayLength().ShouldBe(3);
        manifest.RootElement.GetProperty("Artifacts").GetArrayLength().ShouldBe(3);
        manifestText.ShouldNotContain(workspace.RootPath, Case.Insensitive);
        manifestText.ShouldNotContain("timestamp", Case.Insensitive);

        var check = await Run("generate", "--input", workspace.RootPath, "--output", output, "--check");
        check.ExitCode.ShouldBe(0, check.Stderr);
        check.Stdout.ShouldContain("Checked 3 artifact(s)");
    }

    [Fact]
    public async Task Portable_generate_can_select_the_typescript_javascript_backend_and_track_both_artifacts()
    {
        using var workspace = new TestWorkspace();
        WritePortableDefinitions(workspace);
        var output = Path.Combine(workspace.RootPath, "generated");

        var write = await Run("generate", "--input", workspace.RootPath, "--output", output, "--write", "--backend", "typescript-javascript");

        write.ExitCode.ShouldBe(0, write.Stderr);
        Directory.EnumerateFiles(output, "*.g.mjs", SearchOption.AllDirectories).Count().ShouldBe(3);
        Directory.EnumerateFiles(output, "*.g.d.mts", SearchOption.AllDirectories).Count().ShouldBe(3);
        File.ReadAllText(Path.Combine(output, "Fixtures", "PortableCode.catalog.g.mjs"))
            .ShouldContain("Backend: typescript-javascript.es2022@2.0");

        var check = await Run("generate", "--input", workspace.RootPath, "--output", output, "--check", "--backend", "typescript-javascript");
        check.ExitCode.ShouldBe(0, check.Stderr);
        check.Stdout.ShouldContain("Checked 6 artifact(s)");

        File.WriteAllText(Path.Combine(output, "unexpected.g.mjs"), "// <auto-generated />\n// Incursa Generator v2 materialized source. Do not edit.\n");
        var drift = await Run("generate", "--input", workspace.RootPath, "--output", output, "--check", "--backend", "typescript-javascript");
        drift.ExitCode.ShouldBe(1);
        drift.Stderr.ShouldContain("unexpected.g.mjs");
    }

    [Theory]
    [InlineData("edited")]
    [InlineData("missing")]
    [InlineData("unexpected")]
    public async Task Portable_check_rejects_edited_missing_and_unexpected_owned_output(string driftKind)
    {
        using var workspace = new TestWorkspace();
        WritePortableDefinitions(workspace);
        var output = Path.Combine(workspace.RootPath, "generated");
        (await Run("generate", "--input", workspace.RootPath, "--output", output, "--write")).ExitCode.ShouldBe(0);
        var generated = Directory.EnumerateFiles(output, "*.g.cs", SearchOption.AllDirectories).First();
        if (string.Equals(driftKind, "edited", StringComparison.Ordinal)) File.AppendAllText(generated, "// edit\n");
        else if (string.Equals(driftKind, "missing", StringComparison.Ordinal)) File.Delete(generated);
        else File.WriteAllText(Path.Combine(output, "unexpected.g.cs"), "// <auto-generated />\n// Incursa Generator v2 materialized source. Do not edit.\n");

        var check = await Run("generate", "--input", workspace.RootPath, "--output", output, "--check");

        check.ExitCode.ShouldBe(1);
        check.Stderr.ShouldContain("CLI3001");
    }

    [Fact]
    public async Task Portable_selective_generation_records_scope_and_rejects_scope_drift()
    {
        using var workspace = new TestWorkspace();
        WritePortableDefinitions(workspace);
        var output = Path.Combine(workspace.RootPath, "generated");
        var args = new[] { "generate", "--input", workspace.RootPath, "--output", output, "--write", "--include", "PortableCode.catalog.json" };
        (await Run(args)).ExitCode.ShouldBe(0);
        Directory.EnumerateFiles(output, "*.g.cs", SearchOption.AllDirectories).Count().ShouldBe(1);
        File.ReadAllText(Path.Combine(output, ".incursa-generation.manifest.json")).ShouldContain("PortableCode.catalog.json");

        var changedScope = await Run("generate", "--input", workspace.RootPath, "--output", output, "--check", "--include", "PortableValue.atomic.json");

        changedScope.ExitCode.ShouldBe(1);
        changedScope.Stderr.ShouldContain("CLI3001");
    }

    private static void WritePortableDefinitions(TestWorkspace workspace)
    {
        workspace.WriteFile("PortableCode.catalog.json", """
            {"schemaVersion":"2.0","family":"catalog","id":"Fixtures.PortableCode","values":{"A":{"identity":"A"}}}
            """);
        workspace.WriteFile("PortableValue.atomic.json", """
            {"schemaVersion":"2.0","family":"atomic","id":"Fixtures.PortableValue","storage":"string"}
            """);
        workspace.WriteFile("PortablePair.composite.json", """
            {"schemaVersion":"2.0","family":"composite","id":"Fixtures.PortablePair","parts":[{"name":"left","type":"string"},{"name":"right","type":"int32"}],"encoding":{"delimiter":"|","escape":"backslash"}}
            """);
    }

    private static async Task<CommandResult> Run(params string[] args)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var exitCode = await ToolCommandRunner.RunAsync(args, stdout, stderr, TestContext.Current.CancellationToken).ConfigureAwait(false);
        return new CommandResult(exitCode, stdout.ToString().Replace("\r\n", "\n", StringComparison.Ordinal), stderr.ToString().Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    private sealed record CommandResult(int ExitCode, string Stdout, string Stderr);
}
