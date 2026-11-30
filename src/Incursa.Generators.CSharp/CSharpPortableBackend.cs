namespace Incursa.Generators;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Incursa.Generators.Engine;

/// <summary>Reference C# backend for all portable Generator v2 definition families.</summary>
public sealed class CSharpPortableBackend : IGenerationBackend<SemanticIrModel>
{
    private readonly CSharpAtomicValueBackend atomic = new();
    private readonly CSharpCatalogValueBackend catalog = new();
    private readonly CSharpCompositeValueBackend composite = new();

    public BackendCapabilityProfile Capabilities { get; } = CreateCapabilities();

    public IReadOnlyList<GeneratedArtifact> LowerAndEmit(
        SemanticDocument<SemanticIrModel> document,
        ICollection<GenerationDiagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        var model = document.Value;
        var artifacts = new List<GeneratedArtifact>();
        EmitFamily(PortableDefinitionFamily.Atomic, atomic.SemanticProfile, atomic.EmitFamily);
        EmitFamily(PortableDefinitionFamily.Catalog, catalog.SemanticProfile, catalog.EmitFamily);
        EmitFamily(PortableDefinitionFamily.Composite, composite.SemanticProfile, composite.EmitFamily);
        return diagnostics.Any(static item => item.Severity == GenerationDiagnosticSeverity.Error)
            ? Array.Empty<GeneratedArtifact>()
            : artifacts;

        void EmitFamily(
            PortableDefinitionFamily family,
            SemanticBackendProfile profile,
            Func<SemanticIrModel, ICollection<GenerationDiagnostic>, CancellationToken, IReadOnlyList<GeneratedArtifact>> emit)
        {
            var selected = model.Definitions.Where(item => item.Family == family).ToArray();
            if (selected.Length == 0) return;
            var familyModel = new SemanticIrModel(selected);
            if (SemanticBackendNegotiator.Validate(familyModel, profile, diagnostics))
                artifacts.AddRange(emit(model, diagnostics, cancellationToken));
        }
    }

    private static BackendCapabilityProfile CreateCapabilities()
    {
        var capabilities = CSharpAtomicValueBackend.CreateProfile().Capabilities.Capabilities
            .Concat(CSharpCatalogValueBackend.CreateProfile().Capabilities.Capabilities)
            .Concat(CSharpCompositeValueBackend.CreateProfile().Capabilities.Capabilities)
            .Distinct(StringComparer.Ordinal);
        return new BackendCapabilityProfile("csharp.portable", "2.0", capabilities);
    }

}
