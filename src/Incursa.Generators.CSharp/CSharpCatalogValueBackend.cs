namespace Incursa.Generators;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using Incursa.Generators.Engine;

#pragma warning disable MA0048
#pragma warning disable MA0051
#pragma warning disable MA0006

/// <summary>Reference C# lowering for portable Generator v2 rich catalogs.</summary>
public sealed class CSharpCatalogValueBackend : SemanticIrBackend
{
    private readonly CSharpTargetCapabilities target;

    public CSharpCatalogValueBackend()
        : this(default)
    {
    }

    public CSharpCatalogValueBackend(CSharpTargetCapabilities target)
        : base(CreateProfile(target))
    {
        this.target = target;
    }

    protected override IReadOnlyList<GeneratedArtifact> EmitValidated(
        SemanticIrModel model,
        ICollection<GenerationDiagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        var artifacts = new List<GeneratedArtifact>();
        var names = new Dictionary<string, SemanticIrDefinition>(StringComparer.Ordinal);
        foreach (var definition in model.Definitions.Where(static item => item.Family == PortableDefinitionFamily.Catalog))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var lowered = CSharpAtomicValueEmitter.LowerName(definition.Id);
            if (names.TryGetValue(lowered.FullName, out var previous))
            {
                diagnostics.Add(new GenerationDiagnostic("GENV2521", GenerationDiagnosticSeverity.Error,
                    $"Catalog definitions '{previous.Id}' and '{definition.Id}' lower to the same C# type '{lowered.FullName}'.",
                    definition.Locations.Find("/id"), new[] { previous.Locations.Find("/id") }));
                continue;
            }

            names.Add(lowered.FullName, definition);
            if (CSharpCatalogValueEmitter.TryEmit(definition, lowered, target, diagnostics, out var content))
            {
                artifacts.Add(new GeneratedArtifact(lowered.RelativePath.Replace(".atomic.g.cs", ".catalog.g.cs"), content, definitionId: definition.Id));
            }
        }

        return diagnostics.Any(static item => item.Severity == GenerationDiagnosticSeverity.Error)
            ? Array.Empty<GeneratedArtifact>()
            : artifacts;
    }

    internal IReadOnlyList<GeneratedArtifact> EmitFamily(SemanticIrModel model, ICollection<GenerationDiagnostic> diagnostics, CancellationToken cancellationToken) =>
        EmitValidated(model, diagnostics, cancellationToken);

    internal static SemanticBackendProfile CreateProfile(CSharpTargetCapabilities target = default)
    {
        var capabilities = new List<string>
        {
            "value.validation", "value.normalization", "value.parsing.parse", "value.parsing.tryParse",
            "value.formatting.canonical", "value.operators.equality", "value.operators.ordering",
            "value.serialization.scalar", "value.serialization.propertyNames", "value.integrations.json",
            "value.integrations.typeConverter", "value.metadata.authorityIdentities",
            "value.metadata.deprecationHistory", "value.metadata.provenance",
            "value.catalog.matching", "value.catalog.search", "value.catalog.history",
        };
        if (target.SpanFormatting) capabilities.Add("value.formatting.span");
        var mappings = new Dictionary<SemanticPrimitiveKind, string>
        {
            [SemanticPrimitiveKind.String] = "string",
            [SemanticPrimitiveKind.Boolean] = "bool",
            [SemanticPrimitiveKind.Int8] = "sbyte",
            [SemanticPrimitiveKind.Int16] = "short",
            [SemanticPrimitiveKind.Int32] = "int",
            [SemanticPrimitiveKind.Int64] = "long",
            [SemanticPrimitiveKind.UInt8] = "byte",
            [SemanticPrimitiveKind.UInt16] = "ushort",
            [SemanticPrimitiveKind.UInt32] = "uint",
            [SemanticPrimitiveKind.UInt64] = "ulong",
            [SemanticPrimitiveKind.Guid] = "global::System.Guid",
            [SemanticPrimitiveKind.Decimal] = "decimal",
        };
        return new SemanticBackendProfile(
            new BackendCapabilityProfile("csharp.catalog", "2.0", capabilities),
            new[] { SemanticIrModel.CurrentVersion }, mappings,
            maximumDecimalPrecision: 29, maximumDecimalScale: 28,
            supportedExactNumberKinds: new[] { SemanticExactNumberKind.Integer, SemanticExactNumberKind.Decimal });
    }
}

internal static class CSharpCatalogValueEmitter
{
    internal const int ExhaustiveMatchingMemberLimit = 25;

    public static bool TryEmit(
        SemanticIrDefinition definition,
        CSharpAtomicValueEmitter.LoweredName name,
        CSharpTargetCapabilities target,
        ICollection<GenerationDiagnostic> diagnostics,
        out string content)
    {
        content = string.Empty;
        var initialErrors = diagnostics.Count(static item => item.Severity == GenerationDiagnosticSeverity.Error);
        if (definition.Storage?.Primitive is not SemanticPrimitiveKind storage || !TryType(storage, out var storageType)) return false;
        Validate(definition, diagnostics);
        if (diagnostics.Count(static item => item.Severity == GenerationDiagnosticSeverity.Error) != initialErrors) return false;

        var builder = new StringBuilder(24576);
        builder.AppendLine("// <auto-generated />").AppendLine("#nullable enable")
            .Append("namespace ").Append(name.Namespace).AppendLine(";").AppendLine();
        if (definition.Capabilities.IsEnabled("integrations.typeConverter"))
            builder.Append("[global::System.ComponentModel.TypeConverter(typeof(").Append(name.TypeName).AppendLine("TypeConverter))]");
        if (definition.Capabilities.IsEnabled("integrations.json"))
            builder.Append("[global::System.Text.Json.Serialization.JsonConverter(typeof(").Append(name.TypeName).AppendLine("JsonConverter))]");
        builder.AppendLine("[global::System.CodeDom.Compiler.GeneratedCode(\"Incursa.Generators\", \"2.0\")]");
        var interfaces = new List<string> { $"global::System.IEquatable<{name.TypeName}>", $"global::System.IComparable<{name.TypeName}>", "global::System.IComparable" };
        var modern = definition.Capabilities.IsEnabled("formatting.span");
        if (modern && target.SpanFormatting) interfaces.Add("global::System.ISpanFormattable");
        if (modern && target.SpanParsing) interfaces.Add($"global::System.ISpanParsable<{name.TypeName}>");
        if (modern && target.Utf8Formatting) interfaces.Add("global::System.IUtf8SpanFormattable");
        if (modern && target.Utf8Parsing) interfaces.Add($"global::System.IUtf8SpanParsable<{name.TypeName}>");
        builder.Append("public readonly partial struct ").Append(name.TypeName)
            .Append(" : ").AppendLine(string.Join(", ", interfaces))
            .AppendLine("{")
            .AppendLine("    private readonly int index;")
            .Append("    private ").Append(name.TypeName).AppendLine("(int index) => this.index = index;").AppendLine();

        EmitTables(builder, definition, storage, storageType);
        EmitMembers(builder, definition, name.TypeName);
        EmitProperties(builder, definition, storage, storageType, name.TypeName);
        EmitParsing(builder, definition, storage, storageType, name.TypeName, target);
        EmitCatalogBehavior(builder, definition, name.TypeName);
        EmitModernFormatting(builder, definition, name.TypeName, target);
        EmitEquality(builder, name.TypeName);
        builder.AppendLine("}");
        if (definition.Capabilities.IsEnabled("integrations.typeConverter")) EmitTypeConverter(builder, name.TypeName);
        if (definition.Capabilities.IsEnabled("integrations.json")) EmitJsonConverter(builder, storage, storageType, name.TypeName);
        content = builder.ToString().Replace("\r\n", "\n");
        return true;
    }

    private static void Validate(SemanticIrDefinition definition, ICollection<GenerationDiagnostic> diagnostics)
    {
        if (!string.Equals(definition.Openness, "closed", StringComparison.Ordinal)) Error("GENV2522", "The C# catalog backend currently supports only closed catalogs.", "/openness");
        if (!string.Equals(definition.DefaultBehavior, "invalid", StringComparison.Ordinal)) Error("GENV2522", "The C# catalog backend currently requires invalid default behavior.", "/defaultBehavior");
        if (definition.Storage?.Primitive != SemanticPrimitiveKind.String && definition.Members.Any(static item => item.ParseAliases.Count > 0))
            Error("GENV2522", "Alternate parse aliases currently require string catalog storage.", "/values");

        var names = new Dictionary<string, SourceLocation>(StringComparer.Ordinal);
        foreach (var reserved in new[] { "AllValues", "DefinitionSources", "DisplayName", "IsDefined", "IsDeprecated", "IsUnknown", "Map", "MapDefined", "Parse", "Replacement", "Search", "SourceReference", "Sources", "Switch", "SwitchDefined", "TryParse", "TryResolveAuthorityIdentity", "TryResolveHistorical", "TrySearchSingle", "Value" })
            names.Add(reserved, definition.Locations.Find("/id"));
        foreach (var member in definition.Members)
        {
            var candidate = member.Name.Replace('-', '_');
            if (!PortableCSharpEmission.IsIdentifier(candidate))
            {
                Error("GENV2523", $"Catalog member '{member.Name}' cannot be lowered to a valid C# identifier.", member.Source.Pointer);
                continue;
            }
            var lowered = PortableCSharpEmission.Identifier(candidate);
            if (names.ContainsKey(lowered)) Error("GENV2523", $"Catalog member '{member.Name}' collides with another C# member after lowering.", member.Source.Pointer);
            else names.Add(lowered, member.Source);
        }

        foreach (var field in definition.Metadata)
        {
            if (!TryType(field.Type.Primitive, out _)) Error("GENV2524", $"Metadata field '{field.Name}' has no bounded C# catalog representation.", $"/metadata/{Escape(field.Name)}/type");
            var candidate = ToPascal(field.Name);
            if (!PortableCSharpEmission.IsIdentifier(candidate))
            {
                Error("GENV2523", $"Metadata field '{field.Name}' cannot be lowered to a valid C# identifier.", $"/metadata/{Escape(field.Name)}");
                continue;
            }
            var lowered = PortableCSharpEmission.Identifier(candidate);
            if (names.ContainsKey(lowered)) Error("GENV2523", $"Metadata field '{field.Name}' collides with another generated C# member.", $"/metadata/{Escape(field.Name)}");
            else names.Add(lowered, definition.Locations.Find($"/metadata/{Escape(field.Name)}"));

            if (field.Type.Primitive == SemanticPrimitiveKind.Decimal)
            {
                foreach (var member in definition.Members)
                {
                    if (member.Properties.TryGetValue(field.Name, out var raw)
                        && !string.Equals(raw, "null", StringComparison.Ordinal)
                        && !PortableCSharpEmission.TryNumericLiteral(raw, "decimal", out _, out _))
                    {
                        Error("GENV2524", $"Metadata field '{field.Name}' for member '{member.Name}' is outside the C# decimal range.", $"/values/{Escape(member.Name)}/properties/{Escape(field.Name)}");
                    }
                }
            }
        }

        void Error(string id, string message, string pointer) => diagnostics.Add(new GenerationDiagnostic(id, GenerationDiagnosticSeverity.Error, message, definition.Locations.Find(pointer)));
    }

    private static void EmitTables(StringBuilder b, SemanticIrDefinition d, SemanticPrimitiveKind storage, string storageType)
    {
        if (d.Capabilities.IsEnabled("metadata.provenance"))
        {
            b.AppendLine("    public readonly struct SourceReference")
                .AppendLine("    {")
                .AppendLine("        internal SourceReference(string sourceId, string? recordId, string? edition, string? pointer)")
                .AppendLine("        {")
                .AppendLine("            this.SourceId = sourceId;")
                .AppendLine("            this.RecordId = recordId;")
                .AppendLine("            this.Edition = edition;")
                .AppendLine("            this.Pointer = pointer;")
                .AppendLine("        }")
                .AppendLine("        public string SourceId { get; }")
                .AppendLine("        public string? RecordId { get; }")
                .AppendLine("        public string? Edition { get; }")
                .AppendLine("        public string? Pointer { get; }")
                .AppendLine("    }")
                .AppendLine()
                .Append("    public static global::System.Collections.Generic.IReadOnlyList<SourceReference> DefinitionSources { get; } = ")
                .Append(SourceList(d.Sources)).AppendLine(";")
                .AppendLine("    private static readonly global::System.Collections.Generic.IReadOnlyList<SourceReference>[] SourceReferences = new global::System.Collections.Generic.IReadOnlyList<SourceReference>[]")
                .AppendLine("    {")
                .AppendLine("        global::System.Array.Empty<SourceReference>(),");
            foreach (var member in d.Members) b.Append("        ").Append(SourceList(member.Sources)).AppendLine(",");
            b.AppendLine("    };").AppendLine();
        }

        b.Append("    private static readonly ").Append(storageType).Append("[] Identities = new ").Append(storageType).AppendLine("[]")
            .AppendLine("    {")
            .Append("        default").Append(storage == SemanticPrimitiveKind.String ? "!" : string.Empty).AppendLine(",");
        foreach (var member in d.Members) b.Append("        ").Append(IdentityLiteral(member.Identity, storage)).AppendLine(",");
        b.AppendLine("    };")
            .AppendLine("    private static readonly string?[] DisplayNames = new string?[]")
            .AppendLine("    {").AppendLine("        null,");
        foreach (var member in d.Members) b.Append("        ").Append(PortableCSharpEmission.StringLiteral(member.Display ?? member.Name)).AppendLine(",");
        b.AppendLine("    };")
            .AppendLine("    private static readonly bool[] DeprecatedFlags = new bool[]")
            .AppendLine("    {").AppendLine("        false,");
        foreach (var member in d.Members) b.Append("        ").Append(member.Deprecated ? "true" : "false").AppendLine(",");
        b.AppendLine("    };")
            .AppendLine("    private static readonly bool[] UnknownFlags = new bool[]")
            .AppendLine("    {").AppendLine("        false,");
        foreach (var member in d.Members) b.Append("        ").Append(member.Unknown ? "true" : "false").AppendLine(",");
        b.AppendLine("    };")
            .AppendLine("    private static readonly int[] ReplacementIndexes = new int[]")
            .AppendLine("    {").AppendLine("        0,");
        var indexes = d.Members.Select((member, index) => new { member.Identity, Index = index + 1 }).ToDictionary(static item => item.Identity, static item => item.Index, StringComparer.Ordinal);
        foreach (var member in d.Members)
            b.Append("        ").Append(member.ReplacedBy is not null && indexes.TryGetValue(member.ReplacedBy, out var replacementIndex) ? replacementIndex : 0).AppendLine(",");
        b.AppendLine("    };").AppendLine();

        foreach (var field in d.Metadata)
        {
            TryType(field.Type.Primitive, out var type);
            if (field.Type.Nullable) type += "?";
            b.Append("    private static readonly ").Append(type).Append("[] ").Append(TableName(field.Name)).Append(" = new ").Append(type).AppendLine("[]")
                .AppendLine("    {").AppendLine("        default,");
            foreach (var member in d.Members)
            {
                b.Append("        ");
                if (member.Properties.TryGetValue(field.Name, out var raw)) b.Append(MetadataLiteral(raw, field.Type));
                else b.Append("default");
                b.AppendLine(",");
            }
            b.AppendLine("    };").AppendLine();
        }
    }

    private static void EmitMembers(StringBuilder b, SemanticIrDefinition d, string typeName)
    {
        var index = 1;
        foreach (var member in d.Members)
            b.Append("    public static ").Append(typeName).Append(' ').Append(PortableCSharpEmission.Identifier(member.Name.Replace('-', '_')))
                .Append(" { get; } = new(").Append(index++).AppendLine(");");
        b.AppendLine().Append("    private static readonly ").Append(typeName).Append("[] All = new ").Append(typeName).AppendLine("[]")
            .AppendLine("    {");
        foreach (var member in d.Members) b.Append("        ").Append(PortableCSharpEmission.Identifier(member.Name.Replace('-', '_'))).AppendLine(",");
        b.AppendLine("    };")
            .Append("    private static readonly global::System.Collections.Generic.IReadOnlyList<").Append(typeName)
            .AppendLine("> AllReadOnly = global::System.Array.AsReadOnly(All);")
            .Append("    public static global::System.Collections.Generic.IReadOnlyList<").Append(typeName).AppendLine("> AllValues => AllReadOnly;").AppendLine();
    }

    private static void EmitProperties(StringBuilder b, SemanticIrDefinition d, SemanticPrimitiveKind storage, string storageType, string typeName)
    {
        b.AppendLine("    public bool IsDefined => (uint)(this.index - 1) < (uint)All.Length;")
            .Append("    public ").Append(storageType).AppendLine(" Value => this.IsDefined ? Identities[this.index] : throw Undefined();")
            .AppendLine("    public string DisplayName => this.IsDefined ? DisplayNames[this.index]! : throw Undefined();")
            .AppendLine("    public bool IsDeprecated => this.IsDefined ? DeprecatedFlags[this.index] : throw Undefined();")
            .AppendLine("    public bool IsUnknown => this.IsDefined ? UnknownFlags[this.index] : throw Undefined();")
            .Append("    public ").Append(typeName).AppendLine("? Replacement => this.IsDefined ? (ReplacementIndexes[this.index] == 0 ? null : new(ReplacementIndexes[this.index])) : throw Undefined();");
        if (d.Capabilities.IsEnabled("metadata.provenance"))
            b.AppendLine("    public global::System.Collections.Generic.IReadOnlyList<SourceReference> Sources => this.IsDefined ? SourceReferences[this.index] : throw Undefined();");
        foreach (var field in d.Metadata)
        {
            TryType(field.Type.Primitive, out var type);
            if (field.Type.Nullable) type += "?";
            b.Append("    public ").Append(type).Append(' ').Append(PortableCSharpEmission.Identifier(ToPascal(field.Name)))
                .Append(" => this.IsDefined ? ").Append(TableName(field.Name)).AppendLine("[this.index] : throw Undefined();");
        }
        b.AppendLine("    private static global::System.InvalidOperationException Undefined() => new(\"The catalog value is undefined.\");")
            .Append("    public override string ToString() => ");
        if (storage == SemanticPrimitiveKind.String) b.AppendLine("this.Value;");
        else b.AppendLine("this.Value.ToString(global::System.Globalization.CultureInfo.InvariantCulture);");
        b.AppendLine();
    }

    private static void EmitParsing(StringBuilder b, SemanticIrDefinition d, SemanticPrimitiveKind storage, string storageType, string typeName, CSharpTargetCapabilities target)
    {
        b.Append("    public static bool TryParse(string? value, out ").Append(typeName).AppendLine(" result)")
            .AppendLine("    {")
            .AppendLine("        result = default;")
            .AppendLine("        if (value is null) return false;");
        if (d.Parsing.Trim) b.AppendLine("        value = value.Trim();");
        b.AppendLine("        if (value.Length == 0) return false;");
        if (storage.Equals(SemanticPrimitiveKind.String))
        {
            var comparison = d.Parsing.Comparison == "ordinalIgnoreCase" ? "OrdinalIgnoreCase" : "Ordinal";
            b.AppendLine("        for (var i = 1; i < Identities.Length; i++)")
                .AppendLine("        {")
                .Append("            if (global::System.String.Equals(value, Identities[i], global::System.StringComparison.").Append(comparison).AppendLine(")) { result = new(i); return true; }");
            foreach (var (member, i) in d.Members.Select((member, index) => (member, index + 1)))
                foreach (var alias in member.ParseAliases)
                    b.Append("            if (global::System.String.Equals(value, ").Append(PortableCSharpEmission.StringLiteral(alias.Value)).Append(", global::System.StringComparison.").Append(comparison).Append(") ) { result = new(").Append(i).AppendLine("); return true; }");
            b.AppendLine("        }");
        }
        else
        {
            b.Append("        if (!").Append(storageType).AppendLine(".TryParse(value, global::System.Globalization.NumberStyles.Integer, global::System.Globalization.CultureInfo.InvariantCulture, out var parsed)) return false;")
                .AppendLine("        for (var i = 1; i < Identities.Length; i++)")
                .AppendLine("            if (parsed == Identities[i]) { result = new(i); return true; }");
        }
        b.AppendLine("        return false;").AppendLine("    }")
            .Append("    public static ").Append(typeName).AppendLine(" Parse(string value)")
            .AppendLine("    {")
            .AppendLine("        global::System.ArgumentNullException.ThrowIfNull(value);")
            .AppendLine("        return TryParse(value, out var result) ? result : throw new global::System.FormatException(\"The value is not a declared catalog identity.\");")
            .AppendLine("    }").AppendLine();
        if (d.Capabilities.IsEnabled("formatting.span") && target.SpanParsing)
        {
            b.Append("    public static ").Append(typeName).AppendLine(" Parse(string value, global::System.IFormatProvider? provider) => Parse(value);")
                .Append("    public static bool TryParse(string? value, global::System.IFormatProvider? provider, out ").Append(typeName).AppendLine(" result) => TryParse(value, out result);")
                .Append("    public static ").Append(typeName).AppendLine(" Parse(global::System.ReadOnlySpan<char> value, global::System.IFormatProvider? provider)")
                .AppendLine("    {")
                .AppendLine("        if (!TryParse(value, provider, out var result)) throw new global::System.FormatException(\"The value is not a declared catalog identity.\");")
                .AppendLine("        return result;")
                .AppendLine("    }");
            if (storage == SemanticPrimitiveKind.String)
            {
                var comparison = d.Parsing.Comparison == "ordinalIgnoreCase" ? "OrdinalIgnoreCase" : "Ordinal";
                b.Append("    public static bool TryParse(global::System.ReadOnlySpan<char> value, global::System.IFormatProvider? provider, out ").Append(typeName).AppendLine(" result)")
                    .AppendLine("    {")
                    .AppendLine("        result = default;");
                if (d.Parsing.Trim) b.AppendLine("        value = global::System.MemoryExtensions.Trim(value);");
                b.AppendLine("        if (value.Length == 0) return false;")
                    .AppendLine("        for (var i = 1; i < Identities.Length; i++)")
                    .AppendLine("        {")
                    .Append("            if (global::System.MemoryExtensions.Equals(value, global::System.MemoryExtensions.AsSpan(Identities[i]), global::System.StringComparison.").Append(comparison).AppendLine(")) { result = new(i); return true; }");
                foreach (var (member, i) in d.Members.Select((member, index) => (member, index + 1)))
                    foreach (var alias in member.ParseAliases)
                        b.Append("            if (global::System.MemoryExtensions.Equals(value, global::System.MemoryExtensions.AsSpan(").Append(PortableCSharpEmission.StringLiteral(alias.Value)).Append("), global::System.StringComparison.").Append(comparison).Append(")) { result = new(").Append(i).AppendLine("); return true; }");
                b.AppendLine("        }").AppendLine("        return false;").AppendLine("    }").AppendLine();
            }
            else
            {
                b.Append("    public static bool TryParse(global::System.ReadOnlySpan<char> value, global::System.IFormatProvider? provider, out ").Append(typeName).AppendLine(" result) => TryParse(value.ToString(), out result);").AppendLine();
            }
        }
        if (d.Capabilities.IsEnabled("formatting.span") && target.Utf8Parsing)
        {
            b.Append("    public static ").Append(typeName).AppendLine(" Parse(global::System.ReadOnlySpan<byte> value, global::System.IFormatProvider? provider)")
                .AppendLine("    {")
                .AppendLine("        if (!TryParse(value, provider, out var result)) throw new global::System.FormatException(\"The value is not a declared catalog identity.\");")
                .AppendLine("        return result;")
                .AppendLine("    }")
                .Append("    public static bool TryParse(global::System.ReadOnlySpan<byte> value, global::System.IFormatProvider? provider, out ").Append(typeName).AppendLine(" result) => TryParse(global::System.Text.Encoding.UTF8.GetString(value), out result);")
                .AppendLine();
        }
    }

    private static void EmitModernFormatting(StringBuilder b, SemanticIrDefinition d, string typeName, CSharpTargetCapabilities target)
    {
        if (!d.Capabilities.IsEnabled("formatting.span")) return;
        if (target.SpanFormatting)
        {
            b.AppendLine("    public string ToString(string? format, global::System.IFormatProvider? provider) => ToString();")
                .AppendLine("    public bool TryFormat(global::System.Span<char> destination, out int charsWritten, global::System.ReadOnlySpan<char> format, global::System.IFormatProvider? provider)")
                .AppendLine("    {")
                .AppendLine("        var canonical = ToString();")
                .AppendLine("        var source = global::System.MemoryExtensions.AsSpan(canonical);")
                .AppendLine("        if (!source.TryCopyTo(destination)) { charsWritten = 0; return false; }")
                .AppendLine("        charsWritten = canonical.Length; return true;")
                .AppendLine("    }");
        }
        if (target.Utf8Formatting)
        {
            b.AppendLine("    public bool TryFormat(global::System.Span<byte> destination, out int bytesWritten, global::System.ReadOnlySpan<char> format, global::System.IFormatProvider? provider)")
                .AppendLine("    {")
                .AppendLine("        var canonical = ToString();")
                .AppendLine("        var required = global::System.Text.Encoding.UTF8.GetByteCount(canonical);")
                .AppendLine("        if (required > destination.Length) { bytesWritten = 0; return false; }")
                .AppendLine("        bytesWritten = global::System.Text.Encoding.UTF8.GetBytes(global::System.MemoryExtensions.AsSpan(canonical), destination); return true;")
                .AppendLine("    }");
        }
        b.AppendLine();
    }

    private static void EmitCatalogBehavior(StringBuilder b, SemanticIrDefinition d, string typeName)
    {
        var comparison = d.Parsing.Comparison == "ordinalIgnoreCase" ? "OrdinalIgnoreCase" : "Ordinal";
        if (d.Capabilities.IsEnabled("catalog.history"))
        {
            b.Append("    public static bool TryResolveHistorical(string? value, out ").Append(typeName).AppendLine(" result)")
                .AppendLine("    {").AppendLine("        result = default;").AppendLine("        if (value is null) return false;");
            if (d.Parsing.Trim) b.AppendLine("        value = value.Trim();");
            b.AppendLine("        if (value.Length == 0) return false;");
            foreach (var (member, index) in d.Members.Select((member, index) => (member, index + 1)))
            {
                b.Append("        if (global::System.String.Equals(value, ").Append(PortableCSharpEmission.StringLiteral(member.Identity)).Append(", global::System.StringComparison.").Append(comparison).Append(")");
                foreach (var alias in member.HistoricalIdentities)
                    b.Append(" || global::System.String.Equals(value, ").Append(PortableCSharpEmission.StringLiteral(alias.Value)).Append(", global::System.StringComparison.").Append(comparison).Append(')');
                b.Append(") { result = new(").Append(index).AppendLine("); return true; }");
            }
            b.AppendLine("        return false;").AppendLine("    }").AppendLine();

            b.Append("    public static bool TryResolveAuthorityIdentity(string authority, string scheme, string value, string? instance, out ").Append(typeName).AppendLine(" result)")
                .AppendLine("    {")
                .AppendLine("        global::System.ArgumentNullException.ThrowIfNull(authority);")
                .AppendLine("        global::System.ArgumentNullException.ThrowIfNull(scheme);")
                .AppendLine("        global::System.ArgumentNullException.ThrowIfNull(value);")
                .AppendLine("        result = default;");
            foreach (var (member, index) in d.Members.Select((member, index) => (member, index + 1)))
                foreach (var identity in member.AuthorityIdentities)
                {
                    b.Append("        if (global::System.String.Equals(authority, ").Append(PortableCSharpEmission.StringLiteral(identity.Authority)).Append(", global::System.StringComparison.Ordinal) && global::System.String.Equals(scheme, ").Append(PortableCSharpEmission.StringLiteral(identity.Scheme)).Append(", global::System.StringComparison.Ordinal) && global::System.String.Equals(value, ").Append(PortableCSharpEmission.StringLiteral(identity.Value)).Append(", global::System.StringComparison.Ordinal) && global::System.String.Equals(instance, ").Append(identity.Instance is null ? "null" : PortableCSharpEmission.StringLiteral(identity.Instance)).Append(", global::System.StringComparison.Ordinal)) { result = new(").Append(index).AppendLine("); return true; }");
                }
            b.AppendLine("        return false;").AppendLine("    }")
                .Append("    public static bool TryResolveAuthorityIdentity(string authority, string scheme, string value, out ").Append(typeName).AppendLine(" result) => TryResolveAuthorityIdentity(authority, scheme, value, null, out result);").AppendLine();
        }

        if (d.Capabilities.IsEnabled("catalog.search"))
        {
            b.Append("    public static global::System.Collections.Generic.IReadOnlyList<").Append(typeName).AppendLine("> Search(string? value)")
                .AppendLine("    {").Append("        if (value is null) return global::System.Array.Empty<").Append(typeName).AppendLine(">();");
            if (d.Parsing.Trim) b.AppendLine("        value = value.Trim();");
            b.Append("        if (value.Length == 0) return global::System.Array.Empty<").Append(typeName).AppendLine(">();")
                .Append("        var matches = new global::System.Collections.Generic.List<").Append(typeName).AppendLine(">();");
            foreach (var member in d.Members)
            {
                var tokens = new[] { member.Name, member.Display ?? member.Name, member.Identity }
                    .Concat(member.ParseAliases.Select(static item => item.Value))
                    .Concat(member.SearchAliases.Select(static item => item.Value))
                    .Distinct(StringComparer.Ordinal).ToArray();
                b.Append("        if (");
                for (var i = 0; i < tokens.Length; i++)
                {
                    if (i > 0) b.Append(" || ");
                    b.Append("global::System.String.Equals(value, ").Append(PortableCSharpEmission.StringLiteral(tokens[i])).Append(", global::System.StringComparison.").Append(comparison).Append(')');
                }
                b.Append(") matches.Add(").Append(PortableCSharpEmission.Identifier(member.Name.Replace('-', '_'))).AppendLine(");");
            }
            b.Append("        return matches.Count == 0 ? global::System.Array.Empty<").Append(typeName).AppendLine(">() : matches.AsReadOnly();")
                .AppendLine("    }")
                .Append("    public static bool TrySearchSingle(string? value, out ").Append(typeName).AppendLine(" result)")
                .AppendLine("    {").AppendLine("        var matches = Search(value);")
                .AppendLine("        if (matches.Count == 1) { result = matches[0]; return true; }")
                .AppendLine("        result = default;").AppendLine("        return false;").AppendLine("    }").AppendLine();
        }

        if (d.Capabilities.IsEnabled("catalog.matching"))
        {
            b.Append("    public void SwitchDefined(global::System.Action<").Append(typeName).AppendLine("> onDefined, global::System.Action onUndefined)")
                .AppendLine("    {").AppendLine("        global::System.ArgumentNullException.ThrowIfNull(onDefined);")
                .AppendLine("        global::System.ArgumentNullException.ThrowIfNull(onUndefined);")
                .AppendLine("        if (this.IsDefined) onDefined(this); else onUndefined();").AppendLine("    }")
                .Append("    public TResult MapDefined<TResult>(global::System.Func<").Append(typeName).AppendLine(", TResult> onDefined, global::System.Func<TResult> onUndefined)")
                .AppendLine("    {").AppendLine("        global::System.ArgumentNullException.ThrowIfNull(onDefined);")
                .AppendLine("        global::System.ArgumentNullException.ThrowIfNull(onUndefined);")
                .AppendLine("        return this.IsDefined ? onDefined(this) : onUndefined();").AppendLine("    }").AppendLine();

            if (d.Members.Count <= ExhaustiveMatchingMemberLimit)
            {
                var parameters = d.Members.Select(member => "global::System.Action case" + member.Name.Replace('-', '_')).ToArray();
                var resultParameters = d.Members.Select(member => "global::System.Func<TResult> case" + member.Name.Replace('-', '_')).ToArray();
                b.Append("    public void Switch(").Append(string.Join(", ", parameters)).AppendLine(")")
                    .AppendLine("    {").AppendLine("        switch (this.index)").AppendLine("        {");
                foreach (var (member, index) in d.Members.Select((member, index) => (member, index + 1)))
                    b.Append("            case ").Append(index).Append(": case").Append(member.Name.Replace('-', '_')).AppendLine("(); return;");
                b.AppendLine("            default: throw Undefined();").AppendLine("        }").AppendLine("    }");
                b.Append("    public TResult Map<TResult>(").Append(string.Join(", ", resultParameters)).AppendLine(")")
                    .AppendLine("    {").AppendLine("        switch (this.index)").AppendLine("        {");
                foreach (var (member, index) in d.Members.Select((member, index) => (member, index + 1)))
                    b.Append("            case ").Append(index).Append(": return case").Append(member.Name.Replace('-', '_')).AppendLine("();");
                b.AppendLine("            default: throw Undefined();").AppendLine("        }").AppendLine("    }").AppendLine();
            }
        }
    }

    private static void EmitEquality(StringBuilder b, string typeName)
    {
        b.Append("    public bool Equals(").Append(typeName).AppendLine(" other) => this.index == other.index;")
            .AppendLine("    public override bool Equals(object? obj) => obj is " + typeName + " other && this.Equals(other);")
            .AppendLine("    public override int GetHashCode() => this.index;")
            .Append("    public int CompareTo(").Append(typeName).AppendLine(" other) => this.index.CompareTo(other.index);")
            .AppendLine("    int global::System.IComparable.CompareTo(object? obj) => obj is " + typeName + " other ? this.CompareTo(other) : throw new global::System.ArgumentException(\"Object has the wrong type.\", nameof(obj));")
            .Append("    public static bool operator ==(").Append(typeName).Append(" left, ").Append(typeName).AppendLine(" right) => left.Equals(right);")
            .Append("    public static bool operator !=(").Append(typeName).Append(" left, ").Append(typeName).AppendLine(" right) => !left.Equals(right);")
            .Append("    public static bool operator <(").Append(typeName).Append(" left, ").Append(typeName).AppendLine(" right) => left.CompareTo(right) < 0;")
            .Append("    public static bool operator >(").Append(typeName).Append(" left, ").Append(typeName).AppendLine(" right) => left.CompareTo(right) > 0;").AppendLine();
    }

    private static string SourceList(IEnumerable<SemanticSourceReference> sources)
    {
        var values = sources.Select(static source => "new SourceReference("
            + PortableCSharpEmission.StringLiteral(source.SourceId) + ", "
            + (source.RecordId is null ? "null" : PortableCSharpEmission.StringLiteral(source.RecordId)) + ", "
            + (source.Edition is null ? "null" : PortableCSharpEmission.StringLiteral(source.Edition)) + ", "
            + (source.Pointer is null ? "null" : PortableCSharpEmission.StringLiteral(source.Pointer)) + ")").ToArray();
        return values.Length == 0
            ? "global::System.Array.Empty<SourceReference>()"
            : "global::System.Array.AsReadOnly(new SourceReference[] { " + string.Join(", ", values) + " })";
    }

    private static void EmitTypeConverter(StringBuilder b, string typeName)
    {
        b.Append("public sealed class ").Append(typeName).AppendLine("TypeConverter : global::System.ComponentModel.TypeConverter")
            .AppendLine("{")
            .AppendLine("    public override bool CanConvertFrom(global::System.ComponentModel.ITypeDescriptorContext? context, global::System.Type sourceType) => sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);")
            .AppendLine("    public override bool CanConvertTo(global::System.ComponentModel.ITypeDescriptorContext? context, global::System.Type? destinationType) => destinationType == typeof(string) || base.CanConvertTo(context, destinationType);")
            .AppendLine("    public override object? ConvertFrom(global::System.ComponentModel.ITypeDescriptorContext? context, global::System.Globalization.CultureInfo? culture, object value) => value is string text ? " + typeName + ".Parse(text) : base.ConvertFrom(context, culture, value);")
            .AppendLine("    public override object? ConvertTo(global::System.ComponentModel.ITypeDescriptorContext? context, global::System.Globalization.CultureInfo? culture, object? value, global::System.Type destinationType) => destinationType == typeof(string) && value is " + typeName + " typed ? typed.ToString() : base.ConvertTo(context, culture, value, destinationType);")
            .AppendLine("}").AppendLine();
    }

    private static void EmitJsonConverter(StringBuilder b, SemanticPrimitiveKind storage, string storageType, string typeName)
    {
        b.Append("public sealed class ").Append(typeName).Append("JsonConverter : global::System.Text.Json.Serialization.JsonConverter<").Append(typeName).AppendLine(">")
            .AppendLine("{")
            .Append("    public override ").Append(typeName).AppendLine(" Read(ref global::System.Text.Json.Utf8JsonReader reader, global::System.Type typeToConvert, global::System.Text.Json.JsonSerializerOptions options)")
            .AppendLine("    {");
        if (storage.Equals(SemanticPrimitiveKind.String)) b.Append("        var value = reader.GetString() ?? throw new global::System.Text.Json.JsonException();").AppendLine();
        else b.Append("        var value = reader.Get").Append(JsonGetter(storage)).AppendLine("().ToString(global::System.Globalization.CultureInfo.InvariantCulture);");
        b.Append("        return ").Append(typeName).AppendLine(".TryParse(value, out var result) ? result : throw new global::System.Text.Json.JsonException(\"The value is not a declared catalog identity.\");")
            .AppendLine("    }")
            .Append("    public override void Write(global::System.Text.Json.Utf8JsonWriter writer, ").Append(typeName).AppendLine(" value, global::System.Text.Json.JsonSerializerOptions options)")
            .AppendLine("    {")
            .AppendLine("        if (!value.IsDefined) throw new global::System.InvalidOperationException(\"The catalog value is undefined.\");");
        if (storage == SemanticPrimitiveKind.String) b.AppendLine("        writer.WriteStringValue(value.Value);");
        else b.AppendLine("        writer.WriteNumberValue(value.Value);");
        b.AppendLine("    }")
            .Append("    public override ").Append(typeName).AppendLine(" ReadAsPropertyName(ref global::System.Text.Json.Utf8JsonReader reader, global::System.Type typeToConvert, global::System.Text.Json.JsonSerializerOptions options) => " + typeName + ".Parse(reader.GetString() ?? throw new global::System.Text.Json.JsonException());")
            .Append("    public override void WriteAsPropertyName(global::System.Text.Json.Utf8JsonWriter writer, ").Append(typeName).AppendLine(" value, global::System.Text.Json.JsonSerializerOptions options)")
            .AppendLine("    {")
            .AppendLine("        if (!value.IsDefined) throw new global::System.InvalidOperationException(\"The catalog value is undefined.\");")
            .AppendLine("        writer.WritePropertyName(value.ToString());")
            .AppendLine("    }")
            .AppendLine("}");
    }

    private static string MetadataLiteral(string raw, SemanticTypeReference type)
    {
        if (raw == "null") return "null";
        using var json = JsonDocument.Parse(raw);
        return type.Primitive switch
        {
            SemanticPrimitiveKind.String => PortableCSharpEmission.StringLiteral(json.RootElement.GetString()!),
            SemanticPrimitiveKind.Boolean => json.RootElement.GetBoolean() ? "true" : "false",
            SemanticPrimitiveKind.Int64 => raw + "L",
            SemanticPrimitiveKind.UInt32 => raw + "U",
            SemanticPrimitiveKind.UInt64 => raw + "UL",
            SemanticPrimitiveKind.Decimal when PortableCSharpEmission.TryNumericLiteral(raw, "decimal", out var literal, out _) => literal,
            SemanticPrimitiveKind.Guid => "new global::System.Guid(" + PortableCSharpEmission.StringLiteral(json.RootElement.GetString()!) + ")",
            _ => raw,
        };
    }

    private static string IdentityLiteral(string value, SemanticPrimitiveKind storage) => storage switch
    {
        SemanticPrimitiveKind.String => PortableCSharpEmission.StringLiteral(value),
        SemanticPrimitiveKind.Int64 => value + "L",
        SemanticPrimitiveKind.UInt32 => value + "U",
        SemanticPrimitiveKind.UInt64 => value + "UL",
        _ => value,
    };

    private static bool TryType(SemanticPrimitiveKind? kind, out string type)
    {
        type = kind switch
        {
            SemanticPrimitiveKind.String => "string",
            SemanticPrimitiveKind.Boolean => "bool",
            SemanticPrimitiveKind.Int8 => "sbyte",
            SemanticPrimitiveKind.Int16 => "short",
            SemanticPrimitiveKind.Int32 => "int",
            SemanticPrimitiveKind.Int64 => "long",
            SemanticPrimitiveKind.UInt8 => "byte",
            SemanticPrimitiveKind.UInt16 => "ushort",
            SemanticPrimitiveKind.UInt32 => "uint",
            SemanticPrimitiveKind.UInt64 => "ulong",
            SemanticPrimitiveKind.Decimal => "decimal",
            SemanticPrimitiveKind.Guid => "global::System.Guid",
            _ => string.Empty,
        };
        return type.Length > 0;
    }

    private static string JsonGetter(SemanticPrimitiveKind kind) => kind switch
    {
        SemanticPrimitiveKind.Int8 => "SByte",
        SemanticPrimitiveKind.Int16 => "Int16",
        SemanticPrimitiveKind.Int32 => "Int32",
        SemanticPrimitiveKind.Int64 => "Int64",
        SemanticPrimitiveKind.UInt8 => "Byte",
        SemanticPrimitiveKind.UInt16 => "UInt16",
        SemanticPrimitiveKind.UInt32 => "UInt32",
        SemanticPrimitiveKind.UInt64 => "UInt64",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static string TableName(string name) => "Metadata_" + PortableCSharpEmission.Identifier(ToPascal(name));
    private static string ToPascal(string value) => value.Length == 0 ? value : char.ToUpperInvariant(value[0]) + value.Substring(1);
    private static string Escape(string value) => value.Replace("~", "~0").Replace("/", "~1");
}
