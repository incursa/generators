namespace Incursa.Generators.Engine;

public sealed class SemanticIrFrontend : IDefinitionFrontend<SemanticIrModel>
{
    private readonly PortableJsonDefinitionFrontend portableFrontend = new();
    private readonly SemanticIrCompiler compiler = new();

    public SemanticDocument<SemanticIrModel>? ParseAndValidate(
        DefinitionBatch definitions,
        ICollection<GenerationDiagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var portable = portableFrontend.ParseAndValidate(definitions, diagnostics, cancellationToken);
        if (portable is null) return null;
        var semantic = compiler.Compile(portable.Value, diagnostics);
        return semantic is null
            ? null
            : new SemanticDocument<SemanticIrModel>(semantic, SemanticIrModel.CurrentVersion, semantic.CanonicalRepresentation)
            {
                SchemaVersion = PortableJsonDefinitionFrontend.CurrentSchemaVersion,
            };
    }
}
