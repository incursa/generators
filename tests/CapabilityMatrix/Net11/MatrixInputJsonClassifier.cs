namespace Incursa.Generators.CapabilityMatrix.Net11;

public sealed class MatrixInputJsonClassifier : System.Text.Json.Serialization.JsonTypeClassifierFactory<MatrixInput>
{
    public override System.Text.Json.Serialization.JsonTypeClassifier CreateJsonClassifier(
        System.Text.Json.Serialization.JsonTypeClassifierContext context,
        System.Text.Json.JsonSerializerOptions options)
    {
        _ = context;
        _ = options;
        return static (ref System.Text.Json.Utf8JsonReader reader) => reader.TokenType switch
        {
            System.Text.Json.JsonTokenType.String => typeof(MatrixCode),
            System.Text.Json.JsonTokenType.Number => typeof(int),
            _ => null,
        };
    }
}
