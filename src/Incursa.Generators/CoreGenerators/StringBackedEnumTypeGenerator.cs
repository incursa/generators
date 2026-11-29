// Licensed under the Apache License, Version 2.0.
// See LICENSE file in the project root for full license information.

namespace Incursa.Generators;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.CodeAnalysis.CSharp;

#pragma warning disable MA0051 // Source-generation templates are intentionally emitted by cohesive methods.

public static class StringBackedEnumTypeGenerator
{
    private const int MatchMethodThreshold = 25;

    public enum DefaultValueBehavior
    {
        Legacy,
        Invalid,
    }

    public enum AdditionalPropertyStorage
    {
        Legacy,
        Catalog,
    }

    public enum ParsingComparison
    {
        OrdinalIgnoreCase,
        Ordinal,
    }

    public readonly struct AdditionalPropertyDefinition
    {
        public AdditionalPropertyDefinition(string type, string name, bool required)
        {
            Type = type;
            Name = name;
            Required = required;
        }

        public string Type { get; }

        public string Name { get; }

        public bool Required { get; }
    }

    public readonly struct EnumValueDefinition
    {
        public EnumValueDefinition(
            string value,
            string name,
            string? displayName,
            string? documentation,
            IReadOnlyDictionary<string, string> catalogPropertyLiterals)
        {
            Value = value;
            Name = name;
            DisplayName = displayName;
            Documentation = documentation;
            CatalogPropertyLiterals = catalogPropertyLiterals;
        }

        public string Value { get; }

        public string Name { get; }

        public string? DisplayName { get; }

        public string? Documentation { get; }

        public IReadOnlyDictionary<string, string> CatalogPropertyLiterals { get; }
    }

    public static GeneratorParams? GetParams(XElement xml, IBgLogger? logger, string sourceFilePath)
    {
        if (xml is null)
        {
            throw new ArgumentNullException(nameof(xml));
        }

        IReadOnlyDictionary<string, string> attributes = xml.GetAttributeDict();
        var defaultBehavior = ParseDefaultBehavior(attributes.TryGetValue("defaultBehavior"));
        var propertyStorage = ParsePropertyStorage(attributes.TryGetValue("propertyStorage"));
        var comparison = ParseComparison(attributes.TryGetValue("stringComparison"));
        var trimInput = bool.TryParse(attributes.TryGetValue("trimInput"), out var trim) && trim;

        var additionalProperties = xml.Elements("Property")
            .Select(e => e.GetAttributeDict())
            .Select(a =>
            {
                var type = GetRequiredAttribute(a, "type", sourceFilePath, "Property");
                if (!TryNormalizeCatalogType(type, out var normalizedType))
                {
                    normalizedType = type;
                }

                return new AdditionalPropertyDefinition(
                    normalizedType,
                    GetRequiredAttribute(a, "name", sourceFilePath, "Property"),
                    bool.TryParse(a.TryGetValue("required"), out var required) && required);
            })
            .ToList();

        var enumValues = new List<EnumValueDefinition>();
        foreach (var element in xml.Elements("Value"))
        {
            var valueAttributes = element.GetAttributeDict();
            var propertyLiterals = new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (var property in element.Elements("Property"))
            {
                var propertyAttributes = property.GetAttributeDict();
                var propertyName = GetRequiredAttribute(propertyAttributes, "name", sourceFilePath, "Value/Property");
                var definition = additionalProperties.FirstOrDefault(p => string.Equals(p.Name, propertyName, StringComparison.Ordinal));
                if (string.IsNullOrEmpty(definition.Name))
                {
                    throw new InvalidOperationException($"Unknown catalog property '{propertyName}' on member '{valueAttributes.TryGetValue("name")}' in '{sourceFilePath}'.");
                }

                var rawValue = GetRequiredAttribute(propertyAttributes, "value", sourceFilePath, $"Value '{valueAttributes.TryGetValue("name")}'/Property '{propertyName}'");
                if (!TryFormatCatalogTextLiteral(rawValue, definition.Type, out var literal, out var error))
                {
                    throw new InvalidOperationException($"Invalid value for member '{valueAttributes.TryGetValue("name")}', property '{propertyName}' in '{sourceFilePath}': {error}");
                }

                propertyLiterals.Add(propertyName, literal);
            }

            enumValues.Add(new EnumValueDefinition(
                GetRequiredAttribute(valueAttributes, "value", sourceFilePath, "Value"),
                GetRequiredAttribute(valueAttributes, "name", sourceFilePath, "Value"),
                valueAttributes.TryGetValue("display") ?? GetRequiredAttribute(valueAttributes, "name", sourceFilePath, "Value"),
                valueAttributes.TryGetValue("documentation"),
                propertyLiterals));
        }

        return new GeneratorParams(
            GetRequiredAttribute(attributes, "name", sourceFilePath, "StringEnum"),
            GetRequiredAttribute(attributes, "namespace", sourceFilePath, "StringEnum"),
            true,
            enumValues,
            additionalProperties,
            sourceFilePath,
            null,
            defaultBehavior,
            propertyStorage,
            comparison,
            trimInput);
    }

    public static string? Generate(GeneratorParams? structToGenerate, IBgLogger? logger)
    {
        if (structToGenerate is not { } generatorParams)
        {
            return null;
        }

        ValidateParameters(generatorParams);
        return GenerateMainFile(generatorParams);
    }

    public static string? GenerateDataFile(GeneratorParams? structToGenerate, IBgLogger? logger)
    {
        if (structToGenerate is not { } generatorParams)
        {
            return null;
        }

        ValidateParameters(generatorParams);
        return GenerateData(generatorParams);
    }

    public static string? GenerateConvertersFile(GeneratorParams? structToGenerate, IBgLogger? logger)
    {
        if (structToGenerate is not { } generatorParams)
        {
            return null;
        }

        ValidateParameters(generatorParams);
        return GenerateConverters(generatorParams);
    }

    public static string? GenerateValueConverter(GeneratorParams? structToGenerate, IBgLogger? logger)
    {
        if (!structToGenerate.HasValue)
        {
            return null;
        }

        return ValueConverterGenerator.GenerateStringBackedEnumConverter(
            structToGenerate.Value.Name,
            structToGenerate.Value.Namespace);
    }

    internal static bool TryNormalizeCatalogType(string? type, out string normalizedType)
    {
        normalizedType = string.Empty;
        if (string.IsNullOrWhiteSpace(type))
        {
            return false;
        }

        var candidate = type!.Trim();
        var nullable = candidate.EndsWith("?", StringComparison.Ordinal);
        var underlying = nullable ? candidate.Substring(0, candidate.Length - 1) : candidate;
        switch (underlying)
        {
            case "string":
            case "bool":
            case "sbyte":
            case "byte":
            case "short":
            case "ushort":
            case "int":
            case "uint":
            case "long":
            case "ulong":
            case "decimal":
                normalizedType = underlying + (nullable ? "?" : string.Empty);
                return true;
            default:
                return false;
        }
    }

    internal static bool TryFormatCatalogLiteral(JsonElement element, string type, out string literal, out string error)
    {
        literal = string.Empty;
        error = string.Empty;
        var nullable = type.EndsWith("?", StringComparison.Ordinal);
        var underlying = nullable ? type.Substring(0, type.Length - 1) : type;

        if (element.ValueKind == JsonValueKind.Null)
        {
            if (nullable)
            {
                literal = "null";
                return true;
            }

            error = $"null is not valid for non-nullable type '{type}'.";
            return false;
        }

        if (string.Equals(underlying, "string", StringComparison.Ordinal))
        {
            if (element.ValueKind != JsonValueKind.String)
            {
                error = $"expected a JSON string for type '{type}'.";
                return false;
            }

            literal = QuoteString(element.GetString()!);
            return true;
        }

        if (string.Equals(underlying, "bool", StringComparison.Ordinal))
        {
            if (element.ValueKind is not JsonValueKind.True and not JsonValueKind.False)
            {
                error = $"expected a JSON boolean for type '{type}'.";
                return false;
            }

            literal = element.GetBoolean() ? "true" : "false";
            return true;
        }

        if (element.ValueKind != JsonValueKind.Number)
        {
            error = $"expected a JSON number for type '{type}'.";
            return false;
        }

        return TryFormatNumericLiteral(element.GetRawText(), underlying, out literal, out error);
    }

    private static bool TryFormatCatalogTextLiteral(string? rawValue, string type, out string literal, out string error)
    {
        literal = string.Empty;
        error = string.Empty;
        var nullable = type.EndsWith("?", StringComparison.Ordinal);
        var underlying = nullable ? type.Substring(0, type.Length - 1) : type;

        if (rawValue == null || string.Equals(rawValue, "null", StringComparison.OrdinalIgnoreCase))
        {
            if (nullable)
            {
                literal = "null";
                return true;
            }

            error = $"null is not valid for non-nullable type '{type}'.";
            return false;
        }

        if (string.Equals(underlying, "string", StringComparison.Ordinal))
        {
            literal = QuoteString(rawValue);
            return true;
        }

        if (string.Equals(underlying, "bool", StringComparison.Ordinal))
        {
            if (!bool.TryParse(rawValue, out var boolean))
            {
                error = $"'{rawValue}' is not a boolean.";
                return false;
            }

            literal = boolean ? "true" : "false";
            return true;
        }

        return TryFormatNumericLiteral(rawValue, underlying, out literal, out error);
    }

    private static bool TryFormatNumericLiteral(string raw, string underlyingType, out string literal, out string error)
    {
        literal = string.Empty;
        error = string.Empty;
        const NumberStyles integerStyle = NumberStyles.AllowLeadingSign;
        var invariant = CultureInfo.InvariantCulture;

        switch (underlyingType)
        {
            case "sbyte" when sbyte.TryParse(raw, integerStyle, invariant, out var sbyteValue):
                literal = $"(sbyte){sbyteValue.ToString(invariant)}";
                return true;
            case "byte" when byte.TryParse(raw, integerStyle, invariant, out var byteValue):
                literal = $"(byte){byteValue.ToString(invariant)}";
                return true;
            case "short" when short.TryParse(raw, integerStyle, invariant, out var shortValue):
                literal = $"(short){shortValue.ToString(invariant)}";
                return true;
            case "ushort" when ushort.TryParse(raw, integerStyle, invariant, out var ushortValue):
                literal = $"(ushort){ushortValue.ToString(invariant)}";
                return true;
            case "int" when int.TryParse(raw, integerStyle, invariant, out var intValue):
                literal = intValue.ToString(invariant);
                return true;
            case "uint" when uint.TryParse(raw, integerStyle, invariant, out var uintValue):
                literal = uintValue.ToString(invariant) + "U";
                return true;
            case "long" when long.TryParse(raw, integerStyle, invariant, out var longValue):
                literal = longValue.ToString(invariant) + "L";
                return true;
            case "ulong" when ulong.TryParse(raw, integerStyle, invariant, out var ulongValue):
                literal = ulongValue.ToString(invariant) + "UL";
                return true;
            case "decimal" when decimal.TryParse(raw, NumberStyles.Float, invariant, out var decimalValue):
                literal = decimalValue.ToString("G29", invariant) + "M";
                return true;
            default:
                error = $"'{raw}' is outside the range or literal form supported by '{underlyingType}'.";
                return false;
        }
    }

    private static string GenerateMainFile(GeneratorParams relatedClass)
    {
        var enumCount = relatedClass.ValueDefinitions.Count;
        if (enumCount == 0)
        {
            return string.Empty;
        }

        var invalidDefault = relatedClass.DefaultBehavior == DefaultValueBehavior.Invalid;
        var catalogProperties = relatedClass.PropertyStorage == AdditionalPropertyStorage.Catalog;
        var sb = new StringBuilder();
        var additionalPropertiesDeclaration = string.Empty;
        var additionalPropertiesInit = string.Empty;
        var processValueSignature = "static partial void ProcessValue(int index);";

        if (relatedClass.PropertyDefinitions.Count > 0)
        {
            if (catalogProperties)
            {
                foreach (var property in relatedClass.PropertyDefinitions)
                {
                    sb.Append("    public ").Append(property.Type).Append(' ').Append(property.Name)
                        .Append(" => ").Append(property.Name).Append("Values[")
                        .Append(invalidDefault ? "GetDefinedArrayIndex()" : "this.index")
                        .AppendLine("];");
                }

                additionalPropertiesDeclaration = sb.ToString();
                sb.Clear();
            }
            else
            {
                foreach (var property in relatedClass.PropertyDefinitions)
                {
                    sb.Append("    public ").Append(property.Type).Append(' ').Append(property.Name).AppendLine(" { get; init; }");
                }

                additionalPropertiesDeclaration = sb.ToString();
                sb.Clear();

                for (var i = 0; i < relatedClass.PropertyDefinitions.Count; i++)
                {
                    if (i > 0)
                    {
                        sb.Append(", ");
                    }

                    var property = relatedClass.PropertyDefinitions[i];
                    sb.Append("out ").Append(property.Type).Append(' ').Append(property.Name.ToLowerInvariant());
                }

                processValueSignature = $"private static partial void ProcessValue(int index, {sb});";
                sb.Clear();

                sb.Append("        ProcessValue(")
                    .Append(invalidDefault ? "GetDefinedArrayIndex()" : "this.index")
                    .Append(", ");
                for (var i = 0; i < relatedClass.PropertyDefinitions.Count; i++)
                {
                    if (i > 0)
                    {
                        sb.Append(", ");
                    }

                    sb.Append("out var ").Append(relatedClass.PropertyDefinitions[i].Name.ToLowerInvariant());
                }

                sb.AppendLine(");");
                foreach (var property in relatedClass.PropertyDefinitions)
                {
                    sb.Append("        ").Append(property.Name).Append(" = ").Append(property.Name.ToLowerInvariant()).AppendLine(";");
                }

                additionalPropertiesInit = sb.ToString();
                sb.Clear();
            }
        }

        var matchMethods = enumCount <= MatchMethodThreshold ? GenerateMatchMethods(relatedClass) : string.Empty;
        var licenseHeaderSection = string.IsNullOrEmpty(relatedClass.LicenseHeader) ? string.Empty : $"{relatedClass.LicenseHeader}\n\n";
        var valueIndexExpression = invalidDefault ? "GetDefinedArrayIndex()" : "this.index";
        var validityMembers = invalidDefault
            ? $$"""
    public bool IsDefined => (uint)(this.index - 1) < (uint){{relatedClass.Name}}.values.Length;

    private int GetDefinedArrayIndex()
    {
        if (!IsDefined)
        {
            throw new InvalidOperationException("The default {{relatedClass.Name}} value is not a defined catalog member.");
        }

        return this.index - 1;
    }

"""
            : string.Empty;
        var parseInput = relatedClass.TrimInput ? "value.Trim()" : "value";

        return $$"""
// <auto-generated/>
{{licenseHeaderSection}}#nullable enable

namespace {{relatedClass.Namespace}};

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

[JsonConverter(typeof({{relatedClass.Name}}JsonConverter))]
[TypeConverter(typeof({{relatedClass.Name}}TypeConverter))]
[System.CodeDom.Compiler.GeneratedCode("StringBackedEnumGenerator", "1.0.0")]
public readonly partial record struct {{relatedClass.Name}}
        : IComparable,
          IComparable<{{relatedClass.Name}}>,
          IEquatable<{{relatedClass.Name}}>,
          IParsable<{{relatedClass.Name}}>
{
    private readonly int index;

{{additionalPropertiesDeclaration}}    private {{relatedClass.Name}}(int index)
    {
        this.index = index;
{{additionalPropertiesInit}}    }

{{validityMembers}}    public string Value => {{relatedClass.Name}}.values[{{valueIndexExpression}}];

    public string DisplayName => {{relatedClass.Name}}.displayNames[{{valueIndexExpression}}];

    public int Index => this.index;

    public static {{relatedClass.Name}} From(string value) => Parse(value);

    {{processValueSignature}}

    public override string ToString() => Value;

    public bool Equals({{relatedClass.Name}} other) => this.index == other.index;

    public override int GetHashCode() => this.index;

    public int CompareTo({{relatedClass.Name}} other) => string.Compare(Value, other.Value, StringComparison.Ordinal);

    public int CompareTo(object? obj)
    {
        if (obj is {{relatedClass.Name}} other)
        {
            return CompareTo(other);
        }

        return Value.CompareTo(obj);
    }

    public static bool operator <({{relatedClass.Name}} left, {{relatedClass.Name}} right) => left.CompareTo(right) < 0;

    public static bool operator <=({{relatedClass.Name}} left, {{relatedClass.Name}} right) => left.CompareTo(right) <= 0;

    public static bool operator >({{relatedClass.Name}} left, {{relatedClass.Name}} right) => left.CompareTo(right) > 0;

    public static bool operator >=({{relatedClass.Name}} left, {{relatedClass.Name}} right) => left.CompareTo(right) >= 0;

{{matchMethods}}    public static {{relatedClass.Name}}? TryParse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var normalized = {{parseInput}};
        return {{relatedClass.Name}}.indexByValue.TryGetValue(normalized, out var index) ? new {{relatedClass.Name}}(index) : null;
    }

    public static bool TryParse(string? value, out {{relatedClass.Name}} parsed) => TryParse(value, null, out parsed);

    public static {{relatedClass.Name}} Parse(string value) => Parse(value, null);

    public static {{relatedClass.Name}} Parse(string s, IFormatProvider? provider)
    {
        if (s is null)
        {
            throw new ArgumentNullException(nameof(s));
        }

        if (TryParse(s, provider, out {{relatedClass.Name}} parsed))
        {
            return parsed;
        }

        throw new ArgumentOutOfRangeException(nameof(s), $"The value '{s}' is not a valid {{relatedClass.Name}}.");
    }

    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, [MaybeNullWhen(false)] out {{relatedClass.Name}} result)
    {
        {{relatedClass.Name}}? parsed = TryParse(s);
        if (parsed.HasValue)
        {
            result = parsed.Value;
            return true;
        }

        result = default;
        return false;
    }
}

""";
    }

    private static string GenerateData(GeneratorParams relatedClass)
    {
        var enumCount = relatedClass.ValueDefinitions.Count;
        if (enumCount == 0)
        {
            return string.Empty;
        }

        var invalidDefault = relatedClass.DefaultBehavior == DefaultValueBehavior.Invalid;
        var identityOffset = invalidDefault ? 1 : 0;
        var sb = new StringBuilder();

        foreach (var value in relatedClass.ValueDefinitions)
        {
            sb.Append("    public const string ").Append(value.Name).Append("Value = ").Append(QuoteString(value.Value)).AppendLine(";");
        }

        var constValues = sb.ToString();
        sb.Clear();

        foreach (var value in relatedClass.ValueDefinitions)
        {
            sb.Append("    public const string ").Append(value.Name).Append("DisplayName = ")
                .Append(QuoteString(value.DisplayName ?? value.Name)).AppendLine(";");
        }

        var constDisplayNames = sb.ToString();
        sb.Clear();

        for (var i = 0; i < enumCount; i++)
        {
            var value = relatedClass.ValueDefinitions[i];
            if (!string.IsNullOrEmpty(value.Documentation))
            {
                sb.AppendLine("    /// <summary>");
                sb.Append("    /// ").AppendLine(EscapeXmlDocumentation(value.Documentation!));
                sb.AppendLine("    /// </summary>");
            }

            sb.Append("    public static readonly ").Append(relatedClass.Name).Append(' ').Append(value.Name)
                .Append(" = new(").Append(i + identityOffset).AppendLine(");");
        }

        var namedInstances = sb.ToString();
        sb.Clear();

        var valuesArray = GenerateStringArray(relatedClass.ValueDefinitions.Select(v => v.Value));
        var displayNamesArray = GenerateStringArray(relatedClass.ValueDefinitions.Select(v => v.DisplayName ?? v.Name));

        var catalogArrays = string.Empty;
        if (relatedClass.PropertyStorage == AdditionalPropertyStorage.Catalog)
        {
            foreach (var property in relatedClass.PropertyDefinitions)
            {
                sb.Append("    private static readonly ").Append(property.Type).Append("[] ").Append(property.Name)
                    .Append("Values = new ").Append(property.Type).AppendLine("[]");
                sb.AppendLine("    {");
                foreach (var value in relatedClass.ValueDefinitions)
                {
                    sb.Append("        ")
                        .Append(value.CatalogPropertyLiterals.TryGetValue(property.Name, out var literal) ? literal : "default!")
                        .AppendLine(",");
                }

                sb.AppendLine("    };");
                sb.AppendLine();
            }

            catalogArrays = sb.ToString();
            sb.Clear();
        }

        var comparer = relatedClass.Comparison == ParsingComparison.Ordinal ? "StringComparer.Ordinal" : "StringComparer.OrdinalIgnoreCase";
        var licenseHeaderSection = string.IsNullOrEmpty(relatedClass.LicenseHeader) ? string.Empty : $"{relatedClass.LicenseHeader}\n\n";

        return $$"""
// <auto-generated/>
{{licenseHeaderSection}}#nullable enable

namespace {{relatedClass.Namespace}};

using System;
using System.Collections.Generic;

public readonly partial record struct {{relatedClass.Name}}
{
{{constValues}}{{constDisplayNames}}{{namedInstances}}
    private static readonly string[] values = {{valuesArray}};

    private static readonly string[] displayNames = {{displayNamesArray}};

{{catalogArrays}}    private static readonly Dictionary<string, int> indexByValue = CreateIndex();

    public static IReadOnlyList<{{relatedClass.Name}}> AllValues { get; } = CreateAllValues();

    private static Dictionary<string, int> CreateIndex()
    {
        var dictionary = new Dictionary<string, int>({{relatedClass.Name}}.values.Length, {{comparer}});
{{GenerateIndexAssignments(relatedClass, identityOffset)}}        return dictionary;
    }

    private static {{relatedClass.Name}}[] CreateAllValues()
    {
        var values = new {{relatedClass.Name}}[{{relatedClass.Name}}.values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = new {{relatedClass.Name}}(i + {{identityOffset}});
        }

        return values;
    }
}

""";
    }

    private static string GenerateConverters(GeneratorParams relatedClass)
    {
        var invalidDefault = relatedClass.DefaultBehavior == DefaultValueBehavior.Invalid;
        var invalidJsonGuard = invalidDefault
            ? $$"""
            if (!value.IsDefined)
            {
                throw new JsonException("Cannot serialize an undefined {{relatedClass.Name}} value.");
            }

"""
            : string.Empty;
        var convertFromString = invalidDefault
            ? $"return {relatedClass.Name}.Parse(s);"
            : $"return {relatedClass.Name}.TryParse(s) ?? default;";
        var licenseHeaderSection = string.IsNullOrEmpty(relatedClass.LicenseHeader) ? string.Empty : $"{relatedClass.LicenseHeader}\n\n";

        return $$"""
// <auto-generated/>
{{licenseHeaderSection}}#nullable enable

namespace {{relatedClass.Namespace}};

using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

public readonly partial record struct {{relatedClass.Name}}
{
    [System.CodeDom.Compiler.GeneratedCode("StringBackedEnumGenerator", "1.0.0")]
    public class {{relatedClass.Name}}JsonConverter : JsonConverter<{{relatedClass.Name}}>
    {
        public override {{relatedClass.Name}} Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var value = reader.GetString();
            if (!string.IsNullOrEmpty(value) && {{relatedClass.Name}}.TryParse(value, out var result))
            {
                return result;
            }

            throw new JsonException($"Invalid value for {{relatedClass.Name}}: {value}");
        }

        public override void Write(Utf8JsonWriter writer, {{relatedClass.Name}} value, JsonSerializerOptions options)
        {
{{invalidJsonGuard}}            writer.WriteStringValue(value.Value);
        }

        public override void WriteAsPropertyName(Utf8JsonWriter writer, {{relatedClass.Name}} value, JsonSerializerOptions options)
        {
{{invalidJsonGuard}}            writer.WritePropertyName(value.Value);
        }

        public override {{relatedClass.Name}} ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            this.Read(ref reader, typeToConvert, options);
    }

    [System.CodeDom.Compiler.GeneratedCode("StringBackedEnumGenerator", "1.0.0")]
    public class {{relatedClass.Name}}TypeConverter : TypeConverter
    {
        public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) =>
            sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

        public override bool CanConvertTo(ITypeDescriptorContext? context, [NotNullWhen(true)] Type? destinationType) =>
            destinationType == typeof(string) || base.CanConvertTo(context, destinationType);

        public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
        {
            if (value is string s)
            {
                {{convertFromString}}
            }

            return base.ConvertFrom(context, culture, value) ?? default({{relatedClass.Name}});
        }

        public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
        {
            if (value is {{relatedClass.Name}} type && destinationType == typeof(string))
            {
                return type.ToString();
            }

            return base.ConvertTo(context, culture, value, destinationType);
        }
    }
}

""";
    }

    private static string GenerateMatchMethods(GeneratorParams relatedClass)
    {
        var identityOffset = relatedClass.DefaultBehavior == DefaultValueBehavior.Invalid ? 1 : 0;
        var matchParams = string.Join(", ", relatedClass.ValueDefinitions.Select(value => $"Action case{value.Name}"));
        var matchTParams = string.Join(", ", relatedClass.ValueDefinitions.Select(value => $"Func<{relatedClass.Name}> case{value.Name}"));
        var matchCases = GenerateMatchCases(relatedClass, identityOffset, false, false);
        var matchTCases = GenerateMatchCases(relatedClass, identityOffset, true, false);
        var tryMatchCases = GenerateMatchCases(relatedClass, identityOffset, false, true);
        var tryMatchTCases = GenerateMatchCases(relatedClass, identityOffset, true, true);
        var parameterDocumentation = string.Join("\r\n", relatedClass.ValueDefinitions.Select(value => $"    /// <param name=\"case{value.Name}\">The delegate to execute for the {value.Name} case.</param>"));

        return $$"""
    /// <summary>
    /// Matches the current enum value against all possible cases and executes the corresponding delegate.
    /// </summary>
{{parameterDocumentation}}
    public void Match({{matchParams}})
    {
        switch (this.index)
        {
{{matchCases}}            default:
                throw new ArgumentOutOfRangeException(nameof(this.index), "Internal index is not valid.");
        }
    }

    /// <summary>
    /// Matches the current enum value against all possible cases and returns the corresponding result.
    /// </summary>
{{parameterDocumentation}}
    public {{relatedClass.Name}} Match({{matchTParams}})
    {
        switch (this.index)
        {
{{matchTCases}}            default:
                throw new ArgumentOutOfRangeException(nameof(this.index), "Internal index is not valid.");
        }
    }

    /// <summary>
    /// Attempts to match the current enum value and execute its delegate.
    /// </summary>
{{parameterDocumentation}}
    public bool TryMatch({{matchParams}})
    {
        switch (this.index)
        {
{{tryMatchCases}}            default:
                return false;
        }
    }

    /// <summary>
    /// Attempts to match the current enum value and return its delegate result.
    /// </summary>
{{parameterDocumentation}}
    /// <param name="result">The matching result, when one is found.</param>
    public bool TryMatch({{matchTParams}}, out {{relatedClass.Name}} result)
    {
        switch (this.index)
        {
{{tryMatchTCases}}            default:
                result = default;
                return false;
        }
    }

""";
    }

    private static string GenerateMatchCases(GeneratorParams relatedClass, int identityOffset, bool returnsValue, bool tryMatch)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < relatedClass.ValueDefinitions.Count; i++)
        {
            var value = relatedClass.ValueDefinitions[i];
            sb.Append("            case ").Append(i + identityOffset).AppendLine(":");
            if (returnsValue && tryMatch)
            {
                sb.Append("                result = case").Append(value.Name).AppendLine("();");
                sb.AppendLine("                return true;");
            }
            else if (returnsValue)
            {
                sb.Append("                return case").Append(value.Name).AppendLine("();");
            }
            else
            {
                sb.Append("                case").Append(value.Name).AppendLine("();");
                sb.AppendLine(tryMatch ? "                return true;" : "                return;");
            }
        }

        return sb.ToString();
    }

    private static string GenerateStringArray(IEnumerable<string> values)
    {
        var sb = new StringBuilder();
        sb.AppendLine("new string[]");
        sb.AppendLine("    {");
        foreach (var value in values)
        {
            sb.Append("        ").Append(QuoteString(value)).AppendLine(",");
        }

        sb.Append("    }");
        return sb.ToString();
    }

    private static string GenerateIndexAssignments(GeneratorParams relatedClass, int identityOffset)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < relatedClass.ValueDefinitions.Count; i++)
        {
            var lookupValue = relatedClass.TrimInput ? relatedClass.ValueDefinitions[i].Value.Trim() : relatedClass.ValueDefinitions[i].Value;
            sb.Append("        dictionary.Add(").Append(QuoteString(lookupValue)).Append(", ").Append(i + identityOffset).AppendLine(");");
        }

        return sb.ToString();
    }

    private static void ValidateParameters(GeneratorParams relatedClass)
    {
        var source = string.IsNullOrEmpty(relatedClass.SourceFilePath) ? "the definition" : $"'{relatedClass.SourceFilePath}'";
        ValidateIdentifier(relatedClass.Name, "type", source);
        foreach (var namespaceSegment in relatedClass.Namespace.Split('.'))
        {
            ValidateIdentifier(namespaceSegment, "namespace segment", source);
        }

        var propertyNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in relatedClass.PropertyDefinitions)
        {
            ValidateIdentifier(property.Name, "property", source);
            if (!propertyNames.Add(property.Name))
            {
                throw new InvalidOperationException($"Duplicate property name '{property.Name}' in {source}.");
            }

            if (relatedClass.PropertyStorage == AdditionalPropertyStorage.Catalog && !TryNormalizeCatalogType(property.Type, out _))
            {
                throw new InvalidOperationException($"Unsupported catalog property type '{property.Type}' for property '{property.Name}' in {source}.");
            }
        }

        var memberNames = new HashSet<string>(StringComparer.Ordinal);
        var valueComparer = relatedClass.Comparison == ParsingComparison.Ordinal ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
        var serializedValues = new HashSet<string>(valueComparer);
        foreach (var value in relatedClass.ValueDefinitions)
        {
            ValidateIdentifier(value.Name, "member", source);
            if (!memberNames.Add(value.Name))
            {
                throw new InvalidOperationException($"Duplicate member name '{value.Name}' in {source}.");
            }

            if (string.IsNullOrWhiteSpace(value.Value))
            {
                throw new InvalidOperationException($"Member '{value.Name}' in {source} must have a non-empty canonical value.");
            }

            var lookupValue = relatedClass.TrimInput ? value.Value.Trim() : value.Value;
            if (!serializedValues.Add(lookupValue))
            {
                throw new InvalidOperationException($"Duplicate serialized value '{value.Value}' for member '{value.Name}' in {source} under the configured comparer and normalization.");
            }

            if (relatedClass.PropertyStorage != AdditionalPropertyStorage.Catalog)
            {
                continue;
            }

            foreach (var propertyName in value.CatalogPropertyLiterals.Keys)
            {
                if (!propertyNames.Contains(propertyName))
                {
                    throw new InvalidOperationException($"Unknown property '{propertyName}' on member '{value.Name}' in {source}.");
                }
            }

            foreach (var property in relatedClass.PropertyDefinitions.Where(property => property.Required))
            {
                if (!value.CatalogPropertyLiterals.ContainsKey(property.Name))
                {
                    throw new InvalidOperationException($"Missing required property '{property.Name}' on member '{value.Name}' in {source}.");
                }
            }
        }
    }

    private static void ValidateIdentifier(string identifier, string kind, string source)
    {
        if (!SyntaxFacts.IsValidIdentifier(identifier))
        {
            throw new InvalidOperationException($"Invalid {kind} identifier '{identifier}' in {source}.");
        }
    }

    private static string GetRequiredAttribute(
        IReadOnlyDictionary<string, string> attributes,
        string name,
        string sourceFilePath,
        string elementName)
    {
        if (attributes.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value))
        {
            return value;
        }

        throw new InvalidOperationException($"Missing required XML attribute '{name}' on {elementName} in '{sourceFilePath}'.");
    }

    private static DefaultValueBehavior ParseDefaultBehavior(string? value) => value switch
    {
        null or "" or "legacy" => DefaultValueBehavior.Legacy,
        "invalid" => DefaultValueBehavior.Invalid,
        _ => throw new InvalidOperationException($"Unsupported defaultBehavior '{value}'. Expected 'legacy' or 'invalid'."),
    };

    private static AdditionalPropertyStorage ParsePropertyStorage(string? value) => value switch
    {
        null or "" or "legacy" => AdditionalPropertyStorage.Legacy,
        "catalog" => AdditionalPropertyStorage.Catalog,
        _ => throw new InvalidOperationException($"Unsupported propertyStorage '{value}'. Expected 'legacy' or 'catalog'."),
    };

    private static ParsingComparison ParseComparison(string? value) => value switch
    {
        null or "" or "ordinalIgnoreCase" => ParsingComparison.OrdinalIgnoreCase,
        "ordinal" => ParsingComparison.Ordinal,
        _ => throw new InvalidOperationException($"Unsupported stringComparison '{value}'. Expected 'ordinal' or 'ordinalIgnoreCase'."),
    };

    private static string QuoteString(string value)
    {
        var sb = new StringBuilder(value.Length + 2);
        sb.Append('"');
        foreach (var character in value)
        {
            switch (character)
            {
                case '\\':
                    sb.Append("\\\\");
                    break;
                case '"':
                    sb.Append("\\\"");
                    break;
                case '\r':
                    sb.Append("\\r");
                    break;
                case '\n':
                    sb.Append("\\n");
                    break;
                case '\t':
                    sb.Append("\\t");
                    break;
                case '\0':
                    sb.Append("\\0");
                    break;
                case '\b':
                    sb.Append("\\b");
                    break;
                case '\f':
                    sb.Append("\\f");
                    break;
                default:
                    if (char.IsControl(character) || character is '\u2028' or '\u2029')
                    {
                        sb.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        sb.Append(character);
                    }

                    break;
            }
        }

        return sb.Append('"').ToString();
    }

    private static string EscapeXmlDocumentation(string value) => value
        .Replace("&", "&amp;")
        .Replace("<", "&lt;")
        .Replace(">", "&gt;");

    public readonly record struct GeneratorParams
    {
        public readonly string Name;
        public readonly string FullyQualifiedName;
        public readonly string Namespace;
        public readonly bool IsPublic;
        public readonly IReadOnlyList<(string Value, string Name, string? DisplayName, string? Documentation)>? EnumValues;
        public readonly IReadOnlyList<(string Type, string Name)>? AdditionalProperties;
        public readonly string? SourceFilePath;
        public readonly string? LicenseHeader;
        public readonly DefaultValueBehavior DefaultBehavior;
        public readonly AdditionalPropertyStorage PropertyStorage;
        public readonly ParsingComparison Comparison;
        public readonly bool TrimInput;
        public readonly IReadOnlyList<EnumValueDefinition> ValueDefinitions;
        public readonly IReadOnlyList<AdditionalPropertyDefinition> PropertyDefinitions;

        public GeneratorParams(
            string name,
            string ns,
            bool isPublic,
            IReadOnlyList<(string Value, string Name, string? DisplayName, string? Documentation)>? enumValues,
            IReadOnlyList<(string Type, string Name)>? additionalProperties,
            string? sourceFilePath,
            string? licenseHeader = null)
        {
            Name = name;
            Namespace = ns;
            IsPublic = isPublic;
            FullyQualifiedName = string.Join(".", ns, name);
            EnumValues = enumValues;
            AdditionalProperties = additionalProperties;
            SourceFilePath = sourceFilePath;
            LicenseHeader = licenseHeader;
            DefaultBehavior = DefaultValueBehavior.Legacy;
            PropertyStorage = AdditionalPropertyStorage.Legacy;
            Comparison = ParsingComparison.OrdinalIgnoreCase;
            TrimInput = false;
            ValueDefinitions = enumValues is null
                ? Array.Empty<EnumValueDefinition>()
                : enumValues.Select(value => new EnumValueDefinition(value.Value, value.Name, value.DisplayName, value.Documentation, new Dictionary<string, string>(StringComparer.Ordinal))).ToList();
            PropertyDefinitions = additionalProperties is null
                ? Array.Empty<AdditionalPropertyDefinition>()
                : additionalProperties.Select(property => new AdditionalPropertyDefinition(property.Type, property.Name, false)).ToList();
        }

        public GeneratorParams(
            string name,
            string ns,
            bool isPublic,
            IReadOnlyList<EnumValueDefinition>? enumValues,
            IReadOnlyList<AdditionalPropertyDefinition>? additionalProperties,
            string? sourceFilePath,
            string? licenseHeader,
            DefaultValueBehavior defaultBehavior,
            AdditionalPropertyStorage propertyStorage,
            ParsingComparison comparison,
            bool trimInput)
        {
            Name = name;
            Namespace = ns;
            IsPublic = isPublic;
            FullyQualifiedName = string.Join(".", ns, name);
            ValueDefinitions = enumValues ?? Array.Empty<EnumValueDefinition>();
            PropertyDefinitions = additionalProperties ?? Array.Empty<AdditionalPropertyDefinition>();
            EnumValues = ValueDefinitions.Select(value => (value.Value, value.Name, value.DisplayName, value.Documentation)).ToList();
            AdditionalProperties = PropertyDefinitions.Select(property => (property.Type, property.Name)).ToList();
            SourceFilePath = sourceFilePath;
            LicenseHeader = licenseHeader;
            DefaultBehavior = defaultBehavior;
            PropertyStorage = propertyStorage;
            Comparison = comparison;
            TrimInput = trimInput;
        }
    }
}

#pragma warning restore MA0051
