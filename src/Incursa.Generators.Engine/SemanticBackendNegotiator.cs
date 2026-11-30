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
        foreach (var rule in definition.Validation.Where(static item => item.ExactNumber is not null))
        {
            var number = rule.ExactNumber!;
            if (number.Kind == SemanticExactNumberKind.Decimal)
            {
                var precision = DigitCount(number.Coefficient!);
                if (profile.MaximumDecimalPrecision is not null && precision > profile.MaximumDecimalPrecision)
                {
                    NumericLimitError(definition, profile, diagnostics, rule, $"precision {precision} exceeds {profile.MaximumDecimalPrecision}");
                }

                if (profile.MaximumDecimalScale is not null && number.Scale > profile.MaximumDecimalScale)
                {
                    NumericLimitError(definition, profile, diagnostics, rule, $"scale {number.Scale} exceeds {profile.MaximumDecimalScale}");
                }
            }

            foreach (var integer in IntegerComponents(number))
            {
                var bits = BitLength(integer);
                if (profile.MaximumIntegerBits is not null && bits > profile.MaximumIntegerBits)
                {
                    NumericLimitError(definition, profile, diagnostics, rule, $"integer width {bits} bits exceeds {profile.MaximumIntegerBits}");
                }
            }
        }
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
        SemanticIrDefinition definition,
        SemanticBackendProfile profile,
        ICollection<GenerationDiagnostic> diagnostics,
        SemanticValidationRule rule,
        string detail) => diagnostics.Add(new GenerationDiagnostic(
            "GENV2404",
            GenerationDiagnosticSeverity.Error,
            $"Backend '{profile.Capabilities.BackendId}' cannot represent exact numeric rule '{rule.Name}': {detail}.",
            definition.Locations.Find(rule.Source.Pointer)));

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
}
