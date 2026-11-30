namespace Incursa.Generators;

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

/// <summary>Centralizes validation and encoding at the C# emission boundary.</summary>
internal static class CSharpEmission
{
    public static bool IsIdentifier(string? value) =>
        value is { Length: > 0 }
        && value[0] != '@'
        && SyntaxFacts.IsValidIdentifier(value)
        && SyntaxFacts.GetKeywordKind(value) == SyntaxKind.None
        && SyntaxFacts.GetContextualKeywordKind(value) == SyntaxKind.None;

    public static void RequireIdentifier(string value, string kind, string source)
    {
        if (!IsIdentifier(value))
        {
            throw new InvalidDataException($"Invalid {kind} identifier '{value}' in {source}.");
        }
    }

    public static void RequireNamespace(string value, string source)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new InvalidDataException($"{source}: a C# namespace is required.");
        foreach (var segment in value.Split('.')) RequireIdentifier(segment, "namespace segment", source);
    }

    public static string Identifier(string value)
    {
        if (string.IsNullOrEmpty(value)) throw new ArgumentException("An identifier is required.", nameof(value));
        return SyntaxFacts.GetKeywordKind(value) != SyntaxKind.None || SyntaxFacts.GetContextualKeywordKind(value) != SyntaxKind.None
            ? "@" + value
            : value;
    }

    public static string StringLiteral(string value) => SymbolDisplay.FormatLiteral(value ?? throw new ArgumentNullException(nameof(value)), quote: true);

    public static string CharacterLiteral(char value) => SymbolDisplay.FormatLiteral(value, quote: true);

    public static string InterpolatedStringText(string value)
    {
        var literal = StringLiteral(value);
        return literal.Substring(1, literal.Length - 2).Replace("{", "{{").Replace("}", "}}");
    }

    public static void RequireTypeName(string value, string source)
    {
        if (string.IsNullOrWhiteSpace(value) || SyntaxFactory.ParseTypeName(value).ContainsDiagnostics)
        {
            throw new InvalidDataException($"Invalid C# type name '{value}' in {source}.");
        }
    }

    public static void RequireExpression(string value, string subject, string source)
    {
        if (string.IsNullOrWhiteSpace(value) || SyntaxFactory.ParseExpression(value).ContainsDiagnostics)
        {
            throw new InvalidDataException($"Invalid C# {subject} expression in {source}.");
        }
    }

    public static string XmlDocumentation(string value)
    {
        if (value is null) throw new ArgumentNullException(nameof(value));
        return value
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;");
    }

    public static string XmlDocumentationLines(string value, string indentation)
    {
        var normalized = XmlDocumentation(value).Replace("\r\n", "\n").Replace('\r', '\n');
        return string.Join("\r\n" + indentation + "/// ", normalized.Split(new[] { '\n' }, StringSplitOptions.None));
    }

    public static string HintName(string untrustedPath)
    {
        if (string.IsNullOrWhiteSpace(untrustedPath)) throw new ArgumentException("A source path is required.", nameof(untrustedPath));
        var normalized = untrustedPath.Replace('\\', '/');
        var leaf = normalized.Split('/').Last();
        var safeLeaf = EncodeFileComponent(leaf);
        return $"{StableHash(normalized)}.{safeLeaf}";
    }

    public static string HintName(params string[] components)
    {
        if (components is null || components.Length == 0) throw new ArgumentException("At least one hint-name component is required.", nameof(components));
        var identity = string.Join("/", components);
        var friendly = EncodeFileComponent(components[components.Length - 1]);
        return $"{StableHash(identity)}.{friendly}";
    }

    public static string GeneratedFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A generated file name is required.", nameof(name));
        if (name.IndexOfAny(new[] { '/', '\\' }) >= 0 || name is "." or "..")
        {
            throw new InvalidDataException($"Generated file name '{name}' must not contain path separators or traversal segments.");
        }

        return EncodeFileComponent(name);
    }

    public static bool TryNumericLiteral(string raw, string underlyingType, out string literal, out string error)
    {
        literal = string.Empty;
        error = string.Empty;
        const NumberStyles integerStyle = NumberStyles.AllowLeadingSign;
        var invariant = CultureInfo.InvariantCulture;

        switch (underlyingType)
        {
            case "sbyte" when sbyte.TryParse(raw, integerStyle, invariant, out var value): literal = $"(sbyte){value.ToString(invariant)}"; return true;
            case "byte" when byte.TryParse(raw, integerStyle, invariant, out var value): literal = $"(byte){value.ToString(invariant)}"; return true;
            case "short" when short.TryParse(raw, integerStyle, invariant, out var value): literal = $"(short){value.ToString(invariant)}"; return true;
            case "ushort" when ushort.TryParse(raw, integerStyle, invariant, out var value): literal = $"(ushort){value.ToString(invariant)}"; return true;
            case "int" when int.TryParse(raw, integerStyle, invariant, out var value): literal = value.ToString(invariant); return true;
            case "uint" when uint.TryParse(raw, integerStyle, invariant, out var value): literal = value.ToString(invariant) + "U"; return true;
            case "long" when long.TryParse(raw, integerStyle, invariant, out var value): literal = value.ToString(invariant) + "L"; return true;
            case "ulong" when ulong.TryParse(raw, integerStyle, invariant, out var value): literal = value.ToString(invariant) + "UL"; return true;
            case "decimal" when decimal.TryParse(raw, NumberStyles.Float, invariant, out var value): literal = value.ToString("G29", invariant) + "M"; return true;
            default:
                error = $"'{raw}' is outside the range or literal form supported by '{underlyingType}'.";
                return false;
        }
    }

    private static string EncodeFileComponent(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            var asciiLetterOrDigit = character is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9';
            builder.Append(asciiLetterOrDigit || character is '.' or '_' or '-' ? character : '_');
        }

        return builder.Length == 0 ? "generated.g.cs" : builder.ToString();
    }

    private static string StableHash(string value)
    {
        using var algorithm = SHA256.Create();
        var bytes = algorithm.ComputeHash(Encoding.UTF8.GetBytes(value));
        var builder = new StringBuilder(16);
        for (var index = 0; index < 8; index++) builder.Append(bytes[index].ToString("x2", CultureInfo.InvariantCulture));
        return builder.ToString();
    }
}
