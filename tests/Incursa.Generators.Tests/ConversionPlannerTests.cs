namespace Incursa.Generators.Tests;

using System.Numerics;
using Incursa.Generators.Engine.Conversions;

public sealed class ConversionPlannerTests
{
    [Fact]
    public void Disconnected_graph_returns_typed_no_path_result_and_exception()
    {
        var environment = Environment(Descriptor("a-b", Unit.A, Unit.B, 2));

        var resolution = environment.TryResolve(Unit.A, Unit.C);

        resolution.Status.ShouldBe(ConversionResolutionStatus.NoPath);
        resolution.Diagnostic.ShouldNotBeNull().GraphIdentity.ShouldBe("test-graph");
        var exception = Should.Throw<ConversionPathNotFoundException>(() => environment.Convert(1m, Unit.A, Unit.C));
        exception.SourceUnit.ShouldBe(Unit.A);
        exception.TargetUnit.ShouldBe(Unit.C);
        exception.Message.ShouldNotContain("invalid", Case.Insensitive);
    }

    [Fact]
    public void Reverse_traversal_requires_invertibility()
    {
        var invertible = Environment(Descriptor("a-b", Unit.A, Unit.B, 2));
        var oneWay = Environment(Descriptor("a-b", Unit.A, Unit.B, 2, invertible: false));

        invertible.Convert(10m, Unit.B, Unit.A).ShouldBe(5m);
        invertible.Resolve(Unit.B, Unit.A).Steps.Single().Reversed.ShouldBeTrue();
        oneWay.TryResolve(Unit.B, Unit.A).Status.ShouldBe(ConversionResolutionStatus.NoPath);
    }

    [Fact]
    public void Multi_edge_traversal_requires_every_edge_to_be_composable()
    {
        var environment = Environment(
            Descriptor("a-b", Unit.A, Unit.B, 2, composable: false),
            Descriptor("b-c", Unit.B, Unit.C, 3));

        environment.Convert(4m, Unit.A, Unit.B).ShouldBe(8m);
        environment.TryResolve(Unit.A, Unit.C).Status.ShouldBe(ConversionResolutionStatus.NoPath);
    }

    [Fact]
    public void Exact_path_is_preferred_over_shorter_approximate_path()
    {
        var environment = Environment(
            Descriptor("approx-direct", Unit.A, Unit.C, 7, exactness: ConversionExactness.Approximate),
            Descriptor("exact-a-b", Unit.A, Unit.B, 2),
            Descriptor("exact-b-c", Unit.B, Unit.C, 3));
        var options = new ConversionOptions(new ConversionPolicy(allowApproximate: true));

        var plan = environment.Resolve(Unit.A, Unit.C, options);

        plan.IsExact.ShouldBeTrue();
        plan.SourceDescriptorIdentities.ShouldBe(["exact-a-b", "exact-b-c"]);
        environment.Convert(1m, Unit.A, Unit.C, options).ShouldBe(6m);
    }

    [Fact]
    public void Authority_preference_precedes_hop_count()
    {
        var environment = Environment(
            Descriptor("lower-authority-direct", Unit.A, Unit.C, 9, authorityRank: 5),
            Descriptor("preferred-a-b", Unit.A, Unit.B, 2),
            Descriptor("preferred-b-c", Unit.B, Unit.C, 3));

        environment.Resolve(Unit.A, Unit.C).SourceDescriptorIdentities.ShouldBe(["preferred-a-b", "preferred-b-c"]);
    }

    [Fact]
    public void Hop_count_breaks_ties_after_exactness_and_authority()
    {
        var environment = Environment(
            Descriptor("direct", Unit.A, Unit.C, 6),
            Descriptor("a-b", Unit.A, Unit.B, 2),
            Descriptor("b-c", Unit.B, Unit.C, 3));

        environment.Resolve(Unit.A, Unit.C).SourceDescriptorIdentities.ShouldBe(["direct"]);
    }

    [Fact]
    public void Conflicting_equally_ranked_paths_are_ambiguous()
    {
        var environment = Environment(
            Descriptor("a-b", Unit.A, Unit.B, 2),
            Descriptor("b-d", Unit.B, Unit.D, 2),
            Descriptor("a-c", Unit.A, Unit.C, 2),
            Descriptor("c-d", Unit.C, Unit.D, 3));

        var resolution = environment.TryResolve(Unit.A, Unit.D);

        resolution.Status.ShouldBe(ConversionResolutionStatus.AmbiguousPath);
        resolution.Diagnostic.ShouldNotBeNull().ConflictingPaths.Count.ShouldBe(2);
        Should.Throw<ConversionAmbiguousPathException>(() => environment.Resolve(Unit.A, Unit.D));
    }

    [Fact]
    public void Equivalent_tied_paths_use_descriptor_identity_deterministically()
    {
        var descriptors = new[]
        {
            Descriptor("z-a-b", Unit.A, Unit.B, 2),
            Descriptor("z-b-d", Unit.B, Unit.D, 2),
            Descriptor("a-a-c", Unit.A, Unit.C, 2),
            Descriptor("a-c-d", Unit.C, Unit.D, 2),
        };

        var forward = Environment(descriptors).Resolve(Unit.A, Unit.D);
        var reverse = Environment(descriptors.Reverse().ToArray()).Resolve(Unit.A, Unit.D);

        forward.SourceDescriptorIdentities.ShouldBe(["a-a-c", "a-c-d"]);
        reverse.SourceDescriptorIdentities.ShouldBe(forward.SourceDescriptorIdentities);
    }

    [Fact]
    public void Effective_intervals_are_explicit_cache_semantics()
    {
        var from = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var until = new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
        var environment = Environment(Descriptor("dated", Unit.A, Unit.B, 2, effectiveFrom: from, effectiveUntil: until));

        environment.TryResolve(Unit.A, Unit.B).Status.ShouldBe(ConversionResolutionStatus.NoPath);
        environment.Convert(2m, Unit.A, Unit.B, new ConversionOptions(effectiveAt: from.AddDays(1))).ShouldBe(4m);
        environment.TryResolve(Unit.A, Unit.B, new ConversionOptions(effectiveAt: until.AddDays(1))).Status.ShouldBe(ConversionResolutionStatus.NoPath);
    }

    [Fact]
    public void Missing_context_is_distinct_from_no_path()
    {
        var provider = new RateProvider("rates-v1");
        var environment = Environment(provider, ContextDescriptor());
        var options = new ConversionOptions(new ConversionPolicy(allowApproximate: true));

        var resolution = environment.TryResolve(Unit.A, Unit.B, options);

        resolution.Status.ShouldBe(ConversionResolutionStatus.MissingContext);
        resolution.Diagnostic.ShouldNotBeNull().MissingContextKeys.ShouldContain("rate");
        Should.Throw<ConversionContextMissingException>(() => environment.Convert(1m, Unit.A, Unit.B, options));
    }

    [Fact]
    public void Stable_context_identity_partitions_the_shared_cache()
    {
        var provider = new RateProvider("rates-v1");
        var environment = Environment(provider, ContextDescriptor());
        var first = ContextOptions(2m, "rate:2");
        var second = ContextOptions(3m, "rate:3");

        environment.Convert(4m, Unit.A, Unit.B, first).ShouldBe(8m);
        environment.Convert(5m, Unit.A, Unit.B, first).ShouldBe(10m);
        environment.Convert(4m, Unit.A, Unit.B, second).ShouldBe(12m);

        environment.CachedPlanCount.ShouldBe(2);
        environment.PlanCompilationCount.ShouldBe(2);
        provider.CallCount.ShouldBe(2);
    }

    [Fact]
    public void Context_without_stable_identity_bypasses_shared_cache()
    {
        var provider = new RateProvider("rates-v1");
        var environment = Environment(provider, ContextDescriptor());
        var options = ContextOptions(2m, null);

        environment.Convert(4m, Unit.A, Unit.B, options).ShouldBe(8m);
        environment.Convert(4m, Unit.A, Unit.B, options).ShouldBe(8m);

        environment.CachedPlanCount.ShouldBe(0);
        environment.PlanCompilationCount.ShouldBe(2);
        provider.CallCount.ShouldBe(2);
    }

    [Fact]
    public async Task Shared_cache_compiles_one_plan_under_concurrency()
    {
        var environment = Environment(
            Descriptor("a-b", Unit.A, Unit.B, 2),
            Descriptor("b-c", Unit.B, Unit.C, 3));

        var tasks = Enumerable.Range(0, 64)
            .Select(_ => Task.Run(() => environment.Resolve(Unit.A, Unit.C)))
            .ToArray();
        await Task.WhenAll(tasks);

        environment.CachedPlanCount.ShouldBe(1);
        environment.PlanCompilationCount.ShouldBe(1);
        tasks.Select(static task => task.Result).ShouldAllBe(static plan => plan.Transform == new ExactAffineTransform(Rational(6), ExactRational.Zero));
    }

    [Fact]
    public void Precompute_is_idempotent()
    {
        var environment = Environment(
            Descriptor("a-b", Unit.A, Unit.B, 2),
            Descriptor("b-c", Unit.B, Unit.C, 3));
        var profile = new ConversionProfile<Unit>(
            "startup",
            [new ConversionPair<Unit>(Unit.A, Unit.C), new ConversionPair<Unit>(Unit.C, Unit.A)]);

        environment.Precompute(profile);
        environment.Precompute(profile);

        environment.CachedPlanCount.ShouldBe(2);
        environment.PlanCompilationCount.ShouldBe(2);
    }

    [Fact]
    public void Rational_and_affine_composition_remains_exact_until_evaluation()
    {
        var environment = Environment(
            Descriptor("a-b", Unit.A, Unit.B, 2, offset: 3),
            Descriptor("b-c", Unit.B, Unit.C, 4, offset: 5));

        var plan = environment.Resolve(Unit.A, Unit.C);

        plan.Transform.Scale.ShouldBe(Rational(8));
        plan.Transform.Offset.ShouldBe(Rational(17));
        environment.Convert(2m, Unit.A, Unit.C).ShouldBe(33m);
        environment.Convert(33m, Unit.C, Unit.A).ShouldBe(2m);
        plan.SourceDescriptorIdentities.ShouldBe(["a-b", "b-c"]);
    }

    [Fact]
    public void Numeric_evaluation_failure_is_distinct_from_resolution()
    {
        var huge = new ExactRational(BigInteger.Pow(10, 100), BigInteger.One);
        var descriptor = new ConversionDescriptor<Unit>(
            "huge",
            Unit.A,
            Unit.B,
            new ExactAffineTransform(huge, ExactRational.Zero),
            ConversionExactness.Exact,
            "authority",
            "source");
        var environment = Environment(descriptor);

        environment.Resolve(Unit.A, Unit.B).ShouldNotBeNull();
        var evaluation = environment.TryConvert(1m, Unit.A, Unit.B);

        evaluation.Status.ShouldBe(ConversionEvaluationStatus.NumericFailure);
        evaluation.NumericException.ShouldBeOfType<OverflowException>();
        Should.Throw<ConversionNumericEvaluationException>(() => environment.Convert(1m, Unit.A, Unit.B));
    }

    [Fact]
    public void Default_and_custom_environments_have_isolated_caches_and_definition_sets()
    {
        var original = Environment(Descriptor("original", Unit.A, Unit.B, 2));
        var custom = new ConversionEnvironment<Unit>(
            "test-graph",
            "custom-definitions",
            [Descriptor("custom", Unit.A, Unit.B, 3)]);

        original.Convert(2m, Unit.A, Unit.B).ShouldBe(4m);
        custom.Convert(2m, Unit.A, Unit.B).ShouldBe(6m);
        original.CachedPlanCount.ShouldBe(1);
        custom.CachedPlanCount.ShouldBe(1);
        original.Resolve(Unit.A, Unit.B).DefinitionSetIdentity.ShouldBe("test-definitions");
        custom.Resolve(Unit.A, Unit.B).DefinitionSetIdentity.ShouldBe("custom-definitions");
    }

    private static ConversionEnvironment<Unit> Environment(params ConversionDescriptor<Unit>[] descriptors) =>
        new("test-graph", "test-definitions", descriptors);

    private static ConversionEnvironment<Unit> Environment(
        IConversionContextProvider<Unit> provider,
        params ConversionDescriptor<Unit>[] descriptors) =>
        new("test-graph", "test-definitions", descriptors, provider);

    private static ConversionDescriptor<Unit> ContextDescriptor() =>
        new(
            "contextual",
            Unit.A,
            Unit.B,
            null,
            ConversionExactness.Approximate,
            "authority",
            "source",
            requiredContextKeys: ["rate"]);

    private static ConversionOptions ContextOptions(decimal rate, string? cacheIdentity) =>
        new(
            new ConversionPolicy(allowApproximate: true),
            context: new ConversionContext(
                new Dictionary<string, object?>(StringComparer.Ordinal) { ["rate"] = rate },
                cacheIdentity));

    private static ConversionDescriptor<Unit> Descriptor(
        string identity,
        Unit source,
        Unit target,
        int scale,
        int offset = 0,
        ConversionExactness exactness = ConversionExactness.Exact,
        bool invertible = true,
        bool composable = true,
        int authorityRank = 0,
        DateTimeOffset? effectiveFrom = null,
        DateTimeOffset? effectiveUntil = null) =>
        new(
            identity,
            source,
            target,
            new ExactAffineTransform(Rational(scale), Rational(offset)),
            exactness,
            "authority",
            "source:" + identity,
            invertible,
            composable,
            authorityRank,
            effectiveFrom,
            effectiveUntil);

    private static ExactRational Rational(int value) => new(value, BigInteger.One);

    private enum Unit
    {
        A,
        B,
        C,
        D,
    }

    private sealed class RateProvider : IConversionContextProvider<Unit>
    {
        private int callCount;

        public RateProvider(string? stableIdentity)
        {
            StableIdentity = stableIdentity;
        }

        public string? StableIdentity { get; }

        public int CallCount => Volatile.Read(ref callCount);

        public ContextTransformStatus TryResolveTransform(
            ConversionDescriptor<Unit> descriptor,
            ConversionContext context,
            out ExactAffineTransform transform)
        {
            Interlocked.Increment(ref callCount);
            if (!context.TryGetValue("rate", out var value) || value is not decimal rate)
            {
                transform = default;
                return ContextTransformStatus.MissingContext;
            }

            transform = new ExactAffineTransform(
                new ExactRational((BigInteger)(rate * 100m), new BigInteger(100)),
                ExactRational.Zero);
            return ContextTransformStatus.Success;
        }
    }
}
