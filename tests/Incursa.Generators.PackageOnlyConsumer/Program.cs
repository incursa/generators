namespace Incursa.Generators.PackageOnlyConsumer;

using System.Runtime.CompilerServices;
using System.Text.Json;

internal static class Program
{
    private static void Main()
    {
        if (Unsafe.SizeOf<PackageCurrency>() != 4)
        {
            throw new InvalidOperationException("Catalog instance size changed.");
        }

        if (default(PackageCurrency).IsDefined || PackageCurrency.Parse(" usd ") != PackageCurrency.USD)
        {
            throw new InvalidOperationException("Invalid-default or normalization behavior is incorrect.");
        }

        if (PackageCurrency.USD.NumericCode != 840 || PackageCurrency.USD.MinorUnit != 2 || !PackageCurrency.USD.IsStandard)
        {
            throw new InvalidOperationException("Catalog metadata is incorrect.");
        }

        var json = JsonSerializer.Serialize(PackageCurrency.Custom);
        if (!string.Equals(json, "\"incursa:CREDITS\"", StringComparison.Ordinal) ||
            JsonSerializer.Deserialize<PackageCurrency>(json) != PackageCurrency.Custom)
        {
            throw new InvalidOperationException("Custom canonical identity did not round-trip.");
        }

        var converter = new PackageCurrency.PackageCurrencyTypeConverter();
        if (!PackageCurrency.USD.Equals(converter.ConvertFrom("USD")))
        {
            throw new InvalidOperationException("Type conversion failed.");
        }

        Console.WriteLine("Package-only BCL consumer passed.");
    }
}
