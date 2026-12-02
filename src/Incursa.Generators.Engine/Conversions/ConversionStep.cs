namespace Incursa.Generators.Engine.Conversions;

public sealed class ConversionStep<TUnit>
    where TUnit : notnull
{
    internal ConversionStep(ConversionDescriptor<TUnit> descriptor, TUnit source, TUnit target, bool reversed, ExactAffineTransform transform, int effectiveAuthorityRank)
    {
        DescriptorIdentity = descriptor.Identity;
        Source = source;
        Target = target;
        Reversed = reversed;
        Transform = transform;
        Exactness = descriptor.Exactness;
        Precision = descriptor.Precision;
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
    public ConversionPrecision Precision { get; }
    public string AuthorityIdentity { get; }
    public int AuthorityRank { get; }
    public string SourceReference { get; }
}
