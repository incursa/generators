namespace Incursa.Generators.Engine.Conversions;

using System.Text;

internal static class ConversionIdentity
{
    internal static void Append(StringBuilder builder, string label, string value)
    {
        builder.Append(label.Length)
            .Append(':')
            .Append(label)
            .Append(value.Length)
            .Append(':')
            .Append(value);
    }

    internal static string Segment(string label, string value)
    {
        var builder = new StringBuilder();
        Append(builder, label, value);
        return builder.ToString();
    }
}
