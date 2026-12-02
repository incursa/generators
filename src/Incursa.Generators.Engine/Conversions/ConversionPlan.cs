namespace Incursa.Generators.Engine.Conversions;

public sealed class ConversionPlan<TUnit>
    where TUnit : notnull
{
    internal ConversionPlan(string graphIdentity, string definitionSetIdentity, TUnit source, TUnit target, ExactAffineTransform transform, IReadOnlyList<ConversionStep<TUnit>> steps)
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
    public IReadOnlyList<string> SourceDescriptorIdentities => Steps.Select(static step => step.DescriptorIdentity).ToArray();
}
