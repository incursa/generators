using System.Text.Json;

namespace Incursa.Generators.CapabilityMatrix.Net11;

internal static class Program
{
    private static void Main()
    {
        MaterializedMatrixInput input = MatrixCode.Alpha;
        var matched = input switch
        {
            MatrixCode code => code.Value,
            int number => number.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
        Ensure(string.Equals(matched, "ALPHA", StringComparison.Ordinal), "Materialized generated case did not match exhaustively.");

        var json = JsonSerializer.Serialize(input, MaterializedJsonContext.Default.MaterializedMatrixInput);
        Ensure(string.Equals(json, "\"ALPHA\"", StringComparison.Ordinal), "Materialized generated case lost its canonical JSON identity.");
        var copy = JsonSerializer.Deserialize(json, MaterializedJsonContext.Default.MaterializedMatrixInput);
        Ensure(copy is MatrixCode roundTripCode && roundTripCode == MatrixCode.Alpha, "Materialized generated case did not round-trip with source-generated JSON metadata.");
    }

    private static void Ensure(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
