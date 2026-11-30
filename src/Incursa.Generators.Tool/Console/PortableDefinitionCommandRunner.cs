namespace Incursa.Generators.Tool.Console;

using Incursa.Generators;
using Incursa.Generators.Engine;
using Incursa.Generators.TypeScript;

#pragma warning disable MA0051 // The bounded command parser intentionally keeps its complete option policy together.

/// <summary>CLI delivery adapter for portable Generator v2 definitions.</summary>
public static class PortableDefinitionCommandRunner
{
    private static readonly string[] PortableSuffixes = [".catalog.json", ".atomic.json", ".composite.json"];

    public static Task<int> RunAsync(string[] args, TextWriter stdout, TextWriter stderr, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);

        if (!TryParse(args, out var command, out var error))
        {
            stderr.WriteLine(error);
            return Task.FromResult(2);
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(string.Equals(command.Name, "migrate", StringComparison.Ordinal)
                ? RunMigrate(command, stdout, stderr, cancellationToken)
                : string.Equals(command.Name, "generate", StringComparison.Ordinal)
                    ? RunGenerate(command, stdout, stderr, cancellationToken)
                    : RunSemantic(command, stdout, stderr, cancellationToken));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException or System.Text.Json.JsonException)
        {
            stderr.WriteLine($"error CLI1001: {exception.Message}");
            return Task.FromResult(1);
        }
    }

    private static int RunGenerate(Command command, TextWriter stdout, TextWriter stderr, CancellationToken cancellationToken)
    {
        var batch = LoadBatch(command.InputPath!);
        if (batch.Inputs.Count == 0)
        {
            stderr.WriteLine($"{Normalize(command.InputPath!)}: error CLI1002: No portable Generator v2 definition files were found.");
            return 1;
        }

        IGenerationBackend<SemanticIrModel> backend = command.Backend switch
        {
            "csharp" => new CSharpPortableBackend(),
            "typescript-javascript" => new TypeScriptJavaScriptBackend(),
            _ => throw new InvalidOperationException($"Unsupported backend '{command.Backend}'."),
        };
        var engine = new DeterministicGenerationEngine<SemanticIrModel>(new SemanticIrFrontend(), backend);
        var result = engine.Generate(new GenerationRequest(batch, IncludedLogicalPaths: command.Includes.Count == 0 ? null : command.Includes), cancellationToken);
        WriteDiagnostics(result.Diagnostics, stdout, stderr);
        if (!result.Success) return 1;

        var materialized = ArtifactMaterializer.Execute(command.OutputPath!, result, command.Write ? MaterializationMode.Write : MaterializationMode.Check);
        foreach (var path in materialized.DriftedPaths)
            (materialized.Success ? stdout : stderr).WriteLine($"{path}: {(command.Write ? "updated" : "error CLI3001: generated output is missing, stale, unexpected, or edited")}");
        var mode = command.Write ? "Materialized" : "Checked";
        (materialized.Success ? stdout : stderr).WriteLine($"{mode} {result.Artifacts.Count} artifact(s); wrote {materialized.Written}, deleted {materialized.Deleted}, unchanged {materialized.Unchanged}.");
        return materialized.Success ? 0 : 1;
    }

    private static int RunSemantic(Command command, TextWriter stdout, TextWriter stderr, CancellationToken cancellationToken)
    {
        var batch = LoadBatch(command.InputPath!);
        if (batch.Inputs.Count == 0)
        {
            stderr.WriteLine($"{Normalize(command.InputPath!)}: error CLI1002: No portable Generator v2 definition files were found.");
            return 1;
        }

        var diagnostics = new List<GenerationDiagnostic>();
        var document = new SemanticIrFrontend().ParseAndValidate(batch, diagnostics, cancellationToken);
        WriteDiagnostics(diagnostics, stdout, stderr);
        if (document is null || diagnostics.Any(static item => item.Severity == GenerationDiagnosticSeverity.Error)) return 1;

        if (string.Equals(command.Name, "validate", StringComparison.Ordinal))
        {
            stdout.WriteLine($"Validated {document.Value.Definitions.Count} portable definition(s); schema/IR {document.Version}.");
            stdout.WriteLine($"Input hash: {batch.ContentHash}");
            stdout.WriteLine($"Semantic hash: {ContentHash.Compute(document.CanonicalRepresentation)}");
            return 0;
        }

        foreach (var definition in document.Value.Definitions)
        {
            stdout.WriteLine($"{definition.Id}");
            stdout.WriteLine($"  family: {definition.Family.ToString().ToLowerInvariant()}");
            stdout.WriteLine($"  schema: {PortableJsonDefinitionFrontend.CurrentSchemaVersion}");
            stdout.WriteLine($"  ir: {document.Version}");
            stdout.WriteLine($"  profile: {definition.Capabilities.Name}@{definition.Capabilities.Version}");
            stdout.WriteLine("  capabilities:");
            foreach (var setting in definition.Capabilities.Settings.OrderBy(static item => item.Key, StringComparer.Ordinal))
                stdout.WriteLine($"    {setting.Key}={setting.Value}");
        }

        stdout.WriteLine($"Explained {document.Value.Definitions.Count} portable definition(s).");
        return 0;
    }

    private static int RunMigrate(Command command, TextWriter stdout, TextWriter stderr, CancellationToken cancellationToken)
    {
        var result = LegacyDefinitionMigrator.Migrate(command.InputPath!, command.OutputPath!, cancellationToken);
        if (!result.Success)
        {
            stderr.WriteLine($"{Normalize(command.InputPath!)}{result.Pointer}: error CLI2001: {result.Message}");
            return 1;
        }

        var outputPath = Path.GetFullPath(command.OutputPath!);
        if (File.Exists(outputPath))
        {
            var existing = NormalizeText(File.ReadAllText(outputPath));
            if (string.Equals(existing, result.Content, StringComparison.Ordinal))
            {
                stdout.WriteLine($"Migration output is already current: {Normalize(outputPath)}");
                return 0;
            }

            if (!command.Force)
            {
                stderr.WriteLine($"{Normalize(outputPath)}: error CLI2002: Output exists and differs; pass --force to replace it.");
                return 1;
            }
        }

        var parent = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
        File.WriteAllText(outputPath, result.Content, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        stdout.WriteLine($"Migrated {Normalize(command.InputPath!)} -> {Normalize(outputPath)}");
        stdout.WriteLine($"Content hash: {ContentHash.Compute(result.Content!)}");
        return 0;
    }

    private static DefinitionBatch LoadBatch(string inputPath)
    {
        var fullPath = Path.GetFullPath(inputPath);
        if (File.Exists(fullPath))
            return new DefinitionBatch([new DefinitionInput(Path.GetFileName(fullPath), File.ReadAllText(fullPath))]);
        if (!Directory.Exists(fullPath)) throw new IOException($"Input path does not exist: {Normalize(fullPath)}");

        var inputs = Directory.EnumerateFiles(fullPath, "*.json", SearchOption.AllDirectories)
            .Where(IsPortablePath)
            .OrderBy(static item => item, StringComparer.Ordinal)
            .Select(path => new DefinitionInput(Normalize(Path.GetRelativePath(fullPath, path)), File.ReadAllText(path)))
            .ToArray();
        return new DefinitionBatch(inputs);
    }

    private static bool IsPortablePath(string path) => PortableSuffixes.Any(suffix => path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));

    private static void WriteDiagnostics(IEnumerable<GenerationDiagnostic> diagnostics, TextWriter stdout, TextWriter stderr)
    {
        foreach (var diagnostic in diagnostics)
        {
            var location = diagnostic.Location;
            var prefix = location is null || string.IsNullOrEmpty(location.Path)
                ? string.Empty
                : location.Line is not null && location.Column is not null
                    ? $"{location.Path}({location.Line},{location.Column})"
                    : location.Path + location.Pointer;
            var severity = diagnostic.Severity.ToString().ToLowerInvariant();
            var line = string.IsNullOrEmpty(prefix)
                ? $"{severity} {diagnostic.Id}: {diagnostic.Message}"
                : $"{prefix}: {severity} {diagnostic.Id}: {diagnostic.Message}";
            (diagnostic.Severity == GenerationDiagnosticSeverity.Error ? stderr : stdout).WriteLine(line);
        }
    }

    private static bool TryParse(string[] args, out Command command, out string error)
    {
        command = new Command(args.Length == 0 ? string.Empty : args[0].ToLowerInvariant());
        error = string.Empty;
        if (command.Name is not ("validate" or "explain" or "migrate" or "generate"))
        {
            error = args.Length == 0 ? "A command is required." : $"Unknown portable command '{args[0]}'.";
            return false;
        }

        for (var index = 1; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--input":
                    if (!Read(args, ref index, out var input)) { error = "Option '--input' requires a path value."; return false; }
                    command = command with { InputPath = input };
                    break;
                case "--output":
                    if (!Read(args, ref index, out var output)) { error = "Option '--output' requires a path value."; return false; }
                    command = command with { OutputPath = output };
                    break;
                case "--force":
                    command = command with { Force = true };
                    break;
                case "--write":
                    command = command with { Write = true };
                    break;
                case "--check":
                    command = command with { Check = true };
                    break;
                case "--include":
                    if (!Read(args, ref index, out var include)) { error = "Option '--include' requires a logical path value."; return false; }
                    command.Includes.Add(Normalize(include!));
                    break;
                case "--backend":
                    if (!Read(args, ref index, out var backend)) { error = "Option '--backend' requires a backend value."; return false; }
                    command = command with { Backend = backend!.ToLowerInvariant(), BackendSpecified = true };
                    break;
                default:
                    error = $"Unknown option '{args[index]}'.";
                    return false;
            }
        }

        if (string.IsNullOrWhiteSpace(command.InputPath)) { error = "Option '--input' is required."; return false; }
        if (string.Equals(command.Name, "migrate", StringComparison.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(command.OutputPath)) { error = "Option '--output' is required for migrate."; return false; }
        }
        else if (string.Equals(command.Name, "generate", StringComparison.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(command.OutputPath)) { error = "Option '--output' is required for generate."; return false; }
            if (command.Write == command.Check) { error = "Generate requires exactly one of '--write' or '--check'."; return false; }
            if (command.Force) { error = "Option '--force' is only valid with migrate."; return false; }
            if (command.Backend is not ("csharp" or "typescript-javascript")) { error = "Option '--backend' must be 'csharp' or 'typescript-javascript'."; return false; }
        }
        else if (command.OutputPath is not null || command.Force || command.Write || command.Check || command.Includes.Count > 0 || command.BackendSpecified)
        {
            error = "Options '--output', '--force', '--write', '--check', '--include', and '--backend' are not valid with this command.";
            return false;
        }

        return true;
    }

    private static bool Read(string[] args, ref int index, out string? value)
    {
        if (++index >= args.Length) { value = null; return false; }
        value = args[index];
        return true;
    }

    private static string Normalize(string path) => path.Replace('\\', '/');
    private static string NormalizeText(string value) => value.Replace("\r\n", "\n").Replace('\r', '\n');

    private sealed record Command(
        string Name,
        string? InputPath = null,
        string? OutputPath = null,
        bool Force = false,
        bool Write = false,
        bool Check = false,
        string Backend = "csharp",
        bool BackendSpecified = false)
    {
        public List<string> Includes { get; } = [];
    }
}
