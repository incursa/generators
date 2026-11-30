namespace Incursa.Generators.CapabilityMatrix.Net11;

[System.Text.Json.Serialization.JsonUnion(TypeClassifier = typeof(MatrixInputJsonClassifier))]
public union MatrixInput(MatrixCode, int);
