namespace Incursa.Generators;

using System.Runtime.InteropServices;
using Microsoft.CodeAnalysis;

[StructLayout(LayoutKind.Auto)]
internal readonly struct CSharpConsumerCapabilities
{
    private const int CSharp15LanguageVersion = 1500;

    private CSharpConsumerCapabilities(
        bool supportsSpanFormatting,
        bool supportsSpanParsing,
        bool supportsUtf8Formatting,
        bool supportsUtf8Parsing,
        bool supportsGenericMath,
        bool supportsNativeUnions,
        bool supportsClosedHierarchies,
        bool supportsSystemTextJsonUnionSerialization)
    {
        SupportsSpanFormatting = supportsSpanFormatting;
        SupportsSpanParsing = supportsSpanParsing;
        SupportsUtf8Formatting = supportsUtf8Formatting;
        SupportsUtf8Parsing = supportsUtf8Parsing;
        SupportsGenericMath = supportsGenericMath;
        SupportsNativeUnions = supportsNativeUnions;
        SupportsClosedHierarchies = supportsClosedHierarchies;
        SupportsSystemTextJsonUnionSerialization = supportsSystemTextJsonUnionSerialization;
    }

    public bool SupportsSpanFormatting { get; }

    public bool SupportsSpanParsing { get; }

    public bool SupportsUtf8Formatting { get; }

    public bool SupportsUtf8Parsing { get; }

    public bool SupportsGenericMath { get; }

    public bool SupportsNativeUnions { get; }

    public bool SupportsClosedHierarchies { get; }

    public bool SupportsSystemTextJsonUnionSerialization { get; }

    public static CSharpConsumerCapabilities Detect(Compilation compilation, int effectiveLanguageVersion)
    {
        if (compilation is null)
        {
            throw new System.ArgumentNullException(nameof(compilation));
        }

        var supportsCSharp15 = effectiveLanguageVersion >= CSharp15LanguageVersion;
        var hasUnionRuntime = HasType(compilation, "System.Runtime.CompilerServices.IUnion")
            && HasType(compilation, "System.Runtime.CompilerServices.UnionAttribute");
        var supportsNativeUnions = supportsCSharp15 && hasUnionRuntime;

        return new CSharpConsumerCapabilities(
            HasType(compilation, "System.ISpanFormattable"),
            HasType(compilation, "System.ISpanParsable`1"),
            HasType(compilation, "System.IUtf8SpanFormattable"),
            HasType(compilation, "System.IUtf8SpanParsable`1"),
            HasType(compilation, "System.Numerics.INumber`1"),
            supportsNativeUnions,
            supportsCSharp15,
            supportsNativeUnions && HasType(compilation, "System.Text.Json.JsonSerializer"));
    }

    public CSharpTargetCapabilities ToFormattingCapabilities() => new(
        SupportsSpanFormatting,
        SupportsSpanParsing,
        SupportsUtf8Formatting,
        SupportsUtf8Parsing);

    private static bool HasType(Compilation compilation, string metadataName) =>
        compilation.GetTypeByMetadataName(metadataName) is not null;
}
