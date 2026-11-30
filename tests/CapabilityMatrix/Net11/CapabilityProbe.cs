namespace Incursa.Generators.CapabilityMatrix.Net11;

public static class CapabilityProbe
{
    public static MatrixInput CreateGeneratedCase() => MatrixCode.Alpha;

    public static string MatchExhaustively(MatrixInput input) => input switch
    {
        MatrixCode code => code.Value,
        int number => number.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };
}
