namespace Incursa.Generators;

/// <summary>Immutable capabilities exposed by the target C# compilation.</summary>
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Auto)]
public readonly struct CSharpTargetCapabilities : System.IEquatable<CSharpTargetCapabilities>
{
    public CSharpTargetCapabilities(bool spanFormatting, bool spanParsing, bool utf8Formatting, bool utf8Parsing)
    {
        SpanFormatting = spanFormatting;
        SpanParsing = spanParsing;
        Utf8Formatting = utf8Formatting;
        Utf8Parsing = utf8Parsing;
    }

    public bool SpanFormatting { get; }
    public bool SpanParsing { get; }
    public bool Utf8Formatting { get; }
    public bool Utf8Parsing { get; }

    public bool Equals(CSharpTargetCapabilities other) =>
        SpanFormatting == other.SpanFormatting && SpanParsing == other.SpanParsing
        && Utf8Formatting == other.Utf8Formatting && Utf8Parsing == other.Utf8Parsing;

    public override bool Equals(object? obj) => obj is CSharpTargetCapabilities other && Equals(other);
    public override int GetHashCode() => (SpanFormatting, SpanParsing, Utf8Formatting, Utf8Parsing).GetHashCode();
}
