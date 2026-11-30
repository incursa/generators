namespace Incursa.Generators;

using System;
using Microsoft.CodeAnalysis.Diagnostics;

internal readonly struct GeneratorOptions : IEquatable<GeneratorOptions>
{
    private const string LicenseHeaderKey = "build_property.GeneratedCodeLicenseHeader";
    private const string GenerateValueConvertersKey = "build_property.IncursaGenerateValueConverters";
    private const string EnableFastIdIntegrationKey = "build_property.IncursaEnableFastIdIntegration";
    private const string EnableFluentValidationIntegrationKey = "build_property.IncursaEnableFluentValidationIntegration";

    public GeneratorOptions(
        string? licenseHeader,
        bool generateValueConverters,
        bool enableFastIdIntegration,
        bool enableFluentValidationIntegration,
        string? invalidOptionName,
        string? invalidOptionValue)
    {
        LicenseHeader = licenseHeader;
        GenerateValueConverters = generateValueConverters;
        EnableFastIdIntegration = enableFastIdIntegration;
        EnableFluentValidationIntegration = enableFluentValidationIntegration;
        InvalidOptionName = invalidOptionName;
        InvalidOptionValue = invalidOptionValue;
    }

    public string? LicenseHeader { get; }

    public bool GenerateValueConverters { get; }

    public bool EnableFastIdIntegration { get; }

    public bool EnableFluentValidationIntegration { get; }

    public string? InvalidOptionName { get; }

    public string? InvalidOptionValue { get; }

    public bool IsValid => InvalidOptionName is null;

    public static GeneratorOptions From(AnalyzerConfigOptionsProvider provider)
    {
        provider.GlobalOptions.TryGetValue(LicenseHeaderKey, out var licenseHeader);
        if (!TryReadBoolean(provider, GenerateValueConvertersKey, "IncursaGenerateValueConverters", out var generateValueConverters, out var invalidName, out var invalidValue)
            || !TryReadBoolean(provider, EnableFastIdIntegrationKey, "IncursaEnableFastIdIntegration", out var enableFastId, out invalidName, out invalidValue)
            || !TryReadBoolean(provider, EnableFluentValidationIntegrationKey, "IncursaEnableFluentValidationIntegration", out var enableFluentValidation, out invalidName, out invalidValue))
        {
            return new GeneratorOptions(licenseHeader, false, false, false, invalidName, invalidValue);
        }

        return new GeneratorOptions(licenseHeader, generateValueConverters, enableFastId, enableFluentValidation, null, null);
    }

    public bool Equals(GeneratorOptions other) =>
        string.Equals(LicenseHeader, other.LicenseHeader, StringComparison.Ordinal)
        && GenerateValueConverters == other.GenerateValueConverters
        && EnableFastIdIntegration == other.EnableFastIdIntegration
        && EnableFluentValidationIntegration == other.EnableFluentValidationIntegration
        && string.Equals(InvalidOptionName, other.InvalidOptionName, StringComparison.Ordinal)
        && string.Equals(InvalidOptionValue, other.InvalidOptionValue, StringComparison.Ordinal);

    public override bool Equals(object? obj) => obj is GeneratorOptions other && Equals(other);

    public override int GetHashCode()
    {
        unchecked
        {
            var hashCode = StringComparer.Ordinal.GetHashCode(LicenseHeader ?? string.Empty);
            hashCode = (hashCode * 397) ^ GenerateValueConverters.GetHashCode();
            hashCode = (hashCode * 397) ^ EnableFastIdIntegration.GetHashCode();
            hashCode = (hashCode * 397) ^ EnableFluentValidationIntegration.GetHashCode();
            hashCode = (hashCode * 397) ^ StringComparer.Ordinal.GetHashCode(InvalidOptionName ?? string.Empty);
            hashCode = (hashCode * 397) ^ StringComparer.Ordinal.GetHashCode(InvalidOptionValue ?? string.Empty);
            return hashCode;
        }
    }

    private static bool TryReadBoolean(
        AnalyzerConfigOptionsProvider provider,
        string key,
        string name,
        out bool value,
        out string? invalidName,
        out string? invalidValue)
    {
        invalidName = null;
        invalidValue = null;
        if (!provider.GlobalOptions.TryGetValue(key, out var rawValue) || string.IsNullOrWhiteSpace(rawValue))
        {
            value = false;
            return true;
        }

        if (bool.TryParse(rawValue, out value)) return true;
        invalidName = name;
        invalidValue = rawValue;
        return false;
    }
}
