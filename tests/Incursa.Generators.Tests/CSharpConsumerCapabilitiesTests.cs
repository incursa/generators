namespace Incursa.Generators.Tests;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Shouldly;
using Xunit;

public static class CSharpConsumerCapabilitiesTests
{
    [Trait("Category", "Smoke")]
    [Fact]
    public static void DetectsModernBclCapabilitiesFromCompilationSymbols()
    {
        var compilation = CreateCompilation();

        var capabilities = CSharpConsumerCapabilities.Detect(compilation, effectiveLanguageVersion: 1400);

        capabilities.SupportsSpanFormatting.ShouldBeTrue();
        capabilities.SupportsSpanParsing.ShouldBeTrue();
        capabilities.SupportsUtf8Formatting.ShouldBeTrue();
        capabilities.SupportsUtf8Parsing.ShouldBeTrue();
        capabilities.SupportsGenericMath.ShouldBeTrue();
        capabilities.SupportsNativeUnions.ShouldBeFalse();
        capabilities.SupportsClosedHierarchies.ShouldBeFalse();
        capabilities.SupportsSystemTextJsonUnionSerialization.ShouldBeFalse();
    }

    [Fact]
    public static void NativeUnionSupportRequiresLanguageAndRuntimeCapabilities()
    {
        const string unionScaffolding = """
            namespace System.Runtime.CompilerServices
            {
                public interface IUnion { }
                public sealed class UnionAttribute : System.Attribute { }
            }
            """;
        var compilation = CreateCompilation(unionScaffolding);

        var csharp14 = CSharpConsumerCapabilities.Detect(compilation, effectiveLanguageVersion: 1400);
        var csharp15 = CSharpConsumerCapabilities.Detect(compilation, effectiveLanguageVersion: 1500);

        csharp14.SupportsNativeUnions.ShouldBeFalse();
        csharp14.SupportsClosedHierarchies.ShouldBeFalse();
        csharp15.SupportsNativeUnions.ShouldBeTrue();
        csharp15.SupportsClosedHierarchies.ShouldBeTrue();
        csharp15.SupportsSystemTextJsonUnionSerialization.ShouldBeTrue();
    }

    private static CSharpCompilation CreateCompilation(string? source = null)
    {
        var references = GetTrustedPlatformReferences();
        var syntaxTrees = source is null
            ? Array.Empty<SyntaxTree>()
            : new[] { CSharpSyntaxTree.ParseText(source) };

        return CSharpCompilation.Create(
            "CapabilityProbe",
            syntaxTrees,
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }

    private static IEnumerable<MetadataReference> GetTrustedPlatformReferences()
    {
        var trustedPlatformAssemblies = (string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES");
        if (string.IsNullOrWhiteSpace(trustedPlatformAssemblies))
        {
            throw new InvalidOperationException("The trusted platform assembly list is unavailable.");
        }

        return trustedPlatformAssemblies!
            .Split(Path.PathSeparator)
            .Where(static path => path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            .Select(static path => MetadataReference.CreateFromFile(path));
    }
}
