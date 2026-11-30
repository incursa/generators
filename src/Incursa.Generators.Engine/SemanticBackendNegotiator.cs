namespace Incursa.Generators.Engine;

using System.Globalization;
using System.Numerics;

public static class SemanticBackendNegotiator
{
    public static bool Validate(
        SemanticIrModel model,
        SemanticBackendProfile profile,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        if (model is null) throw new ArgumentNullException(nameof(model));
        if (profile is null) throw new ArgumentNullException(nameof(profile));
        if (diagnostics is null) throw new ArgumentNullException(nameof(diagnostics));
        var initialErrors = diagnostics.Count(static item => item.Severity == GenerationDiagnosticSeverity.Error);
        if (!profile.SupportsIr(model.Version))
        {
            diagnostics.Add(new GenerationDiagnostic(
                "GENV2401",
                GenerationDiagnosticSeverity.Error,
                $"Backend '{profile.Capabilities.BackendId}' does not support semantic IR version '{model.Version}'."));
            return false;
        }

        foreach (var definition in model.Definitions)
        {
            ValidateTypes(definition, profile, diagnostics);
            ValidateNumericLimits(definition, profile, diagnostics);
            ValidateNumericCapabilities(definition, profile, diagnostics);
            if (definition.Quantity is not null)
            {
                foreach (var capability in new[] { "value.quantity.dimensions", "value.quantity.kinds", "value.quantity.compatibility" })
                {
                    if (!profile.Capabilities.Supports(capability))
                    {
                        diagnostics.Add(new GenerationDiagnostic(
                            "GENV2403",
                            GenerationDiagnosticSeverity.Error,
                            $"Backend '{profile.Capabilities.BackendId}' does not support required semantic capability '{capability}'.",
                            definition.Quantity.Source));
                    }
                }
            }

            foreach (var capability in definition.Capabilities.GetRequiredBackendCapabilities())
            {
                if (!profile.Capabilities.Supports(capability))
                {
                    diagnostics.Add(new GenerationDiagnostic(
                        "GENV2403",
                        GenerationDiagnosticSeverity.Error,
                        $"Backend '{profile.Capabilities.BackendId}' does not support required semantic capability '{capability}'.",
                        definition.Locations.Find("/capabilityProfile")));
                }
            }
        }

        return diagnostics.Count(static item => item.Severity == GenerationDiagnosticSeverity.Error) == initialErrors;
    }

    private static void ValidateNumericLimits(
        SemanticIrDefinition definition,
        SemanticBackendProfile profile,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        foreach (var item in ExactNumbers(definition))
        {
            var number = item.Number;
            if (number.Kind == SemanticExactNumberKind.Decimal)
            {
                var precision = DigitCount(number.Coefficient!);
                if (profile.MaximumDecimalPrecision is not null && precision > profile.MaximumDecimalPrecision)
                {
                    NumericLimitError(profile, diagnostics, item, $"precision {precision} exceeds {profile.MaximumDecimalPrecision}");
                }

                if (profile.MaximumDecimalScale is not null && number.Scale > profile.MaximumDecimalScale)
                {
                    NumericLimitError(profile, diagnostics, item, $"scale {number.Scale} exceeds {profile.MaximumDecimalScale}");
                }
            }

            if (number.Kind == SemanticExactNumberKind.Approximate
                && profile.MaximumDecimalPrecision is not null
                && number.Precision > profile.MaximumDecimalPrecision)
            {
                NumericLimitError(profile, diagnostics, item, $"declared precision {number.Precision} exceeds {profile.MaximumDecimalPrecision}");
            }

            foreach (var integer in IntegerComponents(number))
            {
                var bits = BitLength(integer);
                if (profile.MaximumIntegerBits is not null && bits > profile.MaximumIntegerBits)
                {
                    NumericLimitError(profile, diagnostics, item, $"integer width {bits} bits exceeds {profile.MaximumIntegerBits}");
                }
            }
        }
    }

    private static void ValidateNumericCapabilities(
        SemanticIrDefinition definition,
        SemanticBackendProfile profile,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        foreach (var item in ExactNumbers(definition))
        {
            if (!profile.Supports(item.Number.Kind))
            {
                diagnostics.Add(new GenerationDiagnostic(
                    "GENV2405",
                    GenerationDiagnosticSeverity.Error,
                    $"Backend '{profile.Capabilities.BackendId}' does not support exact-number kind '{item.Number.Kind}'.",
                    item.Location));
            }
        }

        foreach (var transform in definition.Transforms)
        {
            if (!profile.Supports(transform.Kind)) AddTransformError(profile, diagnostics, transform, "GENV2406", $"transform kind '{transform.Kind}'");
            if (!profile.SupportsExactness(transform.Exactness)) AddTransformError(profile, diagnostics, transform, "GENV2407", $"exactness '{transform.Exactness}'");
            if (!profile.SupportsOverflow(transform.Overflow)) AddTransformError(profile, diagnostics, transform, "GENV2407", $"overflow policy '{transform.Overflow}'");
            if (!profile.SupportsRounding(transform.Rounding)) AddTransformError(profile, diagnostics, transform, "GENV2407", $"rounding policy '{transform.Rounding}'");
            if (!profile.SupportsInverse(transform.Inverse)) AddTransformError(profile, diagnostics, transform, "GENV2407", $"inverse policy '{transform.Inverse}'");
            if (!profile.SupportsComposition(transform.Composition)) AddTransformError(profile, diagnostics, transform, "GENV2407", $"composition policy '{transform.Composition}'");
            if (transform.Capability is not null && !profile.Capabilities.Supports($"transform.external.{transform.Capability}"))
            {
                AddTransformError(profile, diagnostics, transform, "GENV2408", $"external evaluator capability '{transform.Capability}'");
            }
        }
    }

    private static void AddTransformError(
        SemanticBackendProfile profile,
        ICollection<GenerationDiagnostic> diagnostics,
        SemanticTransform transform,
        string id,
        string unsupported) => diagnostics.Add(new GenerationDiagnostic(
            id,
            GenerationDiagnosticSeverity.Error,
            $"Backend '{profile.Capabilities.BackendId}' does not support {unsupported} required by transform '{transform.Name}'.",
            transform.Source));

    private static IEnumerable<ExactNumberUse> ExactNumbers(SemanticIrDefinition definition)
    {
        var metadata = definition.Metadata.ToDictionary(static item => item.Name, StringComparer.Ordinal);
        foreach (var member in definition.Members)
        {
            foreach (var property in member.Properties)
            {
                if (!metadata.TryGetValue(property.Key, out var field) || field.Type.Primitive != SemanticPrimitiveKind.Decimal || string.Equals(property.Value, "null", StringComparison.Ordinal)) continue;
                var text = property.Value;
                var negative = text.StartsWith("-", StringComparison.Ordinal);
                if (negative) text = text.Substring(1);
                var point = text.IndexOf('.');
                var scale = point < 0 ? 0 : text.Length - point - 1;
                var coefficient = point < 0 ? text : text.Remove(point, 1);
                coefficient = coefficient.TrimStart('0');
                if (coefficient.Length == 0) coefficient = "0";
                if (negative && !string.Equals(coefficient, "0", StringComparison.Ordinal)) coefficient = "-" + coefficient;
                yield return new ExactNumberUse(
                    new SemanticExactNumber(SemanticExactNumberKind.Decimal, Coefficient: coefficient, Scale: scale),
                    definition.Locations.Find($"/values/{EscapePointer(member.Name)}/properties/{EscapePointer(property.Key)}"),
                    $"catalog member '{member.Name}' metadata '{property.Key}'");
            }
        }

        foreach (var rule in definition.Validation.Where(static item => item.ExactNumber is not null))
        {
            yield return new ExactNumberUse(rule.ExactNumber!, rule.Source, $"numeric rule '{rule.Name}'");
        }

        foreach (var transform in definition.Transforms)
        {
            if (transform.Scale is not null) yield return new ExactNumberUse(transform.Scale, definition.Locations.Find($"{transform.Source.Pointer}/scale"), $"transform '{transform.Name}' scale");
            if (transform.Offset is not null) yield return new ExactNumberUse(transform.Offset, definition.Locations.Find($"{transform.Source.Pointer}/offset"), $"transform '{transform.Name}' offset");
            foreach (var item in IntervalNumbers(transform.Domain, $"{transform.Source.Pointer}/domain", definition)) yield return item;
            foreach (var item in IntervalNumbers(transform.Range, $"{transform.Source.Pointer}/range", definition)) yield return item;
        }
    }

    private static IEnumerable<ExactNumberUse> IntervalNumbers(SemanticNumericInterval? interval, string pointer, SemanticIrDefinition definition)
    {
        if (interval?.Minimum is not null) yield return new ExactNumberUse(interval.Minimum, definition.Locations.Find($"{pointer}/minimum"), "transform interval minimum");
        if (interval?.Maximum is not null) yield return new ExactNumberUse(interval.Maximum, definition.Locations.Find($"{pointer}/maximum"), "transform interval maximum");
    }

    private static IEnumerable<string> IntegerComponents(SemanticExactNumber number)
    {
        if (number.Kind == SemanticExactNumberKind.Integer && number.Value is not null) yield return number.Value;
        if (number.Kind == SemanticExactNumberKind.Decimal && number.Coefficient is not null) yield return number.Coefficient;
        if (number.Kind == SemanticExactNumberKind.Rational)
        {
            if (number.Numerator is not null) yield return number.Numerator;
            if (number.Denominator is not null) yield return number.Denominator;
        }
    }

    private static int DigitCount(string value)
    {
        var digits = value.TrimStart('-').TrimStart('0');
        return Math.Max(1, digits.Length);
    }

    private static int BitLength(string value)
    {
        var number = BigInteger.Abs(BigInteger.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture));
        var bits = 0;
        while (number > BigInteger.Zero)
        {
            bits++;
            number >>= 1;
        }

        return Math.Max(1, bits);
    }

    private static void NumericLimitError(
        SemanticBackendProfile profile,
        ICollection<GenerationDiagnostic> diagnostics,
        ExactNumberUse item,
        string detail) => diagnostics.Add(new GenerationDiagnostic(
            "GENV2404",
            GenerationDiagnosticSeverity.Error,
            $"Backend '{profile.Capabilities.BackendId}' cannot represent {item.Description}: {detail}.",
            item.Location));

    private static void ValidateTypes(
        SemanticIrDefinition definition,
        SemanticBackendProfile profile,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        var types = definition.Metadata.Select(static item => (item.Type, $"/metadata/{EscapePointer(item.Name)}/type"))
            .Concat(definition.Parts.Select((item, index) => (item.Type, $"/parts/{index}/type")))
            .Concat(definition.Storage is null
                ? Array.Empty<(SemanticTypeReference Type, string Pointer)>()
                : new[] { (Type: definition.Storage, Pointer: "/storage") });
        foreach (var (type, pointer) in types.Where(static item => item.Type.Primitive is not null))
        {
            if (!profile.TryMap(type.Primitive!.Value, out _))
            {
                diagnostics.Add(new GenerationDiagnostic(
                    "GENV2402",
                    GenerationDiagnosticSeverity.Error,
                    $"Backend '{profile.Capabilities.BackendId}' has no explicit representation for semantic type '{type.Primitive}'.",
                    definition.Locations.Find(pointer)));
            }
        }
    }

    private static string EscapePointer(string value) => value.Replace("~", "~0").Replace("/", "~1");

    private sealed record ExactNumberUse(SemanticExactNumber Number, SourceLocation Location, string Description);
}
