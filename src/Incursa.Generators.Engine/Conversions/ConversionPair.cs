namespace Incursa.Generators.Engine.Conversions;

[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Auto)]
public readonly struct ConversionPair<TUnit>
    where TUnit : notnull
{
    public ConversionPair(TUnit source, TUnit target)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        if (target is null) throw new ArgumentNullException(nameof(target));
        Source = source;
        Target = target;
    }

    public TUnit Source { get; }
    public TUnit Target { get; }
}
