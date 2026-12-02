namespace QuantityConversionPrototype;

public static class Program
{
    public static void Main()
    {
        var source = Mass.Create(180m, MassUnit.Pound);
        var kilograms = source.ConvertTo(MassUnit.Kilogram);
        var ounces = source.ConvertTo(MassUnit.Ounce);
        var detailed = source.ConvertToDetailed(
            MassUnit.Kilogram,
            new ConversionOptions { AsOf = new DateOnly(2026, 12, 1) });

        Console.WriteLine($"{source.Amount} lb = {kilograms.Amount} kg");
        Console.WriteLine($"{source.Amount} lb = {ounces.Amount} oz");
        Console.WriteLine($"Resolved {detailed.Trace.Steps.Count} exact step(s).");

        if (kilograms.Amount != 81.64662660m
            || ounces.Amount != 2_880m
            || !detailed.Trace.Exact)
        {
            throw new InvalidOperationException("Quantity conversion prototype produced an unexpected result.");
        }
    }
}
