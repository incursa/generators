namespace Incursa.Generators.Composition.Consumer;

using System.Text.Json.Serialization;

[JsonSerializable(typeof(PrecompiledCatalog))]
internal partial class CompositionJsonContext : JsonSerializerContext;
