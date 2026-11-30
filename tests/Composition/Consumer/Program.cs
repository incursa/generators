namespace Incursa.Generators.Composition.Consumer;

using System.Text.Json;

internal static class Program
{
    private static void Main()
    {
        Ensure(PreCompilationVisibility.IsVisible, "Pre-compilation output was not visible to a compilation-dependent generator phase.");
        Ensure(!StandardVisibility.IsVisible, "Standard source output unexpectedly became visible to a same-compilation generator phase.");

        var json = JsonSerializer.Serialize(PrecompiledCatalog.Visible, CompositionJsonContext.Default.PrecompiledCatalog);
        Ensure(string.Equals(json, "\"VISIBLE\"", StringComparison.Ordinal), "System.Text.Json source generation did not preserve the Generator v2 canonical identity.");
        var copy = JsonSerializer.Deserialize(json, CompositionJsonContext.Default.PrecompiledCatalog);
        Ensure(copy == PrecompiledCatalog.Visible, "Source-generated JSON metadata did not round-trip the Generator v2 pre-compilation type.");
    }

    private static void Ensure(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
