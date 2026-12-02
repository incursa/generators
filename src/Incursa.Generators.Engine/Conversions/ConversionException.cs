namespace Incursa.Generators.Engine.Conversions;

public abstract class ConversionException : InvalidOperationException
{
    protected ConversionException() : this("Conversion failed.", string.Empty, string.Empty, string.Empty, string.Empty) { }
    protected ConversionException(string message) : this(message, string.Empty, string.Empty, string.Empty, string.Empty) { }
    protected ConversionException(string message, Exception innerException) : this(message, string.Empty, string.Empty, string.Empty, string.Empty, innerException) { }
    protected ConversionException(string message, string graphIdentity, object sourceUnit, object targetUnit, string policyIdentity, Exception? innerException = null)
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
