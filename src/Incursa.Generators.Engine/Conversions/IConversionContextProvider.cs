namespace Incursa.Generators.Engine.Conversions;

public interface IConversionContextProvider<TUnit>
    where TUnit : notnull
{
    string? StableIdentity { get; }
    ContextTransformStatus TryResolveTransform(ConversionDescriptor<TUnit> descriptor, ConversionContext context, out ExactAffineTransform transform);
}
