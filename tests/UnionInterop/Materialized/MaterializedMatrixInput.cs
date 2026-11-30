using System.Text.Json.Serialization;

namespace Incursa.Generators.CapabilityMatrix.Net11;

[JsonUnion(TypeClassifier = typeof(MaterializedMatrixInputJsonClassifier))]
public union MaterializedMatrixInput(MatrixCode, int);
