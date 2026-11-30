using System.Text.Json.Serialization;

namespace Incursa.Generators.CapabilityMatrix.Net11;

[JsonSerializable(typeof(MaterializedMatrixInput))]
internal partial class MaterializedJsonContext : JsonSerializerContext;
