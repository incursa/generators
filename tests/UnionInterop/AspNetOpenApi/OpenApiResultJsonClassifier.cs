using System.Text.Json;
using System.Text.Json.Serialization;

namespace Incursa.Generators.UnionInterop.AspNetOpenApi;

public sealed class OpenApiResultJsonClassifier : JsonTypeClassifierFactory<OpenApiResult>
{
    public override JsonTypeClassifier CreateJsonClassifier(JsonTypeClassifierContext context, JsonSerializerOptions options)
    {
        _ = context;
        _ = options;
        return static (ref Utf8JsonReader reader) => reader.TokenType switch
        {
            JsonTokenType.String => typeof(OpenApiCode),
            JsonTokenType.Number => typeof(int),
            _ => null,
        };
    }
}
