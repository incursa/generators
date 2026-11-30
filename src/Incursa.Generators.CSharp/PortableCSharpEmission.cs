namespace Incursa.Generators;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

internal static class PortableCSharpEmission
{
    private static readonly HashSet<string> Keywords = new(StringComparer.Ordinal)
    {
        "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const",
        "continue", "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit", "extern",
        "false", "finally", "fixed", "float", "for", "foreach", "goto", "if", "implicit", "in", "int", "interface",
        "internal", "is", "lock", "long", "namespace", "new", "null", "object", "operator", "out", "override",
        "params", "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "short",
        "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true", "try", "typeof",
        "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual", "void", "volatile", "while",
        "add", "alias", "and", "ascending", "async", "await", "by", "descending", "dynamic", "equals", "file",
        "from", "get", "global", "group", "init", "into", "join", "let", "managed", "nameof", "nint", "not",
        "notnull", "nuint", "on", "or", "orderby", "partial", "record", "remove", "required", "scoped", "select",
        "set", "unmanaged", "value", "var", "when", "where", "with", "yield",
    };

    public static bool IsIdentifier(string? value)
    {
        if (string.IsNullOrEmpty(value) || value![0] == '@' || Keywords.Contains(value)) return false;
        if (!(value[0] == '_' || char.IsLetter(value[0]))) return false;
        for (var index = 1; index < value.Length; index++)
            if (!(value[index] == '_' || char.IsLetterOrDigit(value[index]))) return false;
        return true;
    }

    public static string Identifier(string value)
    {
        if (string.IsNullOrEmpty(value)) throw new ArgumentException("An identifier is required.", nameof(value));
        return Keywords.Contains(value) ? "@" + value : value;
    }

    public static string StringLiteral(string value)
    {
        if (value is null) throw new ArgumentNullException(nameof(value));
        var builder = new StringBuilder(value.Length + 2).Append('"');
        foreach (var character in value)
        {
            switch (character)
            {
                case '"': builder.Append("\\\""); break;
                case '\\': builder.Append("\\\\"); break;
                case '\0': builder.Append("\\0"); break;
                case '\a': builder.Append("\\a"); break;
                case '\b': builder.Append("\\b"); break;
                case '\f': builder.Append("\\f"); break;
                case '\n': builder.Append("\\n"); break;
                case '\r': builder.Append("\\r"); break;
                case '\t': builder.Append("\\t"); break;
                case '\v': builder.Append("\\v"); break;
                default:
                    if (char.IsControl(character) || character is '\u2028' or '\u2029')
                        builder.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                    else builder.Append(character);
                    break;
            }
        }
        return builder.Append('"').ToString();
    }

    public static bool TryNumericLiteral(string raw, string underlyingType, out string literal, out string error)
    {
        literal = string.Empty;
        error = string.Empty;
        const NumberStyles style = NumberStyles.AllowLeadingSign;
        var invariant = CultureInfo.InvariantCulture;
        switch (underlyingType)
        {
            case "sbyte" when sbyte.TryParse(raw, style, invariant, out var value): literal = $"(sbyte){value.ToString(invariant)}"; return true;
            case "byte" when byte.TryParse(raw, style, invariant, out var value): literal = $"(byte){value.ToString(invariant)}"; return true;
            case "short" when short.TryParse(raw, style, invariant, out var value): literal = $"(short){value.ToString(invariant)}"; return true;
            case "ushort" when ushort.TryParse(raw, style, invariant, out var value): literal = $"(ushort){value.ToString(invariant)}"; return true;
            case "int" when int.TryParse(raw, style, invariant, out var value): literal = value.ToString(invariant); return true;
            case "uint" when uint.TryParse(raw, style, invariant, out var value): literal = value.ToString(invariant) + "U"; return true;
            case "long" when long.TryParse(raw, style, invariant, out var value): literal = value.ToString(invariant) + "L"; return true;
            case "ulong" when ulong.TryParse(raw, style, invariant, out var value): literal = value.ToString(invariant) + "UL"; return true;
            case "decimal" when decimal.TryParse(raw, NumberStyles.Float, invariant, out var value): literal = value.ToString("G29", invariant) + "M"; return true;
            default: error = $"'{raw}' is outside the range or literal form supported by '{underlyingType}'."; return false;
        }
    }
}
