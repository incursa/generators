namespace Incursa.Generators;

using System;
using System.Text;
using Microsoft.CodeAnalysis;

internal static class GeneratorDiagnostics
{
    private const string Category = "IncursaGenerators";
    private const string HelpLinkUri = "https://github.com/incursa/platform/blob/main/docs/generators.md";

    private static readonly DiagnosticDescriptor ErrorDescriptor = new(
        id: "BG001",
        title: "Generator error",
        messageFormat: "{0}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        helpLinkUri: HelpLinkUri);

    private static readonly DiagnosticDescriptor SkippedDescriptor = new(
        id: "BG002",
        title: "Generator skipped file",
        messageFormat: "{0}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        helpLinkUri: HelpLinkUri);

    private static readonly DiagnosticDescriptor DuplicateHintNameDescriptor = new(
        id: "BG003",
        title: "Duplicate generated hint name",
        messageFormat: "Duplicate generated hint name '{0}'. Skipping duplicate to avoid AddSource collision.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        helpLinkUri: HelpLinkUri);

    private static readonly DiagnosticDescriptor ValidationErrorDescriptor = new(
        id: "BG004",
        title: "Validation error",
        messageFormat: "Validation failed for '{0}': {1}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        helpLinkUri: HelpLinkUri);

    private static readonly DiagnosticDescriptor MissingRequiredPropertyDescriptor = new(
        id: "BG005",
        title: "Missing required property",
        messageFormat: "Required property '{0}' is missing in file '{1}'",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        helpLinkUri: HelpLinkUri);

    private static readonly DiagnosticDescriptor ValidationWarningDescriptor = new(
        id: "BG006",
        title: "Validation warning",
        messageFormat: "Validation warning for '{0}': {1}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        helpLinkUri: HelpLinkUri);

    private static readonly DiagnosticDescriptor InvalidOptionDescriptor = new(
        id: "BG007",
        title: "Invalid generator option",
        messageFormat: "Generator option '{0}' has unsupported value '{1}'. Expected 'true' or 'false'.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        helpLinkUri: HelpLinkUri);

    private static readonly DiagnosticDescriptor IntegrationNotEnabledDescriptor = new(
        id: "BG008",
        title: "Runtime integration not enabled",
        messageFormat: "Definition requires the '{0}' legacy integration; set '{1}' to 'true' and reference its runtime dependency, or migrate to a BCL-core Generator v2 family",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        helpLinkUri: HelpLinkUri);

    private static readonly DiagnosticDescriptor IntegrationDependencyMissingDescriptor = new(
        id: "BG009",
        title: "Runtime integration dependency missing",
        messageFormat: "Generator integration '{0}' is enabled, but required type '{1}' is not available in the consumer compilation",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        helpLinkUri: HelpLinkUri);

    public static void ReportError(SourceProductionContext context, string message, Exception? exception = null, string? filePath = null)
    {
        var messageBuilder = new StringBuilder();

        if (!string.IsNullOrEmpty(filePath))
        {
            messageBuilder.Append($"File: {filePath}. ");
        }

        messageBuilder.Append(message);

        if (exception != null)
        {
            messageBuilder.AppendLine();
            messageBuilder.AppendLine("Exception details:");
            messageBuilder.AppendLine($"  Type: {exception.GetType().Name}");
            messageBuilder.AppendLine($"  Message: {exception.Message}");

            if (exception.InnerException != null)
            {
                messageBuilder.AppendLine($"  Inner Exception: {exception.InnerException.Message}");
            }

            if (!string.IsNullOrEmpty(exception.StackTrace))
            {
                messageBuilder.AppendLine($"  Stack Trace: {exception.StackTrace}");
            }
        }

        context.ReportDiagnostic(Diagnostic.Create(ErrorDescriptor, CreateFileLocation(filePath), messageBuilder.ToString()));
    }

    public static void ReportSkipped(SourceProductionContext context, string message, string? filePath = null)
    {
        var fullMessage = string.IsNullOrEmpty(filePath)
            ? message
            : $"{message} (File: {filePath})";

        context.ReportDiagnostic(Diagnostic.Create(SkippedDescriptor, CreateFileLocation(filePath), fullMessage));
    }

    public static void ReportDuplicateHintName(SourceProductionContext context, string hintName, string? filePath = null)
    {
        context.ReportDiagnostic(Diagnostic.Create(DuplicateHintNameDescriptor, CreateFileLocation(filePath), hintName));
    }

    public static void ReportValidationError(SourceProductionContext context, string itemName, string errorMessage, string? filePath = null)
    {
        var fullMessage = string.IsNullOrEmpty(filePath)
            ? $"{errorMessage}"
            : $"{errorMessage} (File: {filePath})";

        context.ReportDiagnostic(Diagnostic.Create(ValidationErrorDescriptor, CreateFileLocation(filePath), itemName, fullMessage));
    }

    public static void ReportValidationWarning(SourceProductionContext context, string itemName, string warningMessage, string? filePath = null)
    {
        var fullMessage = string.IsNullOrEmpty(filePath)
            ? $"{warningMessage}"
            : $"{warningMessage} (File: {filePath})";

        context.ReportDiagnostic(Diagnostic.Create(ValidationWarningDescriptor, CreateFileLocation(filePath), itemName, fullMessage));
    }

    public static void ReportMissingRequiredProperty(SourceProductionContext context, string propertyName, string filePath)
    {
        context.ReportDiagnostic(Diagnostic.Create(MissingRequiredPropertyDescriptor, CreateFileLocation(filePath), propertyName, filePath));
    }

    public static void ReportInvalidOption(SourceProductionContext context, GeneratorOptions options)
    {
        if (!options.IsValid)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                InvalidOptionDescriptor,
                Location.None,
                options.InvalidOptionName,
                options.InvalidOptionValue));
        }
    }

    public static void ReportIntegrationNotEnabled(
        SourceProductionContext context,
        string integration,
        string propertyName,
        string? filePath) =>
        context.ReportDiagnostic(Diagnostic.Create(
            IntegrationNotEnabledDescriptor,
            CreateFileLocation(filePath),
            integration,
            propertyName));

    public static void ReportIntegrationDependencyMissing(
        SourceProductionContext context,
        string integration,
        string requiredType) =>
        context.ReportDiagnostic(Diagnostic.Create(
            IntegrationDependencyMissingDescriptor,
            Location.None,
            integration,
            requiredType));

    private static Location CreateFileLocation(string? filePath) => string.IsNullOrWhiteSpace(filePath)
        ? Location.None
        : Location.Create(filePath!, default, default);
}
