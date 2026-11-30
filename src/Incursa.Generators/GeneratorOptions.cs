namespace Incursa.Generators;

using System;
using Microsoft.CodeAnalysis.Diagnostics;

internal readonly struct GeneratorOptions : IEquatable<GeneratorOptions>
{
    private const string LicenseHeaderKey = "build_property.GeneratedCodeLicenseHeader";
    private const string GenerateValueConvertersKey = "build_property.IncursaGenerateValueConverters";

    public GeneratorOptions(
        string? licenseHeader,
        bool generateValueConverters,
        string? invalidOptionName,
        string? invalidOptionValue)
    {
        LicenseHeader = licenseHeader;
        GenerateValueConverters = generateValueConverters;
        InvalidOptionName = invalidOptionName;
        InvalidOptionValue = invalidOptionValue;
    }

    public string? LicenseHeader { get; }

    public bool GenerateValueConverters { get; }

    public string? InvalidOptionName { get; }

    public string? InvalidOptionValue { get; }

    public bool IsValid => InvalidOptionName is null;

    public static GeneratorOptions From(AnalyzerConfigOptionsProvider provider)
    {
        provider.GlobalOptions.TryGetValue(LicenseHeaderKey, out var licenseHeader);
        if (!provider.GlobalOptions.TryGetValue(GenerateValueConvertersKey, out var rawValue)
            || string.IsNullOrWhiteSpace(rawValue))
        {
            return new GeneratorOptions(licenseHeader ?? string.Empty, false, null, null);
        }

        if (bool.TryParse(rawValue, out var generateValueConverters))
        {
            return new GeneratorOptions(licenseHeader ?? string.Empty, generateValueConverters, null, null);
        }

        return new GeneratorOptions(
            licenseHeader ?? string.Empty,
            false,
            "IncursaGenerateValueConverters",
            rawValue);
    }

    public bool Equals(GeneratorOptions other) =>
        string.Equals(LicenseHeader, other.LicenseHeader, StringComparison.Ordinal)
        && GenerateValueConverters == other.GenerateValueConverters
        && string.Equals(InvalidOptionName, other.InvalidOptionName, StringComparison.Ordinal)
        && string.Equals(InvalidOptionValue, other.InvalidOptionValue, StringComparison.Ordinal);

    public override bool Equals(object? obj) => obj is GeneratorOptions other && Equals(other);

    public override int GetHashCode()
    {
        unchecked
        {
            var hashCode = StringComparer.Ordinal.GetHashCode(LicenseHeader ?? string.Empty);
            hashCode = (hashCode * 397) ^ GenerateValueConverters.GetHashCode();
            hashCode = (hashCode * 397) ^ StringComparer.Ordinal.GetHashCode(InvalidOptionName ?? string.Empty);
            hashCode = (hashCode * 397) ^ StringComparer.Ordinal.GetHashCode(InvalidOptionValue ?? string.Empty);
            return hashCode;
        }
    }
}
