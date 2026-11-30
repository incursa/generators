namespace Incursa.Generators.PackageOnlyConsumer;

internal static class Program
{
    private static void Main()
    {
        CoreFamilyAssertions.Run();
        Console.WriteLine("Materialized package-only core-family consumer passed.");
    }
}
