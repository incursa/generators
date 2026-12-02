namespace Incursa.Generators;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Incursa.Generators.Engine;

#pragma warning disable MA0048
#pragma warning disable MA0051

/// <summary>Reference C# lowering for portable Generator v2 composite values.</summary>
public sealed class CSharpCompositeValueBackend : SemanticIrBackend
{
    private readonly CSharpTargetCapabilities target;
    public CSharpCompositeValueBackend() : this(default) { }
    public CSharpCompositeValueBackend(CSharpTargetCapabilities target) : base(CreateProfile(target)) => this.target = target;

    protected override IReadOnlyList<GeneratedArtifact> EmitValidated(
        SemanticIrModel model,
        ICollection<GenerationDiagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        var artifacts = new List<GeneratedArtifact>();
        var names = new Dictionary<string, SemanticIrDefinition>(StringComparer.Ordinal);
        foreach (var definition in model.Definitions.Where(static item => item.Family == PortableDefinitionFamily.Composite))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var lowered = CSharpAtomicValueEmitter.LowerName(definition.Id);
            if (names.TryGetValue(lowered.FullName, out var previous))
            {
                diagnostics.Add(new GenerationDiagnostic(
                    "GENV2531",
                    GenerationDiagnosticSeverity.Error,
                    $"Composite definitions '{previous.Id}' and '{definition.Id}' lower to the same C# type '{lowered.FullName}'.",
                    definition.Locations.Find("/id"),
                    new[] { previous.Locations.Find("/id") }));
                continue;
            }

            names.Add(lowered.FullName, definition);
            if (CSharpCompositeValueEmitter.TryEmit(model, definition, lowered, target, diagnostics, out var content))
            {
                artifacts.Add(new GeneratedArtifact(lowered.RelativePath.Replace(".atomic.g.cs", ".composite.g.cs"), content, definitionId: definition.Id));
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
            "value.validation", "value.normalization", "value.factories.create", "value.factories.tryCreate",
            "value.parsing.parse", "value.parsing.tryParse", "value.formatting.canonical",
            "value.conversions.fromStorage.explicit", "value.conversions.fromStorage.implicit",
            "value.conversions.toStorage.explicit", "value.conversions.toStorage.implicit",
            "value.operators.equality", "value.operators.ordering", "value.serialization.scalar",
            "value.serialization.propertyNames", "value.integrations.json", "value.numeric.overflow.checked",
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
            [SemanticPrimitiveKind.Date] = "global::System.DateOnly",
            [SemanticPrimitiveKind.Time] = "global::System.TimeOnly",
            [SemanticPrimitiveKind.DateTime] = "global::System.DateTimeOffset",
            [SemanticPrimitiveKind.Duration] = "global::System.TimeSpan",
            [SemanticPrimitiveKind.Decimal] = "decimal",
            [SemanticPrimitiveKind.BigInteger] = "global::System.Numerics.BigInteger",
        };
        return new SemanticBackendProfile(
            new BackendCapabilityProfile("csharp.composite", "2.0", capabilities),
            new[] { SemanticIrModel.CurrentVersion }, mappings,
            maximumDecimalPrecision: 29, maximumDecimalScale: 28,
            supportedExactNumberKinds: new[] { SemanticExactNumberKind.Integer, SemanticExactNumberKind.Decimal });
    }
}

internal static class CSharpCompositeValueEmitter
{
    private sealed class Part
    {
        public Part(SemanticCompositePart semantic, string name, string type, string parameter, string jsonName)
        {
            Semantic = semantic;
            Name = name;
            Type = type;
            Parameter = parameter;
            JsonName = jsonName;
        }

        public SemanticCompositePart Semantic { get; }
        public string Name { get; }
        public string Type { get; }
        public string Parameter { get; }
        public string JsonName { get; }
    }

    public static bool TryEmit(
        SemanticIrModel model,
        SemanticIrDefinition definition,
        CSharpAtomicValueEmitter.LoweredName name,
        CSharpTargetCapabilities target,
        ICollection<GenerationDiagnostic> diagnostics,
        out string content)
    {
        content = string.Empty;
        var initialErrors = diagnostics.Count(static item => item.Severity == GenerationDiagnosticSeverity.Error);
        var definitions = model.Definitions.ToDictionary(static item => item.Id, StringComparer.Ordinal);
        var parts = definition.Parts.Select((part, index) => LowerPart(definition, part, index, definitions, diagnostics)).Where(static item => item is not null).Cast<Part>().ToArray();
        if (parts.Length != definition.Parts.Count || definition.Encoding is null) return false;
        Validate(definition, parts, definitions, diagnostics);
        if (diagnostics.Count(static item => item.Severity == GenerationDiagnosticSeverity.Error) != initialErrors) return false;

        var encoding = definition.Encoding;
        var builder = new StringBuilder(32768);
        builder.AppendLine("// <auto-generated />").AppendLine("#nullable enable")
            .Append("namespace ").Append(name.Namespace).AppendLine(";").AppendLine();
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
            .AppendLine("    private readonly string? canonicalValue;")
            .Append("    public bool IsDefined => canonicalValue is not null;").AppendLine()
            .Append("    public string Value => canonicalValue ?? throw new global::System.InvalidOperationException(\"")
            .Append(name.TypeName).AppendLine(" is undefined.\");")
            .AppendLine();
        foreach (var part in parts)
            builder.Append("    public ").Append(PropertyType(part)).Append(' ').Append(part.Name).AppendLine(" { get; }");
        builder.AppendLine().Append("    private ").Append(name.TypeName).Append("(string canonicalValue");
        foreach (var part in parts) builder.Append(", ").Append(PropertyType(part)).Append(' ').Append(part.Parameter);
        builder.AppendLine(")").AppendLine("    {").AppendLine("        this.canonicalValue = canonicalValue;");
        foreach (var part in parts) builder.Append("        ").Append(part.Name).Append(" = ").Append(part.Parameter).AppendLine(";");
        builder.AppendLine("    }").AppendLine();

        EmitConstants(builder, encoding);
        EmitFactories(builder, definition, name.TypeName, parts);
        EmitParsing(builder, definition, name.TypeName, parts, target);
        EmitEncodingHelpers(builder, encoding);
        EmitValueHelpers(builder, parts);
        EmitEquality(builder, name.TypeName);
        EmitModernFormatting(builder, definition, target);
        builder.AppendLine("}");
        if (definition.Capabilities.IsEnabled("integrations.json")) EmitJsonConverter(builder, definition, name.TypeName, parts);
        content = builder.ToString().Replace("\r\n", "\n");
        return true;
    }

    private static Part? LowerPart(
        SemanticIrDefinition owner,
        SemanticCompositePart part,
        int index,
        IReadOnlyDictionary<string, SemanticIrDefinition> definitions,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        string? type = null;
        if (part.Type.Primitive is SemanticPrimitiveKind primitive) type = PrimitiveType(primitive);
        else if (part.Type.DefinitionId is string id && definitions.TryGetValue(id, out var referenced))
        {
            if (referenced.Family is not (PortableDefinitionFamily.Atomic or PortableDefinitionFamily.Catalog))
            {
                diagnostics.Add(new GenerationDiagnostic("GENV2532", GenerationDiagnosticSeverity.Error,
                    $"Composite part '{part.Name}' references '{id}', but C# composite parts may reference only generated atomic or catalog values.",
                    owner.Locations.Find($"/parts/{index}/type")));
                return null;
            }

            type = "global::" + CSharpAtomicValueEmitter.LowerName(id).FullName;
        }

        if (type is null)
        {
            diagnostics.Add(new GenerationDiagnostic("GENV2532", GenerationDiagnosticSeverity.Error,
                $"Composite part '{part.Name}' has no supported C# representation.", owner.Locations.Find($"/parts/{index}/type")));
            return null;
        }

        var propertyStem = part.Name.Replace('-', '_').Replace('.', '_');
        propertyStem = char.ToUpperInvariant(propertyStem[0]) + propertyStem.Substring(1);
        var lowered = PortableCSharpEmission.Identifier(propertyStem);
        return new Part(part, lowered, type, "p" + index.ToString(System.Globalization.CultureInfo.InvariantCulture), part.Name);
    }

    private static void Validate(
        SemanticIrDefinition definition,
        IReadOnlyList<Part> parts,
        IReadOnlyDictionary<string, SemanticIrDefinition> definitions,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        foreach (var capability in new[]
        {
            "factories.create", "factories.tryCreate", "parsing.parse", "parsing.tryParse",
            "formatting.canonical", "operators.equality", "operators.ordering",
            "serialization.scalar", "serialization.propertyNames",
        })
        {
            if (!definition.Capabilities.IsEnabled(capability))
                Error($"The C# composite standard profile requires '{capability}'.", "/capabilityProfile");
        }

        foreach (var collision in parts.GroupBy(static item => item.Name, StringComparer.Ordinal).Where(static item => item.Count() > 1))
        {
            var members = collision.ToArray();
            diagnostics.Add(new GenerationDiagnostic(
                "GENV2531",
                GenerationDiagnosticSeverity.Error,
                $"Composite parts '{string.Join("', '", members.Select(static item => item.Semantic.Name))}' lower to the same C# property '{collision.Key}'.",
                members[0].Semantic.Source,
                members.Skip(1).Select(static item => item.Semantic.Source).ToArray()));
        }

        if (string.Equals(definition.Encoding!.Normalization, "trim", StringComparison.Ordinal)
            && !parts.Any(static part => part.Semantic.Type.Primitive == SemanticPrimitiveKind.String))
            Error("Composite trim normalization requires at least one string part.", "/encoding/normalization");
        foreach (var part in parts.Where(static part => part.Semantic.Type.DefinitionId is not null))
        {
            var referenced = definitions[part.Semantic.Type.DefinitionId!];
            if (!referenced.Capabilities.IsEnabled("parsing.tryParse") || !referenced.Capabilities.IsEnabled("formatting.canonical"))
                Error($"Generated value part '{part.Semantic.Type.DefinitionId}' must enable TryParse and canonical formatting.", part.Semantic.Source.Pointer + "/type");
        }

        void Error(string message, string pointer) => diagnostics.Add(new GenerationDiagnostic(
            "GENV2533", GenerationDiagnosticSeverity.Error, message, definition.Locations.Find(pointer)));
    }

    private static void EmitConstants(StringBuilder b, SemanticCompositeEncoding e)
    {
        b.Append("    private const string Delimiter = ").Append(PortableCSharpEmission.StringLiteral(e.Delimiter)).AppendLine(";")
            .Append("    private static readonly string EscapeMode = ").Append(PortableCSharpEmission.StringLiteral(e.Escape)).AppendLine(";")
            .Append("    private static readonly string? EncodingVersion = ").Append(e.Version is null ? "null" : PortableCSharpEmission.StringLiteral(e.Version)).AppendLine(";")
            .Append("    private const int MaximumLength = ").Append(e.MaximumLength?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "int.MaxValue").AppendLine(";")
            .AppendLine();
    }

    private static void EmitFactories(StringBuilder b, SemanticIrDefinition d, string typeName, IReadOnlyList<Part> parts)
    {
        b.Append("    public static ").Append(typeName).Append(" Create(").Append(Parameters(parts)).AppendLine(")")
            .AppendLine("    {")
            .Append("        if (!TryCreate(").Append(Arguments(parts)).AppendLine(", out var result))")
            .AppendLine("            throw new global::System.ArgumentException(\"The logical parts cannot be represented by the composite encoding.\");")
            .AppendLine("        return result;")
            .AppendLine("    }").AppendLine()
            .Append("    public static bool TryCreate(").Append(Parameters(parts));
        if (parts.Count > 0) b.Append(", ");
        b.Append("out ").Append(typeName).AppendLine(" result)")
            .AppendLine("    {")
            .AppendLine("        result = default;");
        foreach (var part in parts.Where(static item => item.Semantic.Type.Primitive == SemanticPrimitiveKind.String))
        {
            if (!part.Semantic.Optional) b.Append("        if (").Append(part.Parameter).AppendLine(" is null) return false;");
            if (string.Equals(d.Encoding!.Normalization, "trim", StringComparison.Ordinal))
            {
                if (part.Semantic.Optional) b.Append("        if (").Append(part.Parameter).Append(" is not null) ").Append(part.Parameter).Append(" = ").Append(part.Parameter).AppendLine(".Trim();");
                else b.Append("        ").Append(part.Parameter).Append(" = ").Append(part.Parameter).AppendLine(".Trim();");
            }
        }
        foreach (var part in parts.Where(static item => item.Semantic.Type.DefinitionId is not null))
        {
            if (part.Semantic.Optional)
                b.Append("        if (").Append(part.Parameter).Append(" is not null && !").Append(part.Parameter).AppendLine(".Value.IsDefined) return false;");
            else
                b.Append("        if (!").Append(part.Parameter).AppendLine(".IsDefined) return false;");
        }

        b.Append("        var raw = new string?[] { ");
        foreach (var part in parts) b.Append(RawValue(part)).Append(", ");
        b.AppendLine("};")
            .AppendLine("        if (EscapeMode == \"none\") foreach (var item in raw) if (item is not null && item.Contains(Delimiter, global::System.StringComparison.Ordinal)) return false;")
            .Append("        var last = ").Append(parts.Count - 1).AppendLine(";")
            .AppendLine("        while (last >= 0 && raw[last] is null) last--;")
            .AppendLine("        for (var i = 0; i <= last; i++) if (raw[i] is null) return false;")
            .AppendLine("        var encoded = new global::System.Collections.Generic.List<string>();")
            .AppendLine("        if (EncodingVersion is not null) encoded.Add(EncodeSegment(EncodingVersion!));")
            .AppendLine("        for (var i = 0; i <= last; i++) encoded.Add(EncodeSegment(raw[i]!));")
            .AppendLine("        var canonical = global::System.String.Join(Delimiter, encoded);")
            .AppendLine("        if (canonical.Length > MaximumLength) return false;")
            .Append("        result = new ").Append(typeName).Append("(canonical");
        foreach (var part in parts) b.Append(", ").Append(part.Parameter);
        b.AppendLine(");").AppendLine("        return true;").AppendLine("    }").AppendLine();
    }

    private static void EmitParsing(StringBuilder b, SemanticIrDefinition d, string typeName, IReadOnlyList<Part> parts, CSharpTargetCapabilities target)
    {
        b.Append("    public static ").Append(typeName).AppendLine(" Parse(string value)")
            .AppendLine("    {")
            .AppendLine("        global::System.ArgumentNullException.ThrowIfNull(value);")
            .AppendLine("        if (!TryParse(value, out var result)) throw new global::System.FormatException(\"The value is not a canonical composite encoding.\");")
            .AppendLine("        return result;")
            .AppendLine("    }").AppendLine()
            .Append("    public static bool TryParse(string? value, out ").Append(typeName).AppendLine(" result)")
            .AppendLine("    {")
            .AppendLine("        result = default;")
            .AppendLine("        if (value is null || value.Length > MaximumLength || !TrySplit(value, out var segments)) return false;")
            .AppendLine("        var offset = 0;")
            .AppendLine("        if (EncodingVersion is not null)")
            .AppendLine("        {")
            .AppendLine("            if (segments.Count == 0 || !global::System.String.Equals(segments[0], EncodingVersion, global::System.StringComparison.Ordinal)) return false;")
            .AppendLine("            offset = 1;")
            .AppendLine("        }")
            .Append("        var count = segments.Count - offset; if (count < ").Append(parts.Count(static item => !item.Semantic.Optional)).Append(" || count > ").Append(parts.Count).AppendLine(") return false;");
        for (var i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            if (part.Semantic.Optional)
            {
                b.Append("        ").Append(PropertyType(part)).Append(' ').Append(part.Parameter).AppendLine(" = default;")
                    .Append("        if (count > ").Append(i).AppendLine(")")
                    .AppendLine("        {");
                EmitParsePart(b, part, $"segments[offset + {i}]", "            ");
                b.AppendLine("        }");
            }
            else EmitParsePart(b, part, $"segments[offset + {i}]", "        ");
        }

        b.Append("        if (!TryCreate(").Append(Arguments(parts)).AppendLine(", out result)) return false;")
            .AppendLine("        return global::System.String.Equals(result.Value, value, global::System.StringComparison.Ordinal);")
            .AppendLine("    }").AppendLine();
        if (d.Capabilities.IsEnabled("formatting.span") && target.SpanParsing)
        {
            b.Append("    public static ").Append(typeName).AppendLine(" Parse(string value, global::System.IFormatProvider? provider) => Parse(value);")
                .Append("    public static bool TryParse(string? value, global::System.IFormatProvider? provider, out ").Append(typeName).AppendLine(" result) => TryParse(value, out result);")
                .Append("    public static ").Append(typeName).AppendLine(" Parse(global::System.ReadOnlySpan<char> value, global::System.IFormatProvider? provider) => Parse(value.ToString());")
                .Append("    public static bool TryParse(global::System.ReadOnlySpan<char> value, global::System.IFormatProvider? provider, out ").Append(typeName).AppendLine(" result) => TryParse(value.ToString(), out result);")
                .AppendLine();
        }
        if (d.Capabilities.IsEnabled("formatting.span") && target.Utf8Parsing)
        {
            b.Append("    public static ").Append(typeName).AppendLine(" Parse(global::System.ReadOnlySpan<byte> value, global::System.IFormatProvider? provider) => Parse(global::System.Text.Encoding.UTF8.GetString(value));")
                .Append("    public static bool TryParse(global::System.ReadOnlySpan<byte> value, global::System.IFormatProvider? provider, out ").Append(typeName).AppendLine(" result) => TryParse(global::System.Text.Encoding.UTF8.GetString(value), out result);")
                .AppendLine();
        }
    }

    private static void EmitParsePart(StringBuilder b, Part part, string source, string indent)
    {
        if (!part.Semantic.Optional) b.Append(indent).Append(part.Type).Append(' ').Append(part.Parameter).AppendLine(";");
        if (part.Semantic.Type.Primitive == SemanticPrimitiveKind.String)
            b.Append(indent).Append(part.Parameter).Append(" = ").Append(source).AppendLine(";");
        else if (part.Semantic.Type.DefinitionId is not null)
            b.Append(indent).Append("if (!").Append(part.Type).Append(".TryParse(").Append(source).Append(", out var parsed").Append(part.Parameter).AppendLine(")) return false;")
                .Append(indent).Append(part.Parameter).Append(" = parsed").Append(part.Parameter).AppendLine(";");
        else if (part.Semantic.Optional)
            b.Append(indent).Append("if (!").Append(PrimitiveTryParse(part.Semantic.Type.Primitive!.Value, source, "var parsed" + part.Parameter)).AppendLine(") return false;")
                .Append(indent).Append(part.Parameter).Append(" = parsed").Append(part.Parameter).AppendLine(";");
        else
            b.Append(indent).Append("if (!").Append(PrimitiveTryParse(part.Semantic.Type.Primitive!.Value, source, part.Parameter)).AppendLine(") return false;");
    }

    private static void EmitEncodingHelpers(StringBuilder b, SemanticCompositeEncoding e)
    {
        b.AppendLine("    private static string EncodeSegment(string value)")
            .AppendLine("    {")
            .AppendLine("        if (EscapeMode == \"none\") return value;")
            .AppendLine("        if (EscapeMode == \"backslash\") return value.Replace(\"\\\\\", \"\\\\\\\\\").Replace(Delimiter, \"\\\\\" + Delimiter);")
            .AppendLine("        var bytes = global::System.Text.Encoding.UTF8.GetBytes(value);")
            .AppendLine("        var builder = new global::System.Text.StringBuilder(bytes.Length);")
            .AppendLine("        const string hex = \"0123456789ABCDEF\";")
            .AppendLine("        foreach (var item in bytes)")
            .AppendLine("        {")
            .AppendLine("            var c = (char)item;")
            .AppendLine("            var safe = (item >= (byte)'A' && item <= (byte)'Z') || (item >= (byte)'a' && item <= (byte)'z') || (item >= (byte)'0' && item <= (byte)'9') || c is '.' or '_' or '~' or '-';")
            .AppendLine("            if (safe && Delimiter.IndexOf(c) < 0) builder.Append(c);")
            .AppendLine("            else { builder.Append('%'); builder.Append(hex[item >> 4]); builder.Append(hex[item & 15]); }")
            .AppendLine("        }")
            .AppendLine("        return builder.ToString();")
            .AppendLine("    }").AppendLine()
            .AppendLine("    private static bool TrySplit(string value, out global::System.Collections.Generic.List<string> segments)")
            .AppendLine("    {")
            .AppendLine("        segments = new global::System.Collections.Generic.List<string>();")
            .AppendLine("        if (EscapeMode != \"backslash\")")
            .AppendLine("        {")
            .AppendLine("            foreach (var item in value.Split(new[] { Delimiter }, global::System.StringSplitOptions.None))")
            .AppendLine("            {")
            .AppendLine("                if (EscapeMode == \"percent\")")
            .AppendLine("                {")
            .AppendLine("                    try { segments.Add(global::System.Uri.UnescapeDataString(item)); } catch (global::System.UriFormatException) { return false; }")
            .AppendLine("                }")
            .AppendLine("                else segments.Add(item);")
            .AppendLine("            }")
            .AppendLine("            return true;")
            .AppendLine("        }")
            .AppendLine("        var current = new global::System.Text.StringBuilder();")
            .AppendLine("        for (var i = 0; i < value.Length;)")
            .AppendLine("        {")
            .AppendLine("            if (value[i] == '\\\\')")
            .AppendLine("            {")
            .AppendLine("                if (i + 1 >= value.Length) return false;")
            .AppendLine("                if (value[i + 1] == '\\\\') { current.Append('\\\\'); i += 2; continue; }")
            .AppendLine("                if (i + 1 + Delimiter.Length <= value.Length && global::System.String.CompareOrdinal(value, i + 1, Delimiter, 0, Delimiter.Length) == 0) { current.Append(Delimiter); i += 1 + Delimiter.Length; continue; }")
            .AppendLine("                return false;")
            .AppendLine("            }")
            .AppendLine("            if (i + Delimiter.Length <= value.Length && global::System.String.CompareOrdinal(value, i, Delimiter, 0, Delimiter.Length) == 0) { segments.Add(current.ToString()); current.Clear(); i += Delimiter.Length; continue; }")
            .AppendLine("            current.Append(value[i++]);")
            .AppendLine("        }")
            .AppendLine("        segments.Add(current.ToString());")
            .AppendLine("        return true;")
            .AppendLine("    }").AppendLine();
    }

    private static void EmitValueHelpers(StringBuilder b, IReadOnlyList<Part> parts)
    {
        // Formatting is emitted inline through RawValue; this method keeps future format capabilities bounded.
    }

    private static void EmitEquality(StringBuilder b, string typeName)
    {
        b.Append("    public bool Equals(").Append(typeName).AppendLine(" other) => global::System.String.Equals(canonicalValue, other.canonicalValue, global::System.StringComparison.Ordinal);")
            .AppendLine("    public override bool Equals(object? obj) => obj is " + typeName + " other && Equals(other);")
            .AppendLine("    public override int GetHashCode() => canonicalValue is null ? 0 : global::System.StringComparer.Ordinal.GetHashCode(canonicalValue);")
            .Append("    public int CompareTo(").Append(typeName).AppendLine(" other) => global::System.StringComparer.Ordinal.Compare(canonicalValue, other.canonicalValue);")
            .AppendLine("    int global::System.IComparable.CompareTo(object? obj) => obj is " + typeName + " other ? CompareTo(other) : throw new global::System.ArgumentException(\"Object is not a compatible composite value.\", nameof(obj));")
            .AppendLine("    public override string ToString() => Value;")
            .Append("    public static bool operator ==(").Append(typeName).Append(" left, ").Append(typeName).AppendLine(" right) => left.Equals(right);")
            .Append("    public static bool operator !=(").Append(typeName).Append(" left, ").Append(typeName).AppendLine(" right) => !left.Equals(right);")
            .Append("    public static bool operator <(").Append(typeName).Append(" left, ").Append(typeName).AppendLine(" right) => left.CompareTo(right) < 0;")
            .Append("    public static bool operator >(").Append(typeName).Append(" left, ").Append(typeName).AppendLine(" right) => left.CompareTo(right) > 0;")
            .Append("    public static bool operator <=(").Append(typeName).Append(" left, ").Append(typeName).AppendLine(" right) => left.CompareTo(right) <= 0;")
            .Append("    public static bool operator >=(").Append(typeName).Append(" left, ").Append(typeName).AppendLine(" right) => left.CompareTo(right) >= 0;");
    }

    private static void EmitModernFormatting(StringBuilder b, SemanticIrDefinition d, CSharpTargetCapabilities target)
    {
        if (!d.Capabilities.IsEnabled("formatting.span")) return;
        if (target.SpanFormatting)
        {
            b.AppendLine().AppendLine("    public string ToString(string? format, global::System.IFormatProvider? provider) => ToString();")
                .AppendLine("    public bool TryFormat(global::System.Span<char> destination, out int charsWritten, global::System.ReadOnlySpan<char> format, global::System.IFormatProvider? provider)")
                .AppendLine("    {")
                .AppendLine("        var canonical = Value;")
                .AppendLine("        var source = global::System.MemoryExtensions.AsSpan(canonical);")
                .AppendLine("        if (!source.TryCopyTo(destination)) { charsWritten = 0; return false; }")
                .AppendLine("        charsWritten = canonical.Length; return true;")
                .AppendLine("    }");
        }
        if (target.Utf8Formatting)
        {
            b.AppendLine("    public bool TryFormat(global::System.Span<byte> destination, out int bytesWritten, global::System.ReadOnlySpan<char> format, global::System.IFormatProvider? provider)")
                .AppendLine("    {")
                .AppendLine("        var canonical = Value;")
                .AppendLine("        var required = global::System.Text.Encoding.UTF8.GetByteCount(canonical);")
                .AppendLine("        if (required > destination.Length) { bytesWritten = 0; return false; }")
                .AppendLine("        bytesWritten = global::System.Text.Encoding.UTF8.GetBytes(global::System.MemoryExtensions.AsSpan(canonical), destination); return true;")
                .AppendLine("    }");
        }
    }

    private static void EmitJsonConverter(StringBuilder b, SemanticIrDefinition d, string typeName, IReadOnlyList<Part> parts)
    {
        b.AppendLine().Append("public sealed class ").Append(typeName).Append("JsonConverter : global::System.Text.Json.Serialization.JsonConverter<").Append(typeName).AppendLine(">")
            .AppendLine("{");
        if (string.Equals(d.Encoding!.JsonRepresentation, "scalar", StringComparison.Ordinal))
        {
            b.Append("    public override ").Append(typeName).AppendLine(" Read(ref global::System.Text.Json.Utf8JsonReader reader, global::System.Type typeToConvert, global::System.Text.Json.JsonSerializerOptions options) =>")
                .Append("        ").Append(typeName).AppendLine(".Parse(reader.GetString() ?? throw new global::System.Text.Json.JsonException(\"Expected a composite string.\"));")
                .Append("    public override void Write(global::System.Text.Json.Utf8JsonWriter writer, ").Append(typeName).AppendLine(" value, global::System.Text.Json.JsonSerializerOptions options) => writer.WriteStringValue(value.Value);");
        }
        else
        {
            b.Append("    public override ").Append(typeName).AppendLine(" Read(ref global::System.Text.Json.Utf8JsonReader reader, global::System.Type typeToConvert, global::System.Text.Json.JsonSerializerOptions options)")
                .AppendLine("    {")
                .AppendLine("        using var document = global::System.Text.Json.JsonDocument.ParseValue(ref reader);")
                .AppendLine("        if (document.RootElement.ValueKind != global::System.Text.Json.JsonValueKind.Object) throw new global::System.Text.Json.JsonException(\"Expected a composite object.\");")
                .AppendLine("        var seen = new global::System.Collections.Generic.HashSet<string>(global::System.StringComparer.Ordinal);");
            foreach (var part in parts) b.Append("        ").Append(PropertyType(part)).Append(' ').Append(part.Parameter).AppendLine(" = default;");
            foreach (var part in parts.Where(static item => !item.Semantic.Optional)) b.Append("        var has").Append(part.Name).AppendLine(" = false;");
            b.AppendLine("        foreach (var property in document.RootElement.EnumerateObject())")
                .AppendLine("        {")
                .AppendLine("            if (!seen.Add(property.Name)) throw new global::System.Text.Json.JsonException(\"Duplicate composite part.\");")
                .AppendLine("            switch (property.Name)")
                .AppendLine("            {");
            foreach (var part in parts)
            {
                b.Append("                case ").Append(PortableCSharpEmission.StringLiteral(part.JsonName)).AppendLine(":")
                    .Append("                    ").Append(part.Parameter).Append(" = global::System.Text.Json.JsonSerializer.Deserialize<").Append(PropertyType(part)).AppendLine(">(property.Value.GetRawText(), options);");
                if (!part.Semantic.Optional) b.Append("                    has").Append(part.Name).AppendLine(" = true;");
                b.AppendLine("                    break;");
            }
            b.AppendLine("                default: throw new global::System.Text.Json.JsonException(\"Unknown composite part.\");")
                .AppendLine("            }")
                .AppendLine("        }");
            foreach (var part in parts.Where(static item => !item.Semantic.Optional)) b.Append("        if (!has").Append(part.Name).AppendLine(") throw new global::System.Text.Json.JsonException(\"Missing required composite part.\");");
            b.Append("        if (!").Append(typeName).Append(".TryCreate(").Append(Arguments(parts)).AppendLine(", out var result)) throw new global::System.Text.Json.JsonException(\"Invalid composite parts.\");")
                .AppendLine("        return result;")
                .AppendLine("    }")
                .Append("    public override void Write(global::System.Text.Json.Utf8JsonWriter writer, ").Append(typeName).AppendLine(" value, global::System.Text.Json.JsonSerializerOptions options)")
                .AppendLine("    {")
                .AppendLine("        if (!value.IsDefined) throw new global::System.InvalidOperationException(\"Cannot serialize an undefined composite value.\");")
                .AppendLine("        writer.WriteStartObject();");
            foreach (var part in parts)
            {
                if (part.Semantic.Optional) b.Append("        if (value.").Append(part.Name).AppendLine(" is not null)").AppendLine("        {");
                var indent = part.Semantic.Optional ? "            " : "        ";
                b.Append(indent).Append("writer.WritePropertyName(").Append(PortableCSharpEmission.StringLiteral(part.JsonName)).AppendLine(");")
                    .Append(indent).Append("global::System.Text.Json.JsonSerializer.Serialize(writer, value.").Append(part.Name).AppendLine(", options);");
                if (part.Semantic.Optional) b.AppendLine("        }");
            }
            b.AppendLine("        writer.WriteEndObject();").AppendLine("    }");
        }
        b.Append("    public override ").Append(typeName).AppendLine(" ReadAsPropertyName(ref global::System.Text.Json.Utf8JsonReader reader, global::System.Type typeToConvert, global::System.Text.Json.JsonSerializerOptions options) =>")
            .Append("        ").Append(typeName).AppendLine(".Parse(reader.GetString() ?? throw new global::System.Text.Json.JsonException(\"Expected a composite property name.\"));")
            .Append("    public override void WriteAsPropertyName(global::System.Text.Json.Utf8JsonWriter writer, ").Append(typeName).AppendLine(" value, global::System.Text.Json.JsonSerializerOptions options) => writer.WritePropertyName(value.Value);")
            .AppendLine("}");
    }

    private static string Parameters(IReadOnlyList<Part> parts) => string.Join(", ", parts.Select(static part => PropertyType(part) + " " + part.Parameter));
    private static string Arguments(IReadOnlyList<Part> parts) => string.Join(", ", parts.Select(static part => part.Parameter));
    private static string PropertyType(Part part) => part.Semantic.Optional ? part.Type + "?" : part.Type;
    private static string RawValue(Part part)
    {
        var value = part.Parameter;
        if (part.Semantic.Optional && part.Semantic.Type.Primitive != SemanticPrimitiveKind.String) value += ".Value";
        var formatted = part.Semantic.Type.Primitive is SemanticPrimitiveKind primitive ? PrimitiveFormat(primitive, value) : value + ".ToString()";
        return part.Semantic.Optional ? part.Parameter + " is null ? null : " + formatted : formatted;
    }

    private static string PrimitiveType(SemanticPrimitiveKind kind) => kind switch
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
        SemanticPrimitiveKind.Guid => "global::System.Guid",
        SemanticPrimitiveKind.Date => "global::System.DateOnly",
        SemanticPrimitiveKind.Time => "global::System.TimeOnly",
        SemanticPrimitiveKind.DateTime => "global::System.DateTimeOffset",
        SemanticPrimitiveKind.Duration => "global::System.TimeSpan",
        SemanticPrimitiveKind.Decimal => "decimal",
        SemanticPrimitiveKind.BigInteger => "global::System.Numerics.BigInteger",
        _ => null!,
    };

    private static string PrimitiveFormat(SemanticPrimitiveKind kind, string value) => kind switch
    {
        SemanticPrimitiveKind.String => value,
        SemanticPrimitiveKind.Boolean => value + " ? \"true\" : \"false\"",
        SemanticPrimitiveKind.Guid => value + ".ToString(\"D\")",
        SemanticPrimitiveKind.Date => value + ".ToString(\"yyyy-MM-dd\", global::System.Globalization.CultureInfo.InvariantCulture)",
        SemanticPrimitiveKind.Time or SemanticPrimitiveKind.DateTime => value + ".ToString(\"O\", global::System.Globalization.CultureInfo.InvariantCulture)",
        SemanticPrimitiveKind.Duration => value + ".ToString(\"c\", global::System.Globalization.CultureInfo.InvariantCulture)",
        SemanticPrimitiveKind.Decimal => value + ".ToString(\"G29\", global::System.Globalization.CultureInfo.InvariantCulture)",
        _ => value + ".ToString(global::System.Globalization.CultureInfo.InvariantCulture)",
    };

    private static string PrimitiveTryParse(SemanticPrimitiveKind kind, string source, string target) => kind switch
    {
        SemanticPrimitiveKind.Boolean => "global::System.Boolean.TryParse(" + source + ", out " + target + ")",
        SemanticPrimitiveKind.Guid => "global::System.Guid.TryParseExact(" + source + ", \"D\", out " + target + ")",
        SemanticPrimitiveKind.Date => "global::System.DateOnly.TryParseExact(" + source + ", \"yyyy-MM-dd\", global::System.Globalization.CultureInfo.InvariantCulture, global::System.Globalization.DateTimeStyles.None, out " + target + ")",
        SemanticPrimitiveKind.Time => "global::System.TimeOnly.TryParseExact(" + source + ", \"O\", global::System.Globalization.CultureInfo.InvariantCulture, global::System.Globalization.DateTimeStyles.None, out " + target + ")",
        SemanticPrimitiveKind.DateTime => "global::System.DateTimeOffset.TryParseExact(" + source + ", \"O\", global::System.Globalization.CultureInfo.InvariantCulture, global::System.Globalization.DateTimeStyles.None, out " + target + ")",
        SemanticPrimitiveKind.Duration => "global::System.TimeSpan.TryParseExact(" + source + ", \"c\", global::System.Globalization.CultureInfo.InvariantCulture, out " + target + ")",
        SemanticPrimitiveKind.Decimal => "global::System.Decimal.TryParse(" + source + ", global::System.Globalization.NumberStyles.Number, global::System.Globalization.CultureInfo.InvariantCulture, out " + target + ")",
        SemanticPrimitiveKind.BigInteger => "global::System.Numerics.BigInteger.TryParse(" + source + ", global::System.Globalization.NumberStyles.Integer, global::System.Globalization.CultureInfo.InvariantCulture, out " + target + ")",
        SemanticPrimitiveKind.Int8 => Integral("SByte", source, target),
        SemanticPrimitiveKind.Int16 => Integral("Int16", source, target),
        SemanticPrimitiveKind.Int32 => Integral("Int32", source, target),
        SemanticPrimitiveKind.Int64 => Integral("Int64", source, target),
        SemanticPrimitiveKind.UInt8 => Integral("Byte", source, target),
        SemanticPrimitiveKind.UInt16 => Integral("UInt16", source, target),
        SemanticPrimitiveKind.UInt32 => Integral("UInt32", source, target),
        SemanticPrimitiveKind.UInt64 => Integral("UInt64", source, target),
        _ => "false",
    };

    private static string Integral(string type, string source, string target) => "global::System." + type + ".TryParse(" + source + ", global::System.Globalization.NumberStyles.Integer, global::System.Globalization.CultureInfo.InvariantCulture, out " + target + ")";
}
