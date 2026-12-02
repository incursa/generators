namespace Incursa.Generators.Engine.Conversions;

using System.Collections.Concurrent;
using System.Threading;

public sealed class ConversionEnvironment<TUnit>
    where TUnit : notnull
{
    private readonly ConcurrentDictionary<PlanCacheKey, Lazy<ConversionResolution<TUnit>>> plans;
    private readonly ConversionPlanner<TUnit> planner;
    private readonly IConversionContextProvider<TUnit>? contextProvider;
    private int planCompilationCount;

    public ConversionEnvironment(
        string graphIdentity,
        string definitionSetIdentity,
        IEnumerable<ConversionDescriptor<TUnit>> descriptors,
        IConversionContextProvider<TUnit>? contextProvider = null,
        IEqualityComparer<TUnit>? unitComparer = null)
    {
        this.contextProvider = contextProvider;
        planner = new ConversionPlanner<TUnit>(graphIdentity, definitionSetIdentity, descriptors, unitComparer);
        plans = new ConcurrentDictionary<PlanCacheKey, Lazy<ConversionResolution<TUnit>>>(
            new PlanCacheKeyComparer(unitComparer ?? EqualityComparer<TUnit>.Default));
    }

    public string GraphIdentity => planner.GraphIdentity;

    public string DefinitionSetIdentity => planner.DefinitionSetIdentity;

    public int CachedPlanCount => plans.Count;

    public int PlanCompilationCount => Volatile.Read(ref planCompilationCount);

    public ConversionPlan<TUnit> Resolve(
        TUnit source,
        TUnit target,
        ConversionOptions? options = null)
    {
        options ??= ConversionOptions.Default;
        var resolution = TryResolve(source, target, options);
        if (resolution.Success)
        {
            return resolution.Plan!;
        }

        throw CreateResolutionException(resolution.Diagnostic!);
    }

    public ConversionResolution<TUnit> TryResolve(
        TUnit source,
        TUnit target,
        ConversionOptions? options = null)
    {
        options ??= ConversionOptions.Default;
        if (!CanCache(options))
        {
            return ResolveCore(source, target, options);
        }

        var key = new PlanCacheKey(
            DefinitionSetIdentity,
            source,
            target,
            options.SemanticIdentity,
            contextProvider?.StableIdentity ?? string.Empty);
        return plans.GetOrAdd(
            key,
            _ => new Lazy<ConversionResolution<TUnit>>(
                () => ResolveCore(source, target, options),
                LazyThreadSafetyMode.ExecutionAndPublication)).Value;
    }

    public decimal Convert(
        decimal value,
        TUnit source,
        TUnit target,
        ConversionOptions? options = null)
    {
        options ??= ConversionOptions.Default;
        var evaluation = TryConvert(value, source, target, options);
        if (evaluation.Success)
        {
            return evaluation.Value;
        }

        if (evaluation.Status == ConversionEvaluationStatus.NumericFailure)
        {
            throw new ConversionNumericEvaluationException(
                GraphIdentity,
                source,
                target,
                options.SemanticIdentity,
                evaluation.NumericFailureKind ?? ConversionNumericFailureKind.Arithmetic,
                evaluation.NumericException!);
        }

        throw CreateResolutionException(evaluation.Diagnostic!);
    }

    public ConversionEvaluation<TUnit> TryConvert(
        decimal value,
        TUnit source,
        TUnit target,
        ConversionOptions? options = null)
    {
        options ??= ConversionOptions.Default;
        var resolution = TryResolve(source, target, options);
        if (!resolution.Success)
        {
            return new ConversionEvaluation<TUnit>(
                Map(resolution.Status),
                default,
                null,
                resolution.Diagnostic,
                null);
        }

        try
        {
            return new ConversionEvaluation<TUnit>(
                ConversionEvaluationStatus.Success,
                resolution.Plan!.Evaluate(value, options.EvaluationPolicy),
                resolution.Plan,
                null,
                null);
        }
        catch (ArithmeticException exception)
        {
            var failureKind = exception is ConversionNumericFailureException failure
                ? failure.Kind
                : exception is OverflowException
                    ? ConversionNumericFailureKind.Overflow
                    : ConversionNumericFailureKind.Arithmetic;
            return new ConversionEvaluation<TUnit>(
                ConversionEvaluationStatus.NumericFailure,
                default,
                resolution.Plan,
                null,
                exception,
                failureKind);
        }
    }

    public void Precompute(
        ConversionProfile<TUnit> profile,
        ConversionOptions? options = null)
    {
        if (profile is null) throw new ArgumentNullException(nameof(profile));
        options ??= ConversionOptions.Default;
        foreach (var pair in profile.Pairs)
        {
            _ = Resolve(pair.Source, pair.Target, options);
        }
    }

    private static ConversionEvaluationStatus Map(ConversionResolutionStatus status) => status switch
    {
        ConversionResolutionStatus.NoPath => ConversionEvaluationStatus.NoPath,
        ConversionResolutionStatus.AmbiguousPath => ConversionEvaluationStatus.AmbiguousPath,
        ConversionResolutionStatus.MissingContext => ConversionEvaluationStatus.MissingContext,
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };

    private bool CanCache(ConversionOptions options)
    {
        if (options.Context.Values.Count > 0 && options.Context.StableCacheIdentity is null)
        {
            return false;
        }

        return contextProvider is null || contextProvider.StableIdentity is not null;
    }

    private ConversionResolution<TUnit> ResolveCore(TUnit source, TUnit target, ConversionOptions options)
    {
        Interlocked.Increment(ref planCompilationCount);
        return planner.Resolve(source, target, options, contextProvider);
    }

    private ConversionException CreateResolutionException(ConversionDiagnostic<TUnit> diagnostic) =>
        diagnostic.Status switch
        {
            ConversionResolutionStatus.NoPath => new ConversionPathNotFoundException(
                diagnostic.GraphIdentity,
                diagnostic.Source,
                diagnostic.Target,
                diagnostic.PolicyIdentity),
            ConversionResolutionStatus.AmbiguousPath => new ConversionAmbiguousPathException(
                diagnostic.GraphIdentity,
                diagnostic.Source,
                diagnostic.Target,
                diagnostic.PolicyIdentity,
                diagnostic.ConflictingPaths),
            ConversionResolutionStatus.MissingContext => new ConversionContextMissingException(
                diagnostic.GraphIdentity,
                diagnostic.Source,
                diagnostic.Target,
                diagnostic.PolicyIdentity,
                diagnostic.MissingContextKeys),
            _ => throw new ArgumentOutOfRangeException(nameof(diagnostic)),
        };

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Auto)]
    private readonly struct PlanCacheKey
    {
        public PlanCacheKey(string definitionSetIdentity, TUnit source, TUnit target, string optionsIdentity, string providerIdentity)
        {
            DefinitionSetIdentity = definitionSetIdentity;
            Source = source;
            Target = target;
            OptionsIdentity = optionsIdentity;
            ProviderIdentity = providerIdentity;
        }

        public string DefinitionSetIdentity { get; }

        public TUnit Source { get; }

        public TUnit Target { get; }

        public string OptionsIdentity { get; }

        public string ProviderIdentity { get; }
    }

    private sealed class PlanCacheKeyComparer : IEqualityComparer<PlanCacheKey>
    {
        private readonly IEqualityComparer<TUnit> unitComparer;

        public PlanCacheKeyComparer(IEqualityComparer<TUnit> unitComparer)
        {
            this.unitComparer = unitComparer;
        }

        public bool Equals(PlanCacheKey left, PlanCacheKey right) =>
            string.Equals(left.DefinitionSetIdentity, right.DefinitionSetIdentity, StringComparison.Ordinal)
            && unitComparer.Equals(left.Source, right.Source)
            && unitComparer.Equals(left.Target, right.Target)
            && string.Equals(left.OptionsIdentity, right.OptionsIdentity, StringComparison.Ordinal)
            && string.Equals(left.ProviderIdentity, right.ProviderIdentity, StringComparison.Ordinal);

        public int GetHashCode(PlanCacheKey value)
        {
            unchecked
            {
                var hash = StringComparer.Ordinal.GetHashCode(value.DefinitionSetIdentity);
                hash = (hash * 397) ^ unitComparer.GetHashCode(value.Source);
                hash = (hash * 397) ^ unitComparer.GetHashCode(value.Target);
                hash = (hash * 397) ^ StringComparer.Ordinal.GetHashCode(value.OptionsIdentity);
                hash = (hash * 397) ^ StringComparer.Ordinal.GetHashCode(value.ProviderIdentity);
                return hash;
            }
        }
    }
}
