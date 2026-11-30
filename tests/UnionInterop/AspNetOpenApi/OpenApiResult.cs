namespace Incursa.Generators.UnionInterop.AspNetOpenApi;

[System.Text.Json.Serialization.JsonUnion(TypeClassifier = typeof(OpenApiResultJsonClassifier))]
public union OpenApiResult(OpenApiCode, int);
