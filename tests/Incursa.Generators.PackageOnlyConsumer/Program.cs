namespace Incursa.Generators.PackageOnlyConsumer;

using System.Text.Json;

internal static class Program
{
    private static void Main()
    {
        if (System.Runtime.CompilerServices.Unsafe.SizeOf<PackageCurrency>() != 4)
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


        VerifyRetainedBclGenerators();
        CoreFamilyAssertions.Run();

        Console.WriteLine("Package-only BCL consumer passed.");
    }

    private static void VerifyRetainedBclGenerators()
    {
        var text = LegacyText.Parse("CODE");
        if (!text.IsDefined || !string.Equals(text.Value, "CODE", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Legacy string-backed generation failed.");
        }

        if (!default(LegacyGuid).IsDefined || default(LegacyGuid) != LegacyGuid.Empty)
        {
            throw new InvalidOperationException("Legacy GUID-backed generation failed.");
        }

        if (default(LegacyRank).IsDefined || LegacyRank.High.Value != 2 || LegacyRank.AllValues.Count != 2)
        {
            throw new InvalidOperationException("Legacy number-backed catalog generation failed.");
        }

        var composite = LegacyComposite.Parse("WEST-42");
        if (!composite.IsDefined || !string.Equals(composite.Value, "WEST-42", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Legacy multi-value generation failed.");
        }
    }
}
