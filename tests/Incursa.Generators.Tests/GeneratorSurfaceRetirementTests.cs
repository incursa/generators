namespace Incursa.Generators.Tests;

using System.Reflection;

public sealed class GeneratorSurfaceRetirementTests
{
    [Fact]
    public void Analyzer_exposes_no_dormant_generic_generator_or_mutable_process_global_configuration()
    {
        var assembly = typeof(AtomicValueSourceGenerator).Assembly;

        assembly.GetType("Incursa.Generators.GenericBackedTypeSourceGenerator").ShouldBeNull();
        assembly.GetType("Incursa.Generators.GenericBackedTypeGenerator").ShouldBeNull();
        assembly.GetType("Incursa.Generators.ValueConverterConfig").ShouldBeNull();

        var mutableProperties = assembly.GetExportedTypes()
            .SelectMany(static type => type.GetProperties(BindingFlags.Public | BindingFlags.Static))
            .Where(static property => property.SetMethod?.IsPublic == true)
            .Select(static property => $"{property.DeclaringType!.FullName}.{property.Name}")
            .OrderBy(static name => name, StringComparer.Ordinal)
            .ToArray();
        var mutableFields = assembly.GetExportedTypes()
            .SelectMany(static type => type.GetFields(BindingFlags.Public | BindingFlags.Static))
            .Where(static field => !field.IsLiteral && !field.IsInitOnly)
            .Select(static field => $"{field.DeclaringType!.FullName}.{field.Name}")
            .OrderBy(static name => name, StringComparer.Ordinal)
            .ToArray();

        mutableProperties.ShouldBeEmpty("generator options must be immutable compilation inputs");
        mutableFields.ShouldBeEmpty("generator options must not be mutable process-global fields");
    }
}
