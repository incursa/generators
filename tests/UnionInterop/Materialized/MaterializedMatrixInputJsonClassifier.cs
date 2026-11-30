using System.Text.Json;
using System.Text.Json.Serialization;

namespace Incursa.Generators.CapabilityMatrix.Net11;

public sealed class MaterializedMatrixInputJsonClassifier : JsonTypeClassifierFactory<MaterializedMatrixInput>
{
    public override JsonTypeClassifier CreateJsonClassifier(JsonTypeClassifierContext context, JsonSerializerOptions options)
    {
        _ = context;
        _ = options;
        return static (ref Utf8JsonReader reader) => reader.TokenType switch
        {
            JsonTokenType.String => typeof(MatrixCode),
            JsonTokenType.Number => typeof(int),
            _ => null,
        };
    }
}
