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


        if (Unsafe.SizeOf<AtomicOrderId>() != 4 || !default(AtomicOrderId).IsDefined || default(AtomicOrderId).Value != 0)
        {
            throw new InvalidOperationException("Atomic storage-default representation is incorrect.");
        }

        var orderId = AtomicOrderId.Create(42);
        var orderJson = JsonSerializer.Serialize(orderId);
        if (!string.Equals(orderJson, "42", StringComparison.Ordinal) || JsonSerializer.Deserialize<AtomicOrderId>(orderJson) != orderId)
        {
            throw new InvalidOperationException("Atomic scalar identity did not round-trip.");
        }

        var atomicMap = new Dictionary<AtomicOrderId, string> { [orderId] = "ok" };
        var atomicMapJson = JsonSerializer.Serialize(atomicMap);
        if (!string.Equals(JsonSerializer.Deserialize<Dictionary<AtomicOrderId, string>>(atomicMapJson)![orderId], "ok", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Atomic property-name identity did not round-trip.");
        }

        if (Unsafe.SizeOf<PortableCatalog>() != 4 || default(PortableCatalog).IsDefined)
        {
            throw new InvalidOperationException("Portable catalog representation is incorrect.");
        }

        if (PortableCatalog.Parse(" a ") != PortableCatalog.Primary || PortableCatalog.Primary.Rank != 1 || !PortableCatalog.Primary.Standard)
        {
            throw new InvalidOperationException("Portable catalog parsing or static metadata is incorrect.");
        }

        if (PortableCatalog.TryParse("OLD-A", out _)
            || !PortableCatalog.TryResolveHistorical(" old-a ", out var historical)
            || historical != PortableCatalog.Primary
            || !PortableCatalog.TryResolveAuthorityIdentity("example", "code", "A", out var external)
            || external != PortableCatalog.Primary)
        {
            throw new InvalidOperationException("Portable catalog identity roles are not isolated.");
        }

        if (!PortableCatalog.Legacy.IsDeprecated || PortableCatalog.Legacy.Replacement != PortableCatalog.Primary
            || !PortableCatalog.Unknown.IsUnknown || PortableCatalog.Search("preferred").Count != 1)
        {
            throw new InvalidOperationException("Portable catalog behavior is incorrect.");
        }

        if (PortableCatalog.Primary.Map(caseCustom: () => 1, caseLegacy: () => 2, casePrimary: () => 3, caseUnknown: () => 4) != 3)
        {
            throw new InvalidOperationException("Portable catalog exhaustive matching is incorrect.");
        }

        var portableJson = JsonSerializer.Serialize(PortableCatalog.Custom);
        if (!string.Equals(portableJson, "\"example:CUSTOM\"", StringComparison.Ordinal)
            || JsonSerializer.Deserialize<PortableCatalog>(portableJson) != PortableCatalog.Custom)
        {
            throw new InvalidOperationException("Portable catalog identity did not round-trip.");
        }

        var composite = PortableComposite.Create(orderId, " west~zone ", "");
        if (default(PortableComposite).IsDefined
            || !string.Equals(composite.Value, "1~42~west%7Ezone~", StringComparison.Ordinal)
            || PortableComposite.Parse(composite.Value) != composite)
        {
            throw new InvalidOperationException("Portable composite canonical identity is incorrect.");
        }

        var compositeJson = JsonSerializer.Serialize(composite);
        if (!string.Equals(compositeJson, "\"1~42~west%7Ezone~\"", StringComparison.Ordinal)
            || JsonSerializer.Deserialize<PortableComposite>(compositeJson) != composite)
        {
            throw new InvalidOperationException("Portable composite identity did not round-trip.");
        }

        Console.WriteLine("Package-only BCL consumer passed.");
    }
}
