namespace Incursa.Generators.Engine.Conversions;

// This typed diagnostic intentionally does not implement legacy formatter serialization.
#pragma warning disable RCS1194
public sealed class ConversionAmbiguousPathException : ConversionException
{
    public ConversionAmbiguousPathException() => ConflictingPaths = Array.Empty<string>();
    public ConversionAmbiguousPathException(string message) : base(message) => ConflictingPaths = Array.Empty<string>();
    public ConversionAmbiguousPathException(string message, Exception innerException) : base(message, innerException) => ConflictingPaths = Array.Empty<string>();

    internal ConversionAmbiguousPathException(string graphIdentity, object source, object target, string policyIdentity, IReadOnlyList<string> conflictingPaths)
        : base($"Conflicting equally preferred conversion paths exist in graph '{graphIdentity}' from '{source}' to '{target}' under policy '{policyIdentity}'.", graphIdentity, source, target, policyIdentity)
    {
        ConflictingPaths = conflictingPaths;
    }

    public IReadOnlyList<string> ConflictingPaths { get; }
}
#pragma warning restore RCS1194
