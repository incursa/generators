namespace Incursa.Generators.Engine.Conversions;

public sealed class ConversionStep<TUnit>
    where TUnit : notnull
{
    internal ConversionStep(
        ConversionDescriptor<TUnit> descriptor,
        TUnit source,
        TUnit target,
        bool reversed,
        ExactAffineTransform transform,
        int effectiveAuthorityRank)
    {
        DescriptorIdentity = descriptor.Identity;
        Source = source;
        Target = target;
        Reversed = reversed;
        Transform = transform;
        Exactness = descriptor.Exactness;
        AuthorityIdentity = descriptor.AuthorityIdentity;
        AuthorityRank = effectiveAuthorityRank;
        SourceReference = descriptor.SourceReference;
    }

    public string DescriptorIdentity { get; }

    public TUnit Source { get; }

    public TUnit Target { get; }

    public bool Reversed { get; }

    public ExactAffineTransform Transform { get; }

    public ConversionExactness Exactness { get; }

    public string AuthorityIdentity { get; }

    public int AuthorityRank { get; }

    public string SourceReference { get; }
}

public sealed class ConversionPlan<TUnit>
    where TUnit : notnull
{
    internal ConversionPlan(
        string graphIdentity,
        string definitionSetIdentity,
        TUnit source,
        TUnit target,
        ExactAffineTransform transform,
        IReadOnlyList<ConversionStep<TUnit>> steps)
    {
        GraphIdentity = graphIdentity;
        DefinitionSetIdentity = definitionSetIdentity;
        Source = source;
        Target = target;
        Transform = transform;
        Steps = steps;
    }

    public string GraphIdentity { get; }

    public string DefinitionSetIdentity { get; }

    public TUnit Source { get; }

    public TUnit Target { get; }

    public ExactAffineTransform Transform { get; }

    public IReadOnlyList<ConversionStep<TUnit>> Steps { get; }

    public bool IsExact => Steps.All(static step => step.Exactness == ConversionExactness.Exact);

    public bool IsDerived => Steps.Count > 1 || Steps.Any(static step => step.Reversed);

    public IReadOnlyList<string> SourceDescriptorIdentities =>
        Steps.Select(static step => step.DescriptorIdentity).ToArray();
}

public sealed class ConversionDiagnostic<TUnit>
    where TUnit : notnull
{
    internal ConversionDiagnostic(
        ConversionResolutionStatus status,
        string graphIdentity,
        TUnit source,
        TUnit target,
        string policyIdentity,
        IEnumerable<string>? missingContextKeys = null,
        IEnumerable<string>? conflictingPaths = null)
    {
        Status = status;
        GraphIdentity = graphIdentity;
        Source = source;
        Target = target;
        PolicyIdentity = policyIdentity;
        MissingContextKeys = Array.AsReadOnly((missingContextKeys ?? Array.Empty<string>()).Distinct(StringComparer.Ordinal).OrderBy(static item => item, StringComparer.Ordinal).ToArray());
        ConflictingPaths = Array.AsReadOnly((conflictingPaths ?? Array.Empty<string>()).Distinct(StringComparer.Ordinal).OrderBy(static item => item, StringComparer.Ordinal).ToArray());
    }

    public ConversionResolutionStatus Status { get; }

    public string GraphIdentity { get; }

    public TUnit Source { get; }

    public TUnit Target { get; }

    public string PolicyIdentity { get; }

    public IReadOnlyList<string> MissingContextKeys { get; }

    public IReadOnlyList<string> ConflictingPaths { get; }
}

public sealed class ConversionResolution<TUnit>
    where TUnit : notnull
{
    internal ConversionResolution(
        ConversionResolutionStatus status,
        ConversionPlan<TUnit>? plan,
        ConversionDiagnostic<TUnit>? diagnostic)
    {
        Status = status;
        Plan = plan;
        Diagnostic = diagnostic;
    }

    public ConversionResolutionStatus Status { get; }

    public bool Success => Status == ConversionResolutionStatus.Success;

    public ConversionPlan<TUnit>? Plan { get; }

    public ConversionDiagnostic<TUnit>? Diagnostic { get; }
}

public sealed class ConversionEvaluation<TUnit>
    where TUnit : notnull
{
    internal ConversionEvaluation(
        ConversionEvaluationStatus status,
        decimal value,
        ConversionPlan<TUnit>? plan,
        ConversionDiagnostic<TUnit>? diagnostic,
        Exception? numericException)
    {
        Status = status;
        Value = value;
        Plan = plan;
        Diagnostic = diagnostic;
        NumericException = numericException;
    }

    public ConversionEvaluationStatus Status { get; }

    public bool Success => Status == ConversionEvaluationStatus.Success;

    public decimal Value { get; }

    public ConversionPlan<TUnit>? Plan { get; }

    public ConversionDiagnostic<TUnit>? Diagnostic { get; }

    public Exception? NumericException { get; }
}

public abstract class ConversionException : InvalidOperationException
{
    protected ConversionException()
        : this("Conversion failed.", string.Empty, string.Empty, string.Empty, string.Empty)
    {
    }

    protected ConversionException(string message)
        : this(message, string.Empty, string.Empty, string.Empty, string.Empty)
    {
    }

    protected ConversionException(string message, Exception innerException)
        : this(message, string.Empty, string.Empty, string.Empty, string.Empty, innerException)
    {
    }

    protected ConversionException(
        string message,
        string graphIdentity,
        object sourceUnit,
        object targetUnit,
        string policyIdentity,
        Exception? innerException = null)
        : base(message, innerException)
    {
        GraphIdentity = graphIdentity;
        SourceUnit = sourceUnit;
        TargetUnit = targetUnit;
        PolicyIdentity = policyIdentity;
    }

    public string GraphIdentity { get; }

    public object SourceUnit { get; }

    public object TargetUnit { get; }

    public string PolicyIdentity { get; }

    public string ConstraintIdentity => PolicyIdentity;
}

// These typed diagnostics intentionally do not implement legacy formatter serialization.
#pragma warning disable RCS1194
public sealed class ConversionPathNotFoundException : ConversionException
{
    public ConversionPathNotFoundException()
    {
    }

    public ConversionPathNotFoundException(string message)
        : base(message)
    {
    }

    public ConversionPathNotFoundException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    internal ConversionPathNotFoundException(string graphIdentity, object source, object target, string policyIdentity)
        : base(
            $"No permitted conversion path exists in graph '{graphIdentity}' from '{source}' to '{target}' under policy '{policyIdentity}'.",
            graphIdentity,
            source,
            target,
            policyIdentity)
    {
    }
}

public sealed class ConversionAmbiguousPathException : ConversionException
{
    public ConversionAmbiguousPathException()
    {
        ConflictingPaths = Array.Empty<string>();
    }

    public ConversionAmbiguousPathException(string message)
        : base(message)
    {
        ConflictingPaths = Array.Empty<string>();
    }

    public ConversionAmbiguousPathException(string message, Exception innerException)
        : base(message, innerException)
    {
        ConflictingPaths = Array.Empty<string>();
    }

    internal ConversionAmbiguousPathException(
        string graphIdentity,
        object source,
        object target,
        string policyIdentity,
        IReadOnlyList<string> conflictingPaths)
        : base(
            $"Conflicting equally preferred conversion paths exist in graph '{graphIdentity}' from '{source}' to '{target}' under policy '{policyIdentity}'.",
            graphIdentity,
            source,
            target,
            policyIdentity)
    {
        ConflictingPaths = conflictingPaths;
    }

    public IReadOnlyList<string> ConflictingPaths { get; }
}

public sealed class ConversionContextMissingException : ConversionException
{
    public ConversionContextMissingException()
    {
        MissingContextKeys = Array.Empty<string>();
    }

    public ConversionContextMissingException(string message)
        : base(message)
    {
        MissingContextKeys = Array.Empty<string>();
    }

    public ConversionContextMissingException(string message, Exception innerException)
        : base(message, innerException)
    {
        MissingContextKeys = Array.Empty<string>();
    }

    internal ConversionContextMissingException(
        string graphIdentity,
        object source,
        object target,
        string policyIdentity,
        IReadOnlyList<string> missingContextKeys)
        : base(
            $"A conversion path in graph '{graphIdentity}' from '{source}' to '{target}' requires context that was not supplied under policy '{policyIdentity}'.",
            graphIdentity,
            source,
            target,
            policyIdentity)
    {
        MissingContextKeys = missingContextKeys;
    }

    public IReadOnlyList<string> MissingContextKeys { get; }
}

public sealed class ConversionNumericEvaluationException : ConversionException
{
    public ConversionNumericEvaluationException()
    {
    }

    public ConversionNumericEvaluationException(string message)
        : base(message)
    {
    }

    public ConversionNumericEvaluationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    internal ConversionNumericEvaluationException(
        string graphIdentity,
        object source,
        object target,
        string policyIdentity,
        Exception innerException)
        : base(
            $"The resolved conversion plan in graph '{graphIdentity}' from '{source}' to '{target}' could not be evaluated with the requested numeric representation.",
            graphIdentity,
            source,
            target,
            policyIdentity,
            innerException)
    {
    }
}
#pragma warning restore RCS1194
