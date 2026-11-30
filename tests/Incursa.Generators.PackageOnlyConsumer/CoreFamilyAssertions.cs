namespace Incursa.Generators.PackageOnlyConsumer;

using System.Runtime.CompilerServices;
using System.Text.Json;

#pragma warning disable IGV1001 // This fixture deliberately verifies each configured default-value contract.
internal static class CoreFamilyAssertions
{
    private static readonly Guid ExpectedGuid = new("2ca57da7-54c7-488d-ae0f-88f18ddc3111");

    internal static void Run()
    {
        VerifyAtomicValues();
        VerifyCatalog();
        VerifyComposite();
    }

    private static void VerifyAtomicValues()
    {
        if (Unsafe.SizeOf<AtomicOrderId>() != 4 || !default(AtomicOrderId).IsDefined || default(AtomicOrderId).Value != 0)
        {
            throw new InvalidOperationException("Atomic integer storage-default representation is incorrect.");
        }

        var orderId = AtomicOrderId.Create(42);
        RoundTrip(orderId, "42");

        var atomicMap = new Dictionary<AtomicOrderId, string> { [orderId] = "ok" };
        var atomicMapJson = JsonSerializer.Serialize(atomicMap);
        if (!string.Equals(JsonSerializer.Deserialize<Dictionary<AtomicOrderId, string>>(atomicMapJson)![orderId], "ok", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Atomic property-name identity did not round-trip.");
        }

        if (default(AtomicText).IsDefined || !string.Equals(AtomicText.Create(" code ").Value, "CODE", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Atomic string normalization or invalid default is incorrect.");
        }
        RoundTrip(AtomicText.Create(" code "), "\"CODE\"");

        if (default(AtomicFlag).IsDefined || !AtomicFlag.Create(false).IsDefined)
        {
            throw new InvalidOperationException("Atomic boolean state does not distinguish false from undefined.");
        }
        RoundTrip(AtomicFlag.Create(false), "false");

        if (default(AtomicGuid).IsDefined || AtomicGuid.Create(ExpectedGuid).Value != ExpectedGuid)
        {
            throw new InvalidOperationException("Atomic GUID state or value is incorrect.");
        }
        RoundTrip(AtomicGuid.Create(ExpectedGuid), "\"2ca57da7-54c7-488d-ae0f-88f18ddc3111\"");
    }

    private static void VerifyCatalog()
    {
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

        RoundTrip(PortableCatalog.Custom, "\"example:CUSTOM\"");
    }

    private static void VerifyComposite()
    {
        var composite = PortableComposite.Create(AtomicOrderId.Create(42), " west~zone ", "");
        if (default(PortableComposite).IsDefined
            || !string.Equals(composite.Value, "1~42~west%7Ezone~", StringComparison.Ordinal)
            || PortableComposite.Parse(composite.Value) != composite)
        {
            throw new InvalidOperationException("Portable composite canonical identity is incorrect.");
        }

        RoundTrip(composite, "\"1~42~west%7Ezone~\"");
    }

    private static void RoundTrip<T>(T value, string expectedJson)
    {
        var json = JsonSerializer.Serialize(value);
        if (!string.Equals(json, expectedJson, StringComparison.Ordinal) || !EqualityComparer<T>.Default.Equals(JsonSerializer.Deserialize<T>(json), value))
        {
            throw new InvalidOperationException($"{typeof(T).Name} did not round-trip its canonical JSON identity.");
        }
    }
}
#pragma warning restore IGV1001
