using System.Text.Json;

namespace Incursa.Generators.CapabilityMatrix.Net11;

internal static class Program
{
    private static void Main()
    {
        MatrixInput generatedCase = CapabilityProbe.CreateGeneratedCase();
        Ensure(string.Equals(CapabilityProbe.MatchExhaustively(generatedCase), "ALPHA", StringComparison.Ordinal), "Generated case did not match exhaustively.");

        var generatedJson = JsonSerializer.Serialize(generatedCase);
        Ensure(string.Equals(generatedJson, "\"ALPHA\"", StringComparison.Ordinal), "Generated case did not use its canonical JSON identity.");
        var generatedRoundTrip = JsonSerializer.Deserialize<MatrixInput>(generatedJson);
        Ensure(generatedRoundTrip is MatrixCode code && code == MatrixCode.Alpha, "Generated case did not round-trip through JSON.");

        MatrixInput integerCase = 42;
        var integerJson = JsonSerializer.Serialize(integerCase);
        var integerRoundTrip = JsonSerializer.Deserialize<MatrixInput>(integerJson);
        Ensure(integerRoundTrip is int number && number == 42, "Primitive case did not round-trip through JSON.");
    }

    private static void Ensure(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
