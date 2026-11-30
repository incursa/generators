// Licensed under the Apache License, Version 2.0.
// See LICENSE file in the project root for full license information.

namespace Incursa.Generators;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

public static class NumberBackedEnumTypeGenerator
{
    public static GeneratorParams? GetParams(XElement xml, IBgLogger? logger, string sourceFilePath)
    {
        IReadOnlyDictionary<string, string> attributes = xml.GetAttributeDict();
        var numberType = attributes.TryGetValue("type") ?? "int";
        if (numberType is not ("sbyte" or "byte" or "short" or "ushort" or "int" or "uint" or "long" or "ulong"))
        {
            throw new InvalidDataException($"Number-backed enums support only bounded integral storage; '{numberType}' is not supported in '{sourceFilePath}'.");
        }

        var name = attributes.TryGetValue("name");
        var namespaceName = attributes.TryGetValue("namespace");
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(namespaceName))
        {
            throw new InvalidDataException($"Number-backed enum name and namespace are required in '{sourceFilePath}'.");
        }

        CSharpEmission.RequireIdentifier(name!, "type", sourceFilePath);
        CSharpEmission.RequireNamespace(namespaceName!, sourceFilePath);

        var identities = new HashSet<string>(StringComparer.Ordinal);
        var enumValues = new List<(string Value, string Name, string? DisplayName)>();
        foreach (var valueElement in xml.Elements("Value"))
        {
            var valueAttributes = valueElement.GetAttributeDict();
            var memberName = valueAttributes["name"];
            CSharpEmission.RequireIdentifier(memberName, "member", sourceFilePath);
            var rawValue = valueAttributes["value"];
            if (!CSharpEmission.TryNumericLiteral(rawValue, numberType, out var literal, out var error))
            {
                throw new InvalidDataException($"Invalid numeric identity for member '{memberName}' in '{sourceFilePath}': {error}");
            }

            if (!identities.Add(literal))
            {
                throw new InvalidDataException($"Duplicate numeric identity '{rawValue}' in '{sourceFilePath}'.");
            }

            enumValues.Add((literal, memberName, valueAttributes.TryGetValue("display") ?? memberName));
        }

        if (enumValues.Count == 0)
        {
            throw new InvalidDataException($"No enum values were found in '{sourceFilePath}'.");
        }

        var additionalProperties = xml.Elements("Property").Select(e => e.GetAttributeDict()).Select(a => (a["type"].ToString(), a["name"].ToString())).ToList();
        return new(name!, namespaceName!, true, numberType, enumValues, additionalProperties, sourceFilePath);
    }

    public static string? Generate(GeneratorParams? structToGenerate, IBgLogger? logger)
    {
        if (structToGenerate is { } sg)
        {
            return GenerateClass(sg);
        }

        return null;
    }

    public static string? GenerateValueConverter(GeneratorParams? structToGenerate, IBgLogger? logger)
    {
        if (structToGenerate is { } sg)
        {
            return ValueConverterGenerator.GenerateNumberBackedEnumConverter(
                sg.Name,
                sg.Namespace,
                sg.NumberType);
        }
        else
        {
            return null;
        }
    }

    private static string GenerateClass(GeneratorParams relatedClass)
    {
        var constValues = string.Join(
            "\r\n",
            relatedClass.EnumValues.Select(p => $"    public const {relatedClass.NumberType} {p.Name}Value = {p.Value};").Concat(
            relatedClass.EnumValues.Select(p => $"    public const string {p.Name}DisplayName = {CSharpEmission.StringLiteral(p.DisplayName ?? p.Name)};")));
        var enumDefinitions = string.Join("\r\n\r\n", relatedClass.EnumValues.Select((p, index) => $"    public static readonly {relatedClass.Name} {p.Name} = new({index + 1});"));
        var allValuesLine = string.Join("\r\n", relatedClass.EnumValues.Select(p => $"        {p.Name},"));
        var numericValues = string.Join(", ", relatedClass.EnumValues.Select(p => p.Name + "Value"));
        var displayNames = string.Join(", ", relatedClass.EnumValues.Select(p => p.Name + "DisplayName"));

        var matchCases = string.Join("\r\n", relatedClass.EnumValues.Select(p => $$"""
                    case {{p.Name}}Value:
                        case{{p.Name}}();
                        return;
            """));

        var matchTCases = string.Join("\r\n", relatedClass.EnumValues.Select(p => $$"""
                    case {{p.Name}}Value:
                        return case{{p.Name}}();
            """));

        var tryMatchCases = string.Join("\r\n", relatedClass.EnumValues.Select(p => $$"""
                    case {{p.Name}}Value:
                        case{{p.Name}}();
                        return true;
            """));

        var tryMatchTCases = string.Join("\r\n", relatedClass.EnumValues.Select(p => $$"""
                    case {{p.Name}}Value:
                        result = case{{p.Name}}();
                        return true;
            """));
        var matchParams = string.Join(", ", relatedClass.EnumValues.Select(p => $"Action case{p.Name}"));
        var matchTParams = string.Join(", ", relatedClass.EnumValues.Select(p => $"Func<T> case{p.Name}"));

        var additionalProperties = string.Empty;
        var constructorInit = "        ProcessValue(this.Value);";
        var processValueSignature = $"static partial void ProcessValue({relatedClass.NumberType} value);";
        if (relatedClass.AdditionalProperties is { Count: > 0 })
        {
            additionalProperties = "\r\n\r\n" + string.Join("\r\n\r\n", relatedClass.AdditionalProperties.Select(p => $"    public {p.Type} {p.Name} {{ get; init; }}"));
            var outParams = string.Join(", ", relatedClass.AdditionalProperties.Select(p => $"out {p.Type} {p.Name.ToLowerInvariant()}"));
            processValueSignature = $"private static partial void ProcessValue({relatedClass.NumberType} value, {outParams});";
            constructorInit = $$"""
                    ProcessValue(this.Value, {{string.Join(", ", relatedClass.AdditionalProperties.Select(p => $"out {p.Type} {p.Name.ToLowerInvariant()}"))}});
            {{string.Join("\r\n", relatedClass.AdditionalProperties.Select(p => $"        this.{p.Name} = {p.Name.ToLowerInvariant()};"))}}
            """;
        }

        // For NumberBackedEnum, we don't add any interfaces - just the partial type
        var licenseHeader = relatedClass.LicenseHeader ?? string.Empty;

        return $$"""
// <auto-generated/>
{{licenseHeader}}

#nullable enable

namespace {{relatedClass.Namespace}};

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Numerics;

[JsonConverter(typeof({{relatedClass.Name}}JsonConverter))]
[TypeConverter(typeof({{relatedClass.Name}}TypeConverter))]
public readonly partial record struct {{relatedClass.Name}}
{
{{constValues}}

    private static readonly {{relatedClass.NumberType}}[] values = [{{numericValues}}];

    private static readonly string[] displayNames = [{{displayNames}}];

{{enumDefinitions}}

{{additionalProperties}}

    private readonly int index;

    private {{relatedClass.Name}}([ConstantExpected] int index)
    {
        this.index = index;
{{constructorInit}}
    }

    public static IReadOnlyList<{{relatedClass.Name}}> AllValues { get; } = new {{relatedClass.Name}}[]
    {
{{allValuesLine}}
    };

    public bool IsDefined => (uint)(this.index - 1) < (uint)values.Length;

    public {{relatedClass.NumberType}} Value => values[this.GetOffset()];

    public string DisplayName => displayNames[this.GetOffset()];

    private int GetOffset()
    {
        if (!this.IsDefined)
        {
            throw new InvalidOperationException("The catalog value is undefined.");
        }

        return this.index - 1;
    }

    {{processValueSignature}}

    public override string ToString() => this.Value.ToString(CultureInfo.InvariantCulture);

    public bool Equals({{relatedClass.Name}} other)
    {
        return this.index == other.index;
    }

    public override int GetHashCode()
    {
        return this.IsDefined ? this.Value.GetHashCode() : 0;
    }

    public int CompareTo({{relatedClass.Name}} other)
    {
        if (!this.IsDefined) return other.IsDefined ? -1 : 0;
        return other.IsDefined ? this.Value.CompareTo(other.Value) : 1;
    }

    public int CompareTo(object? obj)
    {
        if (obj is null) return 1;
        if (obj is not {{relatedClass.Name}} id) throw new ArgumentException("Object must be a {{relatedClass.Name}}.", nameof(obj));
        return this.CompareTo(id);
    }

    /// <summary>
    /// Matches the current enum value against all possible cases and executes the corresponding delegate.
    /// Throws <see cref="ArgumentOutOfRangeException"/> if no match is found.
    /// </summary>
    /// <param name="{{string.Join(", ", relatedClass.EnumValues.Select(p => $"case{p.Name}"))}}">The delegates to execute for each case.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the current value is not handled by any case.</exception>
    public void Match({{matchParams}})
    {
        switch (this.Value)
        {
{{matchCases}}
            default:
                throw new ArgumentOutOfRangeException(null, this, "The catalog value is not declared.");
        }
    }

    /// <summary>
    /// Matches the current enum value against all possible cases and returns the result of executing the corresponding delegate.
    /// Throws <see cref="ArgumentOutOfRangeException"/> if no match is found.
    /// </summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="{{string.Join(", ", relatedClass.EnumValues.Select(p => $"case{p.Name}"))}}">The delegates to execute for each case.</param>
    /// <returns>The result of executing the matching delegate.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the current value is not handled by any case.</exception>
    public T Match<T>({{matchTParams}})
    {
        switch (this.Value)
        {
{{matchTCases}}
            default:
                throw new ArgumentOutOfRangeException(null, this, "The catalog value is not declared.");
        }
    }

    /// <summary>
    /// Attempts to match the current enum value against all possible cases and executes the corresponding delegate.
    /// Returns false if no match is found.
    /// </summary>
    /// <param name="{{string.Join(", ", relatedClass.EnumValues.Select(p => $"case{p.Name}"))}}">The delegates to execute for each case.</param>
    /// <returns>True if a match was found and the corresponding delegate was executed, false otherwise.</returns>
    public bool TryMatch({{matchParams}})
    {
        switch (this.Value)
        {
{{tryMatchCases}}
            default:
                return false;
        }
    }

    /// <summary>
    /// Attempts to match the current enum value against all possible cases and returns the result of executing the corresponding delegate.
    /// Returns false if no match is found.
    /// </summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="{{string.Join(", ", relatedClass.EnumValues.Select(p => $"case{p.Name}"))}}">The delegates to execute for each case.</param>
    /// <param name="result">The result of executing the matching delegate, if a match was found.</param>
    /// <returns>True if a match was found and the corresponding delegate was executed, false otherwise.</returns>
    public bool TryMatch<T>({{matchTParams}}, out T result)
    {
        switch (this.Value)
        {
{{tryMatchTCases}}
            default:
                result = default!;
                return false;
        }
    }

    public static {{relatedClass.Name}}? TryFromValue({{relatedClass.NumberType}} value)
    {
        for (var offset = 0; offset < values.Length; offset++)
        {
            if (values[offset] == value) return new {{relatedClass.Name}}(offset + 1);
        }

        return null;
    }

    public static {{relatedClass.Name}} FromValue({{relatedClass.NumberType}} value)
    {
        return TryFromValue(value) ?? throw new ArgumentOutOfRangeException($"The value {value} is not a valid {{relatedClass.Name}}.");
    }

    public static {{relatedClass.Name}}? TryParse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if ({{relatedClass.NumberType}}.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out {{relatedClass.NumberType}} numericValue))
        {
            return TryFromValue(numericValue);
        }

        return null;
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
        else
        {
            throw new ArgumentOutOfRangeException($"The value {s} is not a valid {{relatedClass.Name}}.");
        }
    }

    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, [MaybeNullWhen(false)] out {{relatedClass.Name}} result)
    {
        if (string.IsNullOrWhiteSpace(s))
        {
            result = default;
            return false;
        }

        {{relatedClass.Name}}? parsed = {{relatedClass.NumberType}}.TryParse(s, NumberStyles.Integer, provider ?? CultureInfo.InvariantCulture, out var numericValue)
            ? TryFromValue(numericValue)
            : null;
        if (parsed.HasValue)
        {
            result = parsed.Value;
            return true;
        }

        result = default;
        return false;
    }

    public class {{relatedClass.Name}}JsonConverter : JsonConverter<{{relatedClass.Name}}>
    {
        public override {{relatedClass.Name}} Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Number)
            {
                var numericValue = JsonSerializer.Deserialize<{{relatedClass.NumberType}}>(ref reader, options);
                return FromValue(numericValue);
            }

            if (reader.TokenType == JsonTokenType.String && TryParse(reader.GetString(), out var result)) return result;
            throw new JsonException("Expected a declared numeric catalog identity.");
        }

        public override void Write(Utf8JsonWriter writer, {{relatedClass.Name}} value, JsonSerializerOptions options)
        {
            if (!value.IsDefined) throw new JsonException("Cannot serialize an undefined catalog value.");
            JsonSerializer.Serialize(writer, value.Value, options);
        }

        public override void WriteAsPropertyName(Utf8JsonWriter writer, {{relatedClass.Name}} value, JsonSerializerOptions options) =>
            writer.WritePropertyName(value.ToString());

        public override {{relatedClass.Name}} ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (TryParse(reader.GetString(), out var result)) return result;
            throw new JsonException("Expected a declared numeric catalog identity.");
        }
    }

    // TypeConverter for {{relatedClass.Name}} to and from string
    public class {{relatedClass.Name}}TypeConverter : TypeConverter
    {
        public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) =>
            sourceType == typeof(string) || sourceType == typeof({{relatedClass.NumberType}}) || base.CanConvertFrom(context, sourceType);

        public override bool CanConvertTo(ITypeDescriptorContext? context, [NotNullWhen(true)] Type? destinationType) =>
            destinationType == typeof(string) || destinationType == typeof({{relatedClass.NumberType}}) || base.CanConvertTo(context, destinationType);

        public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
        {
            if (value is string s)
            {
                return {{relatedClass.Name}}.TryParse(s) ?? throw new FormatException($"'{s}' is not a declared {{relatedClass.Name}} identity.");
            }
            else if (value is {{relatedClass.NumberType}} numericValue)
            {
                return {{relatedClass.Name}}.FromValue(numericValue);
            }

            return base.ConvertFrom(context, culture, value);
        }

        public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
        {
            if (value is {{relatedClass.Name}} type)
            {
                if (destinationType == typeof(string))
                {
                    return type.ToString();
                }
                else if (destinationType == typeof({{relatedClass.NumberType}}))
                {
                    return type.Value;
                }
            }

            return base.ConvertTo(context, culture, value, destinationType);
        }
    }
}

""";
    }

    public readonly record struct GeneratorParams
    {
        public readonly string Name;
        public readonly string FullyQualifiedName;
        public readonly string Namespace;
        public readonly string NumberType;
        public readonly bool IsPublic;
        public readonly IReadOnlyList<(string Value, string Name, string? DisplayName)> EnumValues;
        public readonly IReadOnlyList<(string Type, string Name)> AdditionalProperties;
        public readonly string? SourceFilePath;
        public readonly string? LicenseHeader;

        public GeneratorParams(string name, string ns, bool isPublic, string numberType,
            IReadOnlyList<(string Value, string Name, string? DisplayName)>? enumValues,
            IReadOnlyList<(string Type, string Name)>? additionalProperties,
            string? sourceFilePath,
            string? licenseHeader = null)
        {
            this.Name = name;
            this.Namespace = ns;
            this.IsPublic = isPublic;
            this.NumberType = numberType;
            this.FullyQualifiedName = string.Join(".", ns, name);
            this.EnumValues = enumValues ?? Array.Empty<(string Value, string Name, string? DisplayName)>();
            this.AdditionalProperties = additionalProperties ?? Array.Empty<(string Type, string Name)>();
            this.SourceFilePath = sourceFilePath;
            this.LicenseHeader = licenseHeader;
        }
    }
}
