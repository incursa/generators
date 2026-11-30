namespace Incursa.Generators;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using Incursa.Generators.Engine;

#pragma warning disable MA0048 // The backend and its tightly coupled emitter intentionally share one implementation unit.
#pragma warning disable MA0051 // Emission methods keep generated member order visible and auditable.

/// <summary>Reference C# lowering for portable Generator v2 atomic values.</summary>
public sealed class CSharpAtomicValueBackend : SemanticIrBackend
{
    private readonly CSharpTargetCapabilities target;

    public CSharpAtomicValueBackend()
        : this(default)
    {
    }

    public CSharpAtomicValueBackend(CSharpTargetCapabilities target)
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
        foreach (var definition in model.Definitions.Where(static item => item.Family == PortableDefinitionFamily.Atomic))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var loweredName = CSharpAtomicValueEmitter.LowerName(definition.Id);
            if (names.TryGetValue(loweredName.FullName, out var previous))
            {
                diagnostics.Add(new GenerationDiagnostic(
                    "GENV2501",
                    GenerationDiagnosticSeverity.Error,
                    $"Atomic definitions '{previous.Id}' and '{definition.Id}' lower to the same C# type '{loweredName.FullName}'.",
                    definition.Locations.Find("/id"),
                    new[] { previous.Locations.Find("/id") }));
                continue;
            }

            names.Add(loweredName.FullName, definition);
            if (CSharpAtomicValueEmitter.TryEmit(definition, loweredName, target, diagnostics, out var content))
            {
                artifacts.Add(new GeneratedArtifact(loweredName.RelativePath, content, definitionId: definition.Id));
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
            "value.validation",
            "value.normalization",
            "value.factories.create",
            "value.factories.tryCreate",
            "value.parsing.parse",
            "value.parsing.tryParse",
            "value.formatting.canonical",
            "value.conversions.fromStorage.explicit",
            "value.conversions.fromStorage.implicit",
            "value.conversions.toStorage.explicit",
            "value.conversions.toStorage.implicit",
            "value.operators.equality",
            "value.operators.ordering",
            "value.serialization.scalar",
            "value.serialization.propertyNames",
            "value.integrations.json",
            "value.numeric.overflow.checked",
            "value.quantity.dimensions",
            "value.quantity.kinds",
            "value.quantity.compatibility",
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
            new BackendCapabilityProfile("csharp.atomic", "2.0", capabilities),
            new[] { SemanticIrModel.CurrentVersion },
            mappings,
            maximumDecimalPrecision: 29,
            maximumDecimalScale: 28,
            supportedExactNumberKinds: new[] { SemanticExactNumberKind.Integer, SemanticExactNumberKind.Decimal });
    }
}

internal static class CSharpAtomicValueEmitter
{
    internal sealed class LoweredName
    {
        public LoweredName(string namespaceName, string typeName, string fullName, string relativePath)
        {
            Namespace = namespaceName;
            TypeName = typeName;
            FullName = fullName;
            RelativePath = relativePath;
        }

        public string Namespace { get; }

        public string TypeName { get; }

        public string FullName { get; }

        public string RelativePath { get; }
    }

    public static LoweredName LowerName(string definitionId)
    {
        var segments = definitionId.Split('.').Select(LowerIdentifier).ToArray();
        var typeName = segments[segments.Length - 1];
        var namespaceName = segments.Length == 1 ? "Incursa.Generated" : string.Join(".", segments.Take(segments.Length - 1));
        var fullName = namespaceName + "." + typeName;
        return new LoweredName(namespaceName, typeName, fullName, namespaceName.Replace('.', '/') + "/" + typeName + ".atomic.g.cs");
    }

    public static bool TryEmit(
        SemanticIrDefinition definition,
        LoweredName name,
        CSharpTargetCapabilities target,
        ICollection<GenerationDiagnostic> diagnostics,
        out string content)
    {
        content = string.Empty;
        if (definition.Storage?.Primitive is not SemanticPrimitiveKind primitive || !TryStorage(primitive, out var storage)) return false;
        var initialErrors = diagnostics.Count(static item => item.Severity == GenerationDiagnosticSeverity.Error);
        ValidateDefinition(definition, primitive, diagnostics);
        if (diagnostics.Count(static item => item.Severity == GenerationDiagnosticSeverity.Error) != initialErrors) return false;

        var builder = new StringBuilder(12288);
        builder.AppendLine("// <auto-generated />")
            .AppendLine("#nullable enable")
            .Append("namespace ").Append(name.Namespace).AppendLine(";")
            .AppendLine();
        if (definition.Capabilities.IsEnabled("integrations.json"))
        {
            builder.Append("[global::System.Text.Json.Serialization.JsonConverter(typeof(").Append(name.TypeName).AppendLine("JsonConverter))]");
        }

        var interfaces = new List<string>();
        if (definition.Capabilities.IsEnabled("operators.equality")) interfaces.Add($"global::System.IEquatable<{name.TypeName}>");
        if (definition.Capabilities.IsEnabled("operators.ordering"))
        {
            interfaces.Add($"global::System.IComparable<{name.TypeName}>");
            interfaces.Add("global::System.IComparable");
        }
        var modern = definition.Capabilities.IsEnabled("formatting.span");
        if (modern && target.SpanFormatting) interfaces.Add("global::System.ISpanFormattable");
        if (modern && target.SpanParsing) interfaces.Add($"global::System.ISpanParsable<{name.TypeName}>");
        if (modern && target.Utf8Formatting) interfaces.Add("global::System.IUtf8SpanFormattable");
        if (modern && target.Utf8Parsing) interfaces.Add($"global::System.IUtf8SpanParsable<{name.TypeName}>");

        builder.AppendLine("[global::System.CodeDom.Compiler.GeneratedCode(\"Incursa.Generators\", \"2.0\")]");
        builder.Append("public readonly partial struct ").Append(name.TypeName);
        if (interfaces.Count > 0) builder.Append(" : ").Append(string.Join(", ", interfaces));
        builder.AppendLine().AppendLine("{");
        EmitStorage(builder, definition, primitive, storage, name.TypeName);
        EmitNormalization(builder, definition, primitive, storage);
        EmitValidation(builder, definition, primitive, storage);
        EmitFactories(builder, definition, primitive, storage, name.TypeName);
        EmitParsing(builder, definition, primitive, storage, name.TypeName, target);
        EmitFormatting(builder, definition, primitive, name.TypeName, target);
        EmitEquality(builder, definition, primitive, name.TypeName);
        EmitConversions(builder, definition, storage, name.TypeName);
        builder.AppendLine("}");
        if (definition.Capabilities.IsEnabled("integrations.json")) EmitJsonConverter(builder, primitive, storage, name.TypeName);
        content = builder.ToString().Replace("\r\n", "\n");
        return true;
    }

    private static void ValidateDefinition(
        SemanticIrDefinition definition,
        SemanticPrimitiveKind primitive,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        if (definition.Normalization.Count > 0 && !definition.Capabilities.IsEnabled("normalization"))
        {
            Error("GENV2502", "Atomic normalization rules require the normalization capability.", "/normalization");
        }

        if (definition.Validation.Count > 0 && !definition.Capabilities.IsEnabled("validation"))
        {
            Error("GENV2502", "Atomic validation rules require the validation capability.", "/validation");
        }

        if (definition.DefaultBehavior is not ("invalid" or "storageDefault" or "explicit"))
        {
            Error("GENV2502", $"C# atomic lowering does not support default behavior '{definition.DefaultBehavior}'.", "/defaultBehavior");
        }

        if (primitive == SemanticPrimitiveKind.String && string.Equals(definition.DefaultBehavior, "storageDefault", StringComparison.Ordinal))
        {
            Error("GENV2502", "String atomic values cannot use storageDefault because the CLR storage default is null; use invalid or an explicit default.", "/defaultBehavior");
        }

        if (string.Equals(definition.DefaultBehavior, "explicit", StringComparison.Ordinal)
            && (definition.ExplicitDefaultValue is null || !TryLiteral(definition.ExplicitDefaultValue, primitive, out _)))
        {
            Error("GENV2503", "The explicit atomic default cannot be represented by the selected C# storage type.", "/defaultValue");
        }

        foreach (var rule in definition.Validation)
        {
            if (rule.Name is "minLength" or "maxLength" or "pattern")
            {
                if (primitive != SemanticPrimitiveKind.String)
                {
                    Error("GENV2504", $"Validation rule '{rule.Name}' is supported only for string storage.", rule.Source.Pointer);
                }
                else if (string.Equals(rule.Name, "pattern", StringComparison.Ordinal) && !TryPattern(rule.CanonicalValue, out _, out var error))
                {
                    Error("GENV2504", $"Atomic regular expression is invalid: {error}", rule.Source.Pointer);
                }

                continue;
            }

            if (rule.Name is "minimum" or "maximum")
            {
                if (!IsNumeric(primitive) || rule.ExactNumber is null || !TryExactLiteral(rule.ExactNumber, primitive, out _))
                {
                    Error("GENV2504", $"Validation rule '{rule.Name}' is incompatible with the selected C# numeric storage type.", rule.Source.Pointer);
                }

                continue;
            }

            Error("GENV2504", $"C# atomic lowering does not support validation rule '{rule.Name}'.", rule.Source.Pointer);
        }

        void Error(string id, string message, string pointer) => diagnostics.Add(new GenerationDiagnostic(
            id,
            GenerationDiagnosticSeverity.Error,
            message,
            definition.Locations.Find(pointer)));
    }

    private static void EmitStorage(
        StringBuilder builder,
        SemanticIrDefinition definition,
        SemanticPrimitiveKind primitive,
        string storage,
        string typeName)
    {
        var storageDefault = string.Equals(definition.DefaultBehavior, "storageDefault", StringComparison.Ordinal);
        var nullSentinel = primitive == SemanticPrimitiveKind.String && string.Equals(definition.DefaultBehavior, "invalid", StringComparison.Ordinal);
        var needsState = !storageDefault && !nullSentinel;
        if (string.Equals(definition.DefaultBehavior, "explicit", StringComparison.Ordinal))
        {
            TryLiteral(definition.ExplicitDefaultValue!, primitive, out var literal);
            builder.Append("    private static readonly ").Append(storage).Append(" ExplicitDefaultValue = InitializeExplicitDefault();").AppendLine()
                .Append("    private static ").Append(storage).AppendLine(" InitializeExplicitDefault()")
                .AppendLine("    {")
                .Append("        var value = Normalize(").Append(literal).AppendLine(");")
                .AppendLine("        if (!IsValid(value)) throw new global::System.InvalidOperationException(\"The declared explicit default does not satisfy the atomic value contract.\");")
                .AppendLine("        return value;")
                .AppendLine("    }")
                .AppendLine();
        }

        builder.Append("    private readonly ").Append(storage);
        if (nullSentinel) builder.Append('?');
        builder.AppendLine(" value;");
        if (needsState) builder.AppendLine("    private readonly byte state;");
        builder.AppendLine();
        builder.Append("    private ").Append(typeName).Append('(').Append(storage).AppendLine(" value)")
            .AppendLine("    {")
            .AppendLine("        this.value = value;");
        if (needsState) builder.AppendLine("        this.state = 1;");
        builder.AppendLine("    }").AppendLine();

        builder.Append("    public bool IsDefined => ");
        if (storageDefault || string.Equals(definition.DefaultBehavior, "explicit", StringComparison.Ordinal)) builder.AppendLine("true;");
        else if (nullSentinel) builder.AppendLine("this.value is not null;");
        else builder.AppendLine("this.state != 0;");

        builder.Append("    public ").Append(storage).Append(" Value => ");
        if (storageDefault) builder.AppendLine("this.value;");
        else if (string.Equals(definition.DefaultBehavior, "explicit", StringComparison.Ordinal)) builder.AppendLine("this.state == 0 ? ExplicitDefaultValue : this.value;");
        else if (nullSentinel) builder.AppendLine("this.value ?? throw Undefined();");
        else builder.AppendLine("this.state != 0 ? this.value : throw Undefined();");
        builder.AppendLine()
            .AppendLine("    private static global::System.InvalidOperationException Undefined() => new(\"The atomic value is undefined.\");")
            .AppendLine();
    }

    private static void EmitNormalization(StringBuilder builder, SemanticIrDefinition definition, SemanticPrimitiveKind primitive, string storage)
    {
        builder.Append("    private static ").Append(storage).Append(" Normalize(").Append(storage).AppendLine(" value)")
            .AppendLine("    {");
        if (primitive == SemanticPrimitiveKind.String && definition.Capabilities.IsEnabled("normalization"))
        {
            foreach (var rule in definition.Normalization)
            {
                var expression = rule switch
                {
                    "trim" => "value.Trim()",
                    "upperInvariant" => "value.ToUpperInvariant()",
                    "lowerInvariant" => "value.ToLowerInvariant()",
                    "unicodeNfc" => "value.Normalize(global::System.Text.NormalizationForm.FormC)",
                    _ => "value",
                };
                builder.Append("        value = ").Append(expression).AppendLine(";");
            }
        }

        builder.AppendLine("        return value;")
            .AppendLine("    }")
            .AppendLine();
    }

    private static void EmitValidation(StringBuilder builder, SemanticIrDefinition definition, SemanticPrimitiveKind primitive, string storage)
    {
        var pattern = definition.Validation.FirstOrDefault(static item => string.Equals(item.Name, "pattern", StringComparison.Ordinal));
        if (pattern is not null)
        {
            TryPattern(pattern.CanonicalValue, out var value, out _);
            builder.AppendLine("    private static readonly global::System.Text.RegularExpressions.Regex ValidationPattern = new(")
                .Append("        ").Append(PortableCSharpEmission.StringLiteral(value!)).AppendLine(",")
                .AppendLine("        global::System.Text.RegularExpressions.RegexOptions.CultureInvariant,")
                .AppendLine("        global::System.TimeSpan.FromSeconds(1));")
                .AppendLine();
        }

        builder.Append("    private static bool IsValid(").Append(storage).AppendLine(" value)")
            .AppendLine("    {");
        foreach (var rule in definition.Validation)
        {
            switch (rule.Name)
            {
                case "minLength":
                    builder.Append("        if (value.Length < ").Append(rule.CanonicalValue).AppendLine(") return false;");
                    break;
                case "maxLength":
                    builder.Append("        if (value.Length > ").Append(rule.CanonicalValue).AppendLine(") return false;");
                    break;
                case "pattern":
                    builder.AppendLine("        if (!ValidationPattern.IsMatch(value)) return false;");
                    break;
                case "minimum":
                    TryExactLiteral(rule.ExactNumber!, primitive, out var minimum);
                    builder.Append("        if (value < ").Append(minimum).AppendLine(") return false;");
                    break;
                case "maximum":
                    TryExactLiteral(rule.ExactNumber!, primitive, out var maximum);
                    builder.Append("        if (value > ").Append(maximum).AppendLine(") return false;");
                    break;
            }
        }

        builder.AppendLine("        return true;")
            .AppendLine("    }")
            .AppendLine();
    }

    private static void EmitFactories(StringBuilder builder, SemanticIrDefinition definition, SemanticPrimitiveKind primitive, string storage, string typeName)
    {
        var inputType = primitive == SemanticPrimitiveKind.String ? "string?" : storage;
        builder.Append("    private static bool TryCreateCore(").Append(inputType).Append(" value, out ").Append(typeName).AppendLine(" result)")
            .AppendLine("    {");
        if (primitive == SemanticPrimitiveKind.String) builder.AppendLine("        if (value is null) { result = default; return false; }");
        builder.AppendLine("        var normalized = Normalize(value);")
            .AppendLine("        if (!IsValid(normalized)) { result = default; return false; }")
            .Append("        result = new ").Append(typeName).AppendLine("(normalized);")
            .AppendLine("        return true;")
            .AppendLine("    }")
            .AppendLine();

        builder.Append("    private static ").Append(typeName).Append(" FromStorage(").Append(inputType).AppendLine(" value)")
            .AppendLine("    {")
            .AppendLine("        if (!TryCreateCore(value, out var result)) throw new global::System.ArgumentException(\"Value does not satisfy the atomic value contract.\", nameof(value));")
            .AppendLine("        return result;")
            .AppendLine("    }")
            .AppendLine();
        builder.Append("    internal static ").Append(typeName).Append(" FromStorageForJson(").Append(inputType).AppendLine(" value) => FromStorage(value);")
            .AppendLine();
        if (definition.Capabilities.IsEnabled("factories.create"))
        {
            builder.Append("    public static ").Append(typeName).Append(" Create(").Append(inputType).AppendLine(" value) => FromStorage(value);")
                .AppendLine();
        }

        if (definition.Capabilities.IsEnabled("factories.tryCreate"))
        {
            builder.Append("    public static bool TryCreate(").Append(inputType).Append(" value, out ").Append(typeName).AppendLine(" result) => TryCreateCore(value, out result);")
                .AppendLine();
        }
    }

    private static void EmitParsing(StringBuilder builder, SemanticIrDefinition definition, SemanticPrimitiveKind primitive, string storage, string typeName, CSharpTargetCapabilities target)
    {
        builder.Append("    private static bool TryParseStorage(string? text, out ").Append(storage).AppendLine(" value)")
            .AppendLine("    {")
            .AppendLine("        if (text is null) { value = default!; return false; }");
        if (primitive == SemanticPrimitiveKind.String) builder.AppendLine("        value = text; return true;");
        else builder.Append("        return ").Append(ParseExpression(primitive)).AppendLine(";");
        builder
            .AppendLine("    }")
            .AppendLine();
        builder.Append("    internal static ").Append(storage).AppendLine(" ParseStorageForJson(string text)")
            .AppendLine("    {")
            .AppendLine("        if (!TryParseStorage(text, out var value)) throw new global::System.Text.Json.JsonException(\"JSON string is not a canonical atomic value.\");")
            .AppendLine("        return value;")
            .AppendLine("    }")
            .AppendLine();
        builder.Append("    internal static ").Append(typeName).AppendLine(" ParseForJson(string text)")
            .AppendLine("    {")
            .AppendLine("        var value = ParseStorageForJson(text);")
            .AppendLine("        return FromStorage(value);")
            .AppendLine("    }")
            .AppendLine();
        if (definition.Capabilities.IsEnabled("parsing.parse"))
        {
            builder.Append("    public static ").Append(typeName).AppendLine(" Parse(string text)")
                .AppendLine("    {")
                .AppendLine("        global::System.ArgumentNullException.ThrowIfNull(text);")
                .AppendLine("        if (!TryParse(text, out var result)) throw new global::System.FormatException(\"Input is not a valid canonical atomic value.\");")
                .AppendLine("        return result;")
                .AppendLine("    }")
                .AppendLine();
        }

        if (definition.Capabilities.IsEnabled("parsing.tryParse"))
        {
            builder.Append("    public static bool TryParse(string? text, out ").Append(typeName).AppendLine(" result)")
                .AppendLine("    {")
                .AppendLine("        if (!TryParseStorage(text, out var value)) { result = default; return false; }")
                .AppendLine("        return TryCreateCore(value, out result);")
                .AppendLine("    }")
                .AppendLine();
        }

        if (definition.Capabilities.IsEnabled("formatting.span") && target.SpanParsing)
        {
            builder.Append("    public static ").Append(typeName).AppendLine(" Parse(string text, global::System.IFormatProvider? provider) => Parse(text);")
                .Append("    public static bool TryParse(string? text, global::System.IFormatProvider? provider, out ").Append(typeName).AppendLine(" result) => TryParse(text, out result);")
                .Append("    public static ").Append(typeName).AppendLine(" Parse(global::System.ReadOnlySpan<char> text, global::System.IFormatProvider? provider)")
                .AppendLine("    {")
                .AppendLine("        if (!TryParse(text, provider, out var result)) throw new global::System.FormatException(\"Input is not a valid canonical atomic value.\");")
                .AppendLine("        return result;")
                .AppendLine("    }")
                .Append("    public static bool TryParse(global::System.ReadOnlySpan<char> text, global::System.IFormatProvider? provider, out ").Append(typeName).AppendLine(" result) => TryParse(text.ToString(), out result);")
                .AppendLine();
        }

        if (definition.Capabilities.IsEnabled("formatting.span") && target.Utf8Parsing)
        {
            builder.Append("    public static ").Append(typeName).AppendLine(" Parse(global::System.ReadOnlySpan<byte> utf8Text, global::System.IFormatProvider? provider)")
                .AppendLine("    {")
                .AppendLine("        if (!TryParse(utf8Text, provider, out var result)) throw new global::System.FormatException(\"Input is not a valid canonical atomic value.\");")
                .AppendLine("        return result;")
                .AppendLine("    }")
                .Append("    public static bool TryParse(global::System.ReadOnlySpan<byte> utf8Text, global::System.IFormatProvider? provider, out ").Append(typeName).AppendLine(" result) =>")
                .AppendLine("        TryParse(global::System.Text.Encoding.UTF8.GetString(utf8Text), out result);")
                .AppendLine();
        }
    }

    private static void EmitFormatting(StringBuilder builder, SemanticIrDefinition definition, SemanticPrimitiveKind primitive, string typeName, CSharpTargetCapabilities target)
    {
        if (!definition.Capabilities.IsEnabled("formatting.canonical")) return;
        builder.Append("    public override string ToString() => ").Append(FormatExpression(primitive, "this.Value")).AppendLine(";")
            .AppendLine();
        if (!definition.Capabilities.IsEnabled("formatting.span")) return;
        if (target.SpanFormatting)
        {
            builder.AppendLine("    public string ToString(string? format, global::System.IFormatProvider? provider) => ToString();")
                .AppendLine("    public bool TryFormat(global::System.Span<char> destination, out int charsWritten, global::System.ReadOnlySpan<char> format, global::System.IFormatProvider? provider)")
                .AppendLine("    {")
                .AppendLine("        var canonical = ToString();")
                .AppendLine("        var source = global::System.MemoryExtensions.AsSpan(canonical);")
                .AppendLine("        if (!source.TryCopyTo(destination)) { charsWritten = 0; return false; }")
                .AppendLine("        charsWritten = canonical.Length; return true;")
                .AppendLine("    }")
                .AppendLine();
        }

        if (target.Utf8Formatting)
        {
            builder.AppendLine("    public bool TryFormat(global::System.Span<byte> utf8Destination, out int bytesWritten, global::System.ReadOnlySpan<char> format, global::System.IFormatProvider? provider)")
                .AppendLine("    {")
                .AppendLine("        var canonical = ToString();")
                .AppendLine("        var required = global::System.Text.Encoding.UTF8.GetByteCount(canonical);")
                .AppendLine("        if (required > utf8Destination.Length) { bytesWritten = 0; return false; }")
                .AppendLine("        bytesWritten = global::System.Text.Encoding.UTF8.GetBytes(global::System.MemoryExtensions.AsSpan(canonical), utf8Destination); return true;")
                .AppendLine("    }")
                .AppendLine();
        }
    }

    private static void EmitEquality(StringBuilder builder, SemanticIrDefinition definition, SemanticPrimitiveKind primitive, string typeName)
    {
        if (definition.Capabilities.IsEnabled("operators.equality"))
        {
            var equals = primitive == SemanticPrimitiveKind.String
                ? "global::System.StringComparer.Ordinal.Equals(this.Value, other.Value)"
                : "global::System.Collections.Generic.EqualityComparer<" + StorageName(primitive) + ">.Default.Equals(this.Value, other.Value)";
            builder.Append("    public bool Equals(").Append(typeName).AppendLine(" other)")
                .AppendLine("    {")
                .AppendLine("        if (!this.IsDefined || !other.IsDefined) return this.IsDefined == other.IsDefined;")
                .Append("        return ").Append(equals).AppendLine(";")
                .AppendLine("    }")
                .AppendLine()
                .AppendLine("    public override bool Equals(object? obj) => obj is " + typeName + " other && this.Equals(other);")
                .AppendLine("    public override int GetHashCode() => this.IsDefined ? this.Value.GetHashCode() : 0;")
                .Append("    public static bool operator ==(").Append(typeName).Append(" left, ").Append(typeName).AppendLine(" right) => left.Equals(right);")
                .Append("    public static bool operator !=(").Append(typeName).Append(" left, ").Append(typeName).AppendLine(" right) => !left.Equals(right);")
                .AppendLine();
        }

        if (definition.Capabilities.IsEnabled("operators.ordering"))
        {
            var compare = primitive == SemanticPrimitiveKind.String
                ? "global::System.StringComparer.Ordinal.Compare(this.Value, other.Value)"
                : "global::System.Collections.Generic.Comparer<" + StorageName(primitive) + ">.Default.Compare(this.Value, other.Value)";
            builder.Append("    public int CompareTo(").Append(typeName).AppendLine(" other)")
                .AppendLine("    {")
                .AppendLine("        if (!this.IsDefined) return other.IsDefined ? -1 : 0;")
                .AppendLine("        if (!other.IsDefined) return 1;")
                .Append("        return ").Append(compare).AppendLine(";")
                .AppendLine("    }")
                .AppendLine()
                .AppendLine("    int global::System.IComparable.CompareTo(object? obj) => obj is " + typeName + " other ? this.CompareTo(other) : throw new global::System.ArgumentException(\"Object must have the matching atomic value type.\", nameof(obj));")
                .Append("    public static bool operator <(").Append(typeName).Append(" left, ").Append(typeName).AppendLine(" right) => left.CompareTo(right) < 0;")
                .Append("    public static bool operator <=(").Append(typeName).Append(" left, ").Append(typeName).AppendLine(" right) => left.CompareTo(right) <= 0;")
                .Append("    public static bool operator >(").Append(typeName).Append(" left, ").Append(typeName).AppendLine(" right) => left.CompareTo(right) > 0;")
                .Append("    public static bool operator >=(").Append(typeName).Append(" left, ").Append(typeName).AppendLine(" right) => left.CompareTo(right) >= 0;")
                .AppendLine();
        }
    }

    private static void EmitConversions(StringBuilder builder, SemanticIrDefinition definition, string storage, string typeName)
    {
        if (definition.Capabilities.TryGet("conversions.fromStorage", out var from) && !string.Equals(from, "none", StringComparison.Ordinal))
        {
            builder.Append("    public static ").Append(from).Append(" operator ").Append(typeName).Append('(').Append(storage).AppendLine(" value) => FromStorage(value);");
        }

        if (definition.Capabilities.TryGet("conversions.toStorage", out var to) && !string.Equals(to, "none", StringComparison.Ordinal))
        {
            builder.Append("    public static ").Append(to).Append(" operator ").Append(storage).Append('(').Append(typeName).AppendLine(" value) => value.Value;");
        }

        builder.AppendLine();
    }

    private static void EmitJsonConverter(StringBuilder builder, SemanticPrimitiveKind primitive, string storage, string typeName)
    {
        builder.Append("internal sealed class ").Append(typeName).Append("JsonConverter : global::System.Text.Json.Serialization.JsonConverter<").Append(typeName).AppendLine(">")
            .AppendLine("{")
            .Append("    public override ").Append(typeName).AppendLine(" Read(ref global::System.Text.Json.Utf8JsonReader reader, global::System.Type typeToConvert, global::System.Text.Json.JsonSerializerOptions options)")
            .AppendLine("    {")
            .Append("        var value = ").Append(JsonReadExpression(primitive, typeName)).AppendLine(";")
            .Append("        return ").Append(typeName).AppendLine(".FromStorageForJson(value);")
            .AppendLine("    }")
            .AppendLine()
            .Append("    public override void Write(global::System.Text.Json.Utf8JsonWriter writer, ").Append(typeName).AppendLine(" value, global::System.Text.Json.JsonSerializerOptions options)")
            .AppendLine("    {")
            .Append("        ").Append(JsonWriteStatement(primitive, "value.Value")).AppendLine()
            .AppendLine("    }")
            .AppendLine()
            .Append("    public override ").Append(typeName).AppendLine(" ReadAsPropertyName(ref global::System.Text.Json.Utf8JsonReader reader, global::System.Type typeToConvert, global::System.Text.Json.JsonSerializerOptions options) =>")
            .Append("        ").Append(typeName).AppendLine(".ParseForJson(reader.GetString() ?? throw new global::System.Text.Json.JsonException(\"Atomic property name cannot be null.\"));")
            .AppendLine()
            .Append("    public override void WriteAsPropertyName(global::System.Text.Json.Utf8JsonWriter writer, ").Append(typeName).AppendLine(" value, global::System.Text.Json.JsonSerializerOptions options) =>")
            .AppendLine("        writer.WritePropertyName(value.ToString());")
            .AppendLine("}");
    }

    private static string ParseExpression(SemanticPrimitiveKind primitive) => primitive switch
    {
        SemanticPrimitiveKind.String => "Assign(text, out value)",
        SemanticPrimitiveKind.Boolean => "bool.TryParse(text, out value)",
        SemanticPrimitiveKind.Int8 => "sbyte.TryParse(text, global::System.Globalization.NumberStyles.AllowLeadingSign, global::System.Globalization.CultureInfo.InvariantCulture, out value)",
        SemanticPrimitiveKind.Int16 => "short.TryParse(text, global::System.Globalization.NumberStyles.AllowLeadingSign, global::System.Globalization.CultureInfo.InvariantCulture, out value)",
        SemanticPrimitiveKind.Int32 => "int.TryParse(text, global::System.Globalization.NumberStyles.AllowLeadingSign, global::System.Globalization.CultureInfo.InvariantCulture, out value)",
        SemanticPrimitiveKind.Int64 => "long.TryParse(text, global::System.Globalization.NumberStyles.AllowLeadingSign, global::System.Globalization.CultureInfo.InvariantCulture, out value)",
        SemanticPrimitiveKind.UInt8 => "byte.TryParse(text, global::System.Globalization.NumberStyles.None, global::System.Globalization.CultureInfo.InvariantCulture, out value)",
        SemanticPrimitiveKind.UInt16 => "ushort.TryParse(text, global::System.Globalization.NumberStyles.None, global::System.Globalization.CultureInfo.InvariantCulture, out value)",
        SemanticPrimitiveKind.UInt32 => "uint.TryParse(text, global::System.Globalization.NumberStyles.None, global::System.Globalization.CultureInfo.InvariantCulture, out value)",
        SemanticPrimitiveKind.UInt64 => "ulong.TryParse(text, global::System.Globalization.NumberStyles.None, global::System.Globalization.CultureInfo.InvariantCulture, out value)",
        SemanticPrimitiveKind.Guid => "global::System.Guid.TryParseExact(text, \"D\", out value)",
        SemanticPrimitiveKind.Date => "global::System.DateOnly.TryParseExact(text, \"yyyy-MM-dd\", global::System.Globalization.CultureInfo.InvariantCulture, global::System.Globalization.DateTimeStyles.None, out value)",
        SemanticPrimitiveKind.Time => "global::System.TimeOnly.TryParseExact(text, \"O\", global::System.Globalization.CultureInfo.InvariantCulture, global::System.Globalization.DateTimeStyles.None, out value)",
        SemanticPrimitiveKind.DateTime => "global::System.DateTimeOffset.TryParseExact(text, \"O\", global::System.Globalization.CultureInfo.InvariantCulture, global::System.Globalization.DateTimeStyles.None, out value)",
        SemanticPrimitiveKind.Duration => "global::System.TimeSpan.TryParseExact(text, \"c\", global::System.Globalization.CultureInfo.InvariantCulture, out value)",
        SemanticPrimitiveKind.Decimal => "decimal.TryParse(text, global::System.Globalization.NumberStyles.AllowLeadingSign | global::System.Globalization.NumberStyles.AllowDecimalPoint, global::System.Globalization.CultureInfo.InvariantCulture, out value)",
        SemanticPrimitiveKind.BigInteger => "global::System.Numerics.BigInteger.TryParse(text, global::System.Globalization.NumberStyles.AllowLeadingSign, global::System.Globalization.CultureInfo.InvariantCulture, out value)",
        _ => "false",
    };

    private static string FormatExpression(SemanticPrimitiveKind primitive, string value) => primitive switch
    {
        SemanticPrimitiveKind.String => value,
        SemanticPrimitiveKind.Boolean => value + " ? \"true\" : \"false\"",
        SemanticPrimitiveKind.Guid => value + ".ToString(\"D\", global::System.Globalization.CultureInfo.InvariantCulture)",
        SemanticPrimitiveKind.Date => value + ".ToString(\"yyyy-MM-dd\", global::System.Globalization.CultureInfo.InvariantCulture)",
        SemanticPrimitiveKind.Time or SemanticPrimitiveKind.DateTime => value + ".ToString(\"O\", global::System.Globalization.CultureInfo.InvariantCulture)",
        SemanticPrimitiveKind.Duration => value + ".ToString(\"c\", global::System.Globalization.CultureInfo.InvariantCulture)",
        SemanticPrimitiveKind.Decimal => value + ".ToString(\"G29\", global::System.Globalization.CultureInfo.InvariantCulture)",
        _ => value + ".ToString(global::System.Globalization.CultureInfo.InvariantCulture)",
    };

    private static string JsonReadExpression(SemanticPrimitiveKind primitive, string typeName) => primitive switch
    {
        SemanticPrimitiveKind.String => "reader.GetString() ?? throw new global::System.Text.Json.JsonException(\"Atomic string cannot be null.\")",
        SemanticPrimitiveKind.Boolean => "reader.GetBoolean()",
        SemanticPrimitiveKind.Int8 => "reader.GetSByte()",
        SemanticPrimitiveKind.Int16 => "reader.GetInt16()",
        SemanticPrimitiveKind.Int32 => "reader.GetInt32()",
        SemanticPrimitiveKind.Int64 => "reader.GetInt64()",
        SemanticPrimitiveKind.UInt8 => "reader.GetByte()",
        SemanticPrimitiveKind.UInt16 => "reader.GetUInt16()",
        SemanticPrimitiveKind.UInt32 => "reader.GetUInt32()",
        SemanticPrimitiveKind.UInt64 => "reader.GetUInt64()",
        SemanticPrimitiveKind.Decimal => "reader.GetDecimal()",
        _ => typeName + ".ParseStorageForJson(reader.GetString() ?? throw new global::System.Text.Json.JsonException(\"Atomic value must be a JSON string.\"))",
    };

    private static string JsonWriteStatement(SemanticPrimitiveKind primitive, string value) => primitive switch
    {
        SemanticPrimitiveKind.String or SemanticPrimitiveKind.Guid or SemanticPrimitiveKind.Date or SemanticPrimitiveKind.Time or SemanticPrimitiveKind.DateTime or SemanticPrimitiveKind.Duration or SemanticPrimitiveKind.BigInteger => $"writer.WriteStringValue({FormatExpression(primitive, value)});",
        SemanticPrimitiveKind.Boolean => $"writer.WriteBooleanValue({value});",
        _ => $"writer.WriteNumberValue({value});",
    };

    private static bool TryStorage(SemanticPrimitiveKind primitive, out string storage)
    {
        storage = StorageName(primitive);
        return primitive != SemanticPrimitiveKind.Rational;
    }

    private static string StorageName(SemanticPrimitiveKind primitive) => primitive switch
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
        _ => string.Empty,
    };

    private static bool IsNumeric(SemanticPrimitiveKind primitive) => primitive is >= SemanticPrimitiveKind.Int8 and <= SemanticPrimitiveKind.UInt64
        or SemanticPrimitiveKind.Decimal
        or SemanticPrimitiveKind.BigInteger;

    private static bool TryLiteral(string value, SemanticPrimitiveKind primitive, out string literal)
    {
        literal = string.Empty;
        switch (primitive)
        {
            case SemanticPrimitiveKind.String:
                literal = PortableCSharpEmission.StringLiteral(value);
                return true;
            case SemanticPrimitiveKind.Boolean when bool.TryParse(value, out var boolean):
                literal = boolean ? "true" : "false";
                return true;
            case SemanticPrimitiveKind.Guid when Guid.TryParseExact(value, "D", out _):
                literal = "new global::System.Guid(" + PortableCSharpEmission.StringLiteral(value) + ")";
                return true;
            case SemanticPrimitiveKind.Date when DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _):
                literal = "global::System.DateOnly.ParseExact(" + PortableCSharpEmission.StringLiteral(value) + ", \"yyyy-MM-dd\", global::System.Globalization.CultureInfo.InvariantCulture)";
                return true;
            case SemanticPrimitiveKind.Time when DateTime.TryParseExact(value, "HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture, DateTimeStyles.None, out _):
                literal = "global::System.TimeOnly.ParseExact(" + PortableCSharpEmission.StringLiteral(value) + ", \"O\", global::System.Globalization.CultureInfo.InvariantCulture)";
                return true;
            case SemanticPrimitiveKind.DateTime when DateTimeOffset.TryParseExact(value, "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out _):
                literal = "global::System.DateTimeOffset.ParseExact(" + PortableCSharpEmission.StringLiteral(value) + ", \"O\", global::System.Globalization.CultureInfo.InvariantCulture)";
                return true;
            case SemanticPrimitiveKind.Duration when TimeSpan.TryParseExact(value, "c", CultureInfo.InvariantCulture, out _):
                literal = "global::System.TimeSpan.ParseExact(" + PortableCSharpEmission.StringLiteral(value) + ", \"c\", global::System.Globalization.CultureInfo.InvariantCulture)";
                return true;
            case SemanticPrimitiveKind.BigInteger when BigInteger.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _):
                literal = "global::System.Numerics.BigInteger.Parse(" + PortableCSharpEmission.StringLiteral(value) + ", global::System.Globalization.CultureInfo.InvariantCulture)";
                return true;
            default:
                return PortableCSharpEmission.TryNumericLiteral(value, StorageName(primitive), out literal, out _);
        }
    }

    private static bool TryExactLiteral(SemanticExactNumber number, SemanticPrimitiveKind primitive, out string literal)
    {
        literal = string.Empty;
        if (number.Kind == SemanticExactNumberKind.Integer) return TryLiteral(number.Value!, primitive, out literal);
        if (number.Kind != SemanticExactNumberKind.Decimal || primitive != SemanticPrimitiveKind.Decimal) return false;
        var coefficient = number.Coefficient!;
        var negative = coefficient.StartsWith("-", StringComparison.Ordinal);
        var digits = coefficient.TrimStart('-');
        var scale = number.Scale!.Value;
        if (scale > 0)
        {
            digits = digits.PadLeft(scale + 1, '0');
            digits = digits.Insert(digits.Length - scale, ".");
        }

        return TryLiteral((negative ? "-" : string.Empty) + digits, primitive, out literal);
    }

    private static bool TryPattern(string canonicalValue, out string? pattern, out string error)
    {
        pattern = null;
        error = string.Empty;
        try
        {
            using var document = JsonDocument.Parse(canonicalValue);
            pattern = document.RootElement.GetString();
            if (pattern is null) { error = "pattern must be a string"; return false; }
            _ = new Regex(pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
            return true;
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            error = exception.Message;
            return false;
        }
    }

    private static string LowerIdentifier(string value)
    {
        var lowered = value.Replace('-', '_');
        if (lowered.Length == 0 || char.IsDigit(lowered[0])) lowered = "_" + lowered;
        return PortableCSharpEmission.Identifier(lowered);
    }
}
