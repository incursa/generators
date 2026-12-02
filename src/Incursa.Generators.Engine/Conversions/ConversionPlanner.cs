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

        var frontier = new List<PathState>
        {
            new(source, ExactAffineTransform.Identity, Array.Empty<ConversionStep<TUnit>>(), PathCost.Empty, string.Empty, true),
        };
        var bestByUnit = new Dictionary<TUnit, PathCost>(unitComparer)
        {
            [source] = PathCost.Empty,
        };
        var missingContext = new HashSet<string>(StringComparer.Ordinal);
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

            if (bestByUnit.TryGetValue(current.Unit, out var known) && current.Cost.Compare(known) > 0)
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

            foreach (var edge in EdgesFrom(current.Unit, options, contextProvider, missingContext))
            {
                if (current.Steps.Count > 0 && (!current.AllComposable || !edge.Descriptor.Composable))
                {
                    continue;
                }

                var nextCost = current.Cost.Add(edge);
                if (targetCost.HasValue && nextCost.Compare(targetCost.Value) > 0)
                {
                    continue;
                }

                if (bestByUnit.TryGetValue(edge.Target, out known) && nextCost.Compare(known) > 0)
                {
                    continue;
                }

                if (!bestByUnit.TryGetValue(edge.Target, out known) || nextCost.Compare(known) < 0)
                {
                    bestByUnit[edge.Target] = nextCost;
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

                frontier.Add(new PathState(
                    edge.Target,
                    current.Transform.Then(edge.Transform),
                    Array.AsReadOnly(steps),
                    nextCost,
                    AppendPath(current.StablePath, edge.Descriptor.Identity, edge.Reversed),
                    current.AllComposable && edge.Descriptor.Composable));
            }
        }

        if (candidates.Count == 0)
        {
            var status = missingContext.Count > 0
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
                    missingContext));
        }

        candidates.Sort(static (left, right) => string.CompareOrdinal(left.StablePath, right.StablePath));
        var selected = candidates[0];
        var conflicts = candidates
            .Where(candidate => candidate.Transform != selected.Transform)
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
        string.Concat(path, path.Length == 0 ? string.Empty : "|", reversed ? "~" : string.Empty, descriptorIdentity);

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
        IConversionContextProvider<TUnit>? contextProvider,
        ISet<string> missingContext)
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

            if (!TryResolveTransform(descriptor, options.Context, contextProvider, missingContext, out var transform)) continue;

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
        ISet<string> missingContext,
        out ExactAffineTransform transform)
    {
        foreach (var key in descriptor.RequiredContextKeys)
        {
            if (!context.Values.ContainsKey(key))
            {
                missingContext.Add(key);
            }
        }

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
            missingContext.Add("context-provider:" + descriptor.Identity);
            transform = default;
            return false;
        }

        var status = contextProvider.TryResolveTransform(descriptor, context, out transform);
        if (status == ContextTransformStatus.MissingContext)
        {
            missingContext.Add("context-provider:" + descriptor.Identity);
        }

        return status == ContextTransformStatus.Success;
    }

    private sealed class PathState
    {
        public PathState(
            TUnit unit,
            ExactAffineTransform transform,
            IReadOnlyList<ConversionStep<TUnit>> steps,
            PathCost cost,
            string stablePath,
            bool allComposable)
        {
            Unit = unit;
            Transform = transform;
            Steps = steps;
            Cost = cost;
            StablePath = stablePath;
            AllComposable = allComposable;
        }

        public TUnit Unit { get; }

        public ExactAffineTransform Transform { get; }

        public IReadOnlyList<ConversionStep<TUnit>> Steps { get; }

        public PathCost Cost { get; }

        public string StablePath { get; }

        public bool AllComposable { get; }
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
    }
}
