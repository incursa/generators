namespace Incursa.Generators.Engine.Conversions;

public sealed class ConversionPlanner<TUnit>
    where TUnit : notnull
{
    private readonly IReadOnlyList<ConversionDescriptor<TUnit>> descriptors;
    private readonly IEqualityComparer<TUnit> unitComparer;

    public ConversionPlanner(
        string graphIdentity,
        string definitionSetIdentity,
        IEnumerable<ConversionDescriptor<TUnit>> descriptors,
        IEqualityComparer<TUnit>? unitComparer = null)
    {
        if (string.IsNullOrWhiteSpace(graphIdentity)) throw new ArgumentException("A graph identity is required.", nameof(graphIdentity));
        if (string.IsNullOrWhiteSpace(definitionSetIdentity)) throw new ArgumentException("A definition-set identity is required.", nameof(definitionSetIdentity));
        if (descriptors is null) throw new ArgumentNullException(nameof(descriptors));

        GraphIdentity = graphIdentity;
        DefinitionSetIdentity = definitionSetIdentity;
        this.unitComparer = unitComparer ?? EqualityComparer<TUnit>.Default;

        var ordered = descriptors.OrderBy(static item => item.Identity, StringComparer.Ordinal).ToArray();
        var duplicate = ordered
            .GroupBy(static item => item.Identity, StringComparer.Ordinal)
            .FirstOrDefault(static group => group.Count() > 1);
        if (duplicate is not null)
        {
            throw new ArgumentException($"Descriptor identity '{duplicate.Key}' is duplicated.", nameof(descriptors));
        }

        this.descriptors = Array.AsReadOnly(ordered);
    }

    public string GraphIdentity { get; }

    public string DefinitionSetIdentity { get; }

    // The traversal is intentionally kept as one auditable Dijkstra loop.
#pragma warning disable MA0051
    public ConversionResolution<TUnit> Resolve(
        TUnit source,
        TUnit target,
        ConversionOptions? options = null,
        IConversionContextProvider<TUnit>? contextProvider = null)
    {
        options ??= ConversionOptions.Default;
        if (unitComparer.Equals(source, target))
        {
            return Success(source, target, ExactAffineTransform.Identity, Array.Empty<ConversionStep<TUnit>>());
        }

        var initial = new PathState(source, ExactAffineTransform.Identity, Array.Empty<ConversionStep<TUnit>>(), PathCost.Empty, string.Empty);
        var frontier = new List<PathState> { initial };
        var labelsByUnit = new Dictionary<TUnit, List<PathState>>(unitComparer)
        {
            [source] = new List<PathState> { initial },
        };
        var candidates = new List<PathState>();
        PathCost? targetCost = null;

        while (frontier.Count > 0)
        {
            var index = FindMinimum(frontier);
            var current = frontier[index];
            frontier.RemoveAt(index);

            if (targetCost.HasValue && current.Cost.Compare(targetCost.Value) > 0)
            {
                break;
            }

            if (!labelsByUnit[current.Unit].Contains(current))
            {
                continue;
            }

            if (unitComparer.Equals(current.Unit, target))
            {
                targetCost ??= current.Cost;
                if (current.Cost.Compare(targetCost.Value) == 0)
                {
                    candidates.Add(current);
                }

                continue;
            }

            foreach (var edge in EdgesFrom(current.Unit, options, contextProvider))
            {
                if (!edge.Descriptor.Composable && !unitComparer.Equals(edge.Target, target))
                {
                    continue;
                }

                var nextCost = current.Cost.Add(edge);
                if (targetCost.HasValue && nextCost.Compare(targetCost.Value) > 0)
                {
                    continue;
                }

                var steps = new ConversionStep<TUnit>[current.Steps.Count + 1];
                for (var stepIndex = 0; stepIndex < current.Steps.Count; stepIndex++)
                {
                    steps[stepIndex] = current.Steps[stepIndex];
                }

                steps[steps.Length - 1] = new ConversionStep<TUnit>(
                    edge.Descriptor,
                    current.Unit,
                    edge.Target,
                    edge.Reversed,
                    edge.Transform,
                    edge.AuthorityRank);

                var next = new PathState(
                    edge.Target,
                    current.Transform.Then(edge.Transform),
                    Array.AsReadOnly(steps),
                    nextCost,
                    AppendPath(current.StablePath, edge.Descriptor.Identity, edge.Reversed));
                if (TryRetainLabel(labelsByUnit, next))
                {
                    frontier.Add(next);
                }
            }
        }

        if (candidates.Count == 0)
        {
            var relevantMissingContext = new HashSet<string>(StringComparer.Ordinal);
            var status = HasContextDependentPath(source, target, options, contextProvider, relevantMissingContext)
                ? ConversionResolutionStatus.MissingContext
                : ConversionResolutionStatus.NoPath;
            return new ConversionResolution<TUnit>(
                status,
                null,
                new ConversionDiagnostic<TUnit>(
                    status,
                    GraphIdentity,
                    source,
                    target,
                    options.SemanticIdentity,
                    relevantMissingContext));
        }

        candidates.Sort(static (left, right) => string.CompareOrdinal(left.StablePath, right.StablePath));
        var selected = candidates[0];
        var conflicts = candidates
            .Where(candidate => candidate.Transform != selected.Transform
                || !candidate.Precision.IsEquivalentTo(selected.Precision)
                || !string.Equals(candidate.PrecisionBoundaryTrace, selected.PrecisionBoundaryTrace, StringComparison.Ordinal))
            .Select(static candidate => candidate.StablePath)
            .Prepend(selected.StablePath)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(static item => item, StringComparer.Ordinal)
            .ToArray();
        if (conflicts.Length > 1)
        {
            return new ConversionResolution<TUnit>(
                ConversionResolutionStatus.AmbiguousPath,
                null,
                new ConversionDiagnostic<TUnit>(
                    ConversionResolutionStatus.AmbiguousPath,
                    GraphIdentity,
                    source,
                    target,
                    options.SemanticIdentity,
                    conflictingPaths: conflicts));
        }

        return Success(source, target, selected.Transform, selected.Steps);
    }
#pragma warning restore MA0051

    private static int FindMinimum(IReadOnlyList<PathState> frontier)
    {
        var selected = 0;
        for (var index = 1; index < frontier.Count; index++)
        {
            var comparison = frontier[index].Cost.Compare(frontier[selected].Cost);
            if (comparison < 0 || (comparison == 0 && string.CompareOrdinal(frontier[index].StablePath, frontier[selected].StablePath) < 0))
            {
                selected = index;
            }
        }

        return selected;
    }

    private static string AppendPath(string path, string descriptorIdentity, bool reversed) =>
        string.Concat(path, ConversionIdentity.Segment(reversed ? "reverse" : "forward", descriptorIdentity));

    private bool TryRetainLabel(IDictionary<TUnit, List<PathState>> labelsByUnit, PathState candidate)
    {
        if (!labelsByUnit.TryGetValue(candidate.Unit, out var labels))
        {
            labels = new List<PathState>();
            labelsByUnit.Add(candidate.Unit, labels);
        }

        foreach (var label in labels)
        {
            if (label.Cost.IsEquivalentTo(candidate.Cost)
                && label.Transform == candidate.Transform
                && label.HasAffineOffsetHistory == candidate.HasAffineOffsetHistory
                && string.Equals(label.PrecisionBoundaryTrace, candidate.PrecisionBoundaryTrace, StringComparison.Ordinal)
                && label.Precision.IsEquivalentTo(candidate.Precision))
            {
                if (string.CompareOrdinal(label.StablePath, candidate.StablePath) <= 0) return false;
            }
            else if (label.Cost.SafelyDominates(candidate.Cost))
            {
                return false;
            }
        }

        labels.RemoveAll(label =>
            (label.Cost.IsEquivalentTo(candidate.Cost)
                && label.Transform == candidate.Transform
                && label.HasAffineOffsetHistory == candidate.HasAffineOffsetHistory
                && string.Equals(label.PrecisionBoundaryTrace, candidate.PrecisionBoundaryTrace, StringComparison.Ordinal)
                && label.Precision.IsEquivalentTo(candidate.Precision)
                && string.CompareOrdinal(candidate.StablePath, label.StablePath) < 0)
            || candidate.Cost.SafelyDominates(label.Cost));
        labels.Add(candidate);
        return true;
    }

    private ConversionResolution<TUnit> Success(
        TUnit source,
        TUnit target,
        ExactAffineTransform transform,
        IReadOnlyList<ConversionStep<TUnit>> steps) =>
        new(
            ConversionResolutionStatus.Success,
            new ConversionPlan<TUnit>(GraphIdentity, DefinitionSetIdentity, source, target, transform, steps),
            null);

    private IEnumerable<ResolvedEdge> EdgesFrom(
        TUnit unit,
        ConversionOptions options,
        IConversionContextProvider<TUnit>? contextProvider)
    {
        foreach (var descriptor in descriptors)
        {
            if (!descriptor.IsEffective(options.EffectiveAt)
                || !options.Policy.Permits(descriptor.AuthorityIdentity)
                || (descriptor.Exactness == ConversionExactness.Approximate && !options.Policy.AllowApproximate))
            {
                continue;
            }

            if (!unitComparer.Equals(descriptor.Source, unit)
                && (!descriptor.Invertible || !unitComparer.Equals(descriptor.Target, unit)))
            {
                continue;
            }

            if (!TryResolveTransform(descriptor, options.Context, contextProvider, out var transform)) continue;

            var authorityRank = options.Policy.Rank(descriptor.AuthorityIdentity, descriptor.AuthorityRank);
            if (unitComparer.Equals(descriptor.Source, unit))
            {
                yield return new ResolvedEdge(descriptor, descriptor.Target, false, transform, authorityRank);
            }

            if (descriptor.Invertible && unitComparer.Equals(descriptor.Target, unit) && !transform.Scale.IsZero)
            {
                yield return new ResolvedEdge(descriptor, descriptor.Source, true, transform.Invert(), authorityRank);
            }
        }
    }

    private static bool TryResolveTransform(
        ConversionDescriptor<TUnit> descriptor,
        ConversionContext context,
        IConversionContextProvider<TUnit>? contextProvider,
        out ExactAffineTransform transform)
    {
        if (descriptor.RequiredContextKeys.Any(key => !context.Values.ContainsKey(key)))
        {
            transform = default;
            return false;
        }

        if (descriptor.Transform.HasValue)
        {
            transform = descriptor.Transform.Value;
            return true;
        }

        if (contextProvider is null)
        {
            transform = default;
            return false;
        }

        var status = contextProvider.TryResolveTransform(descriptor, context, out transform);
        return status == ContextTransformStatus.Success;
    }

    private bool HasContextDependentPath(
        TUnit source,
        TUnit target,
        ConversionOptions options,
        IConversionContextProvider<TUnit>? contextProvider,
        ISet<string> relevantMissingContext)
    {
        var frontier = new Queue<ReachabilityState>();
        var visited = new List<ReachabilityState>();
        var initial = new ReachabilityState(source, false, Array.Empty<string>());
        frontier.Enqueue(initial);
        visited.Add(initial);

        while (frontier.Count > 0)
        {
            var current = frontier.Dequeue();
            foreach (var descriptor in descriptors)
            {
                if (!descriptor.IsEffective(options.EffectiveAt)
                    || !options.Policy.Permits(descriptor.AuthorityIdentity)
                    || (descriptor.Exactness == ConversionExactness.Approximate && !options.Policy.AllowApproximate))
                {
                    continue;
                }

                var forward = unitComparer.Equals(descriptor.Source, current.Unit);
                var reverse = descriptor.Invertible && unitComparer.Equals(descriptor.Target, current.Unit);
                if (!forward && !reverse) continue;

                var availability = GetTopologyAvailability(descriptor, options.Context, contextProvider, out var transform, out var missingKeys);
                if (availability == TopologyAvailability.Inapplicable) continue;
                if (reverse && availability == TopologyAvailability.Available && transform.Scale.IsZero) continue;

                var nextUnit = forward ? descriptor.Target : descriptor.Source;
                var usesMissingContext = current.UsesMissingContext || availability == TopologyAvailability.MissingContext;
                var accumulatedMissing = usesMissingContext
                    ? current.MissingContext.Concat(missingKeys).Distinct(StringComparer.Ordinal).ToArray()
                    : Array.Empty<string>();
                if (unitComparer.Equals(nextUnit, target) && usesMissingContext)
                {
                    foreach (var item in accumulatedMissing) relevantMissingContext.Add(item);
                    return true;
                }

                if (!descriptor.Composable) continue;
                if (visited.Any(item => item.UsesMissingContext == usesMissingContext && unitComparer.Equals(item.Unit, nextUnit))) continue;

                var next = new ReachabilityState(nextUnit, usesMissingContext, accumulatedMissing);
                visited.Add(next);
                frontier.Enqueue(next);
            }
        }

        return false;
    }

    private static TopologyAvailability GetTopologyAvailability(
        ConversionDescriptor<TUnit> descriptor,
        ConversionContext context,
        IConversionContextProvider<TUnit>? contextProvider,
        out ExactAffineTransform transform,
        out IReadOnlyList<string> missingContext)
    {
        var missingKeys = descriptor.RequiredContextKeys.Where(key => !context.Values.ContainsKey(key)).ToArray();
        if (missingKeys.Length > 0)
        {
            transform = default;
            missingContext = missingKeys;
            return TopologyAvailability.MissingContext;
        }

        if (descriptor.Transform.HasValue)
        {
            transform = descriptor.Transform.Value;
            missingContext = Array.Empty<string>();
            return TopologyAvailability.Available;
        }

        if (contextProvider is null)
        {
            transform = default;
            missingContext = new[] { "context-provider:" + descriptor.Identity };
            return TopologyAvailability.MissingContext;
        }

        var status = contextProvider.TryResolveTransform(descriptor, context, out transform);
        missingContext = status == ContextTransformStatus.MissingContext
            ? new[] { "context-provider:" + descriptor.Identity }
            : Array.Empty<string>();
        return status switch
        {
            ContextTransformStatus.Success => TopologyAvailability.Available,
            ContextTransformStatus.MissingContext => TopologyAvailability.MissingContext,
            _ => TopologyAvailability.Inapplicable,
        };
    }

    private sealed class PathState
    {
        public PathState(
            TUnit unit,
            ExactAffineTransform transform,
            IReadOnlyList<ConversionStep<TUnit>> steps,
            PathCost cost,
            string stablePath)
        {
            Unit = unit;
            Transform = transform;
            Steps = steps;
            Cost = cost;
            StablePath = stablePath;
            Precision = ConversionPrecisionDisposition.Compile(steps);
            HasAffineOffsetHistory = steps.Any(static step => !step.Transform.Offset.IsZero);
            PrecisionBoundaryTrace = BuildPrecisionBoundaryTrace(steps);
        }

        public TUnit Unit { get; }

        public ExactAffineTransform Transform { get; }

        public IReadOnlyList<ConversionStep<TUnit>> Steps { get; }

        public PathCost Cost { get; }

        public string StablePath { get; }

        public ConversionPrecisionDisposition Precision { get; }

        public bool HasAffineOffsetHistory { get; }

        public string PrecisionBoundaryTrace { get; }

    }

    // The normalization loop stays together so its semantic-equivalence rules remain auditable.
#pragma warning disable MA0051
    private static string BuildPrecisionBoundaryTrace(IReadOnlyList<ConversionStep<TUnit>> steps)
    {
        if (steps.Count == 0) return string.Empty;

        var suffixScales = new ExactRational[steps.Count + 1];
        suffixScales[steps.Count] = ExactRational.One;
        for (var index = steps.Count - 1; index >= 0; index--)
        {
            suffixScales[index] = suffixScales[index + 1] * steps[index].Transform.Scale.Abs();
        }

        var prefix = ExactAffineTransform.Identity;
        var unresolvedRounding = false;
        var significantBoundaries = new Dictionary<(ExactRational Scale, ExactRational Offset), ExactRational>();
        for (var index = 0; index < steps.Count; index++)
        {
            var step = steps[index];
            prefix = prefix.Then(step.Transform);
            if (step.Transform.Scale.IsZero) unresolvedRounding = false;
            if (step.Exactness != ConversionExactness.Approximate) continue;

            var precision = step.Precision;
            if (precision.RoundingRequirement == ConversionRoundingRequirement.AtEvaluationBoundary
                && !precision.SignificantDigits.HasValue
                && !precision.DecimalResolution.HasValue)
            {
                unresolvedRounding = true;
            }

            if (!precision.SignificantDigits.HasValue || suffixScales[index + 1].IsZero) continue;
            var normalizedPrefix = NormalizeAbsoluteTransform(prefix);
            var coefficient = suffixScales[index + 1]
                * ExactRational.PowerOfTen(checked(1 - precision.SignificantDigits.Value));
            if (normalizedPrefix.Scale.IsZero)
            {
                if (normalizedPrefix.Offset.IsZero) continue;
                var offsetExponent = DecimalExponent(normalizedPrefix.Offset);
                coefficient *= ExactRational.PowerOfTen(offsetExponent);
                normalizedPrefix = new ExactAffineTransform(ExactRational.Zero, ExactRational.One);
            }
            else
            {
                var scaleExponent = DecimalExponent(normalizedPrefix.Scale);
                var scalePower = ExactRational.PowerOfTen(scaleExponent);
                normalizedPrefix = new ExactAffineTransform(
                    normalizedPrefix.Scale / scalePower,
                    normalizedPrefix.Offset / scalePower);
                coefficient *= scalePower;
            }

            var key = (normalizedPrefix.Scale, normalizedPrefix.Offset);
            if (!significantBoundaries.TryGetValue(key, out var existingCoefficient)
                || coefficient.CompareTo(existingCoefficient) > 0)
            {
                significantBoundaries[key] = coefficient;
            }
        }

        var trace = new System.Text.StringBuilder();
        foreach (var boundary in significantBoundaries
            .OrderBy(static item => item.Key.Scale)
            .ThenBy(static item => item.Key.Offset))
        {
            trace.Append('[')
                .Append(boundary.Key.Scale).Append('|')
                .Append(boundary.Key.Offset).Append('|')
                .Append(boundary.Value)
                .Append(']');
        }

        if (unresolvedRounding) trace.Append("[unresolved-rounding]");

        return trace.ToString();
    }
#pragma warning restore MA0051

    private static ExactAffineTransform NormalizeAbsoluteTransform(ExactAffineTransform transform)
    {
        var negate = transform.Scale.Numerator.Sign < 0
            || (transform.Scale.IsZero && transform.Offset.Numerator.Sign < 0);
        return negate
            ? new ExactAffineTransform(-transform.Scale, -transform.Offset)
            : transform;
    }

    private static int DecimalExponent(ExactRational value)
    {
        var absolute = value.Abs();
        var exponent = 0;
        if (absolute.CompareTo(ExactRational.One) >= 0)
        {
            while (absolute.CompareTo(ExactRational.PowerOfTen(exponent + 1)) >= 0) exponent++;
        }
        else
        {
            while (absolute.CompareTo(ExactRational.PowerOfTen(exponent)) < 0) exponent--;
        }

        return exponent;
    }

    private sealed class ReachabilityState
    {
        public ReachabilityState(TUnit unit, bool usesMissingContext, IReadOnlyList<string> missingContext)
        {
            Unit = unit;
            UsesMissingContext = usesMissingContext;
            MissingContext = missingContext;
        }

        public TUnit Unit { get; }

        public bool UsesMissingContext { get; }

        public IReadOnlyList<string> MissingContext { get; }
    }

    private enum TopologyAvailability
    {
        Available,
        MissingContext,
        Inapplicable,
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Auto)]
    private readonly struct ResolvedEdge
    {
        public ResolvedEdge(
            ConversionDescriptor<TUnit> descriptor,
            TUnit target,
            bool reversed,
            ExactAffineTransform transform,
            int authorityRank)
        {
            Descriptor = descriptor;
            Target = target;
            Reversed = reversed;
            Transform = transform;
            AuthorityRank = authorityRank;
        }

        public ConversionDescriptor<TUnit> Descriptor { get; }

        public TUnit Target { get; }

        public bool Reversed { get; }

        public ExactAffineTransform Transform { get; }

        public int AuthorityRank { get; }
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Auto)]
    private readonly struct PathCost
    {
        public PathCost(bool approximate, int maximumAuthorityRank, long authorityRankTotal, int steps)
        {
            Approximate = approximate;
            MaximumAuthorityRank = maximumAuthorityRank;
            AuthorityRankTotal = authorityRankTotal;
            Steps = steps;
        }

        public static PathCost Empty { get; } = new(false, 0, 0, 0);

        public bool Approximate { get; }

        public int MaximumAuthorityRank { get; }

        public long AuthorityRankTotal { get; }

        public int Steps { get; }

        public PathCost Add(ResolvedEdge edge) =>
            new(
                Approximate || edge.Descriptor.Exactness == ConversionExactness.Approximate,
                Math.Max(MaximumAuthorityRank, edge.AuthorityRank),
                checked(AuthorityRankTotal + edge.AuthorityRank),
                checked(Steps + 1));

        public int Compare(PathCost other)
        {
            var comparison = Approximate.CompareTo(other.Approximate);
            if (comparison != 0) return comparison;
            comparison = MaximumAuthorityRank.CompareTo(other.MaximumAuthorityRank);
            if (comparison != 0) return comparison;
            comparison = AuthorityRankTotal.CompareTo(other.AuthorityRankTotal);
            if (comparison != 0) return comparison;
            return Steps.CompareTo(other.Steps);
        }

        public bool IsEquivalentTo(PathCost other) =>
            Approximate == other.Approximate
            && MaximumAuthorityRank == other.MaximumAuthorityRank
            && AuthorityRankTotal == other.AuthorityRankTotal
            && Steps == other.Steps;

        public bool SafelyDominates(PathCost other)
        {
            var componentwiseNoWorse = (!Approximate || other.Approximate)
                && MaximumAuthorityRank <= other.MaximumAuthorityRank
                && AuthorityRankTotal <= other.AuthorityRankTotal
                && Steps <= other.Steps;

            // OR and max advantages can disappear after a common suffix. A strict
            // additive advantage cannot, so only it is safe for label elimination.
            return componentwiseNoWorse
                && (AuthorityRankTotal < other.AuthorityRankTotal || Steps < other.Steps);
        }
    }
}
