namespace Incursa.Generators.Engine;

public sealed class DefinitionBatch : IEquatable<DefinitionBatch>
{
    private readonly DefinitionInput[] inputs;

    public DefinitionBatch(IEnumerable<DefinitionInput> inputs)
    {
        if (inputs is null) throw new ArgumentNullException(nameof(inputs));
        this.inputs = inputs.OrderBy(static item => item.LogicalPath, StringComparer.Ordinal).ToArray();
        for (var index = 1; index < this.inputs.Length; index++)
        {
            if (string.Equals(this.inputs[index - 1].LogicalPath, this.inputs[index].LogicalPath, StringComparison.Ordinal))
            {
                throw new ArgumentException($"Duplicate logical input path '{this.inputs[index].LogicalPath}'.", nameof(inputs));
            }
        }

        ContentHash = Engine.ContentHash.Compute(string.Join("\n", this.inputs.Select(static item => $"{item.LogicalPath}\n{item.ContentHash}")));
    }

    public IReadOnlyList<DefinitionInput> Inputs => inputs;

    public string ContentHash { get; }

    public bool Equals(DefinitionBatch? other) =>
        other is not null && inputs.SequenceEqual(other.inputs);

    public override bool Equals(object? obj) => Equals(obj as DefinitionBatch);

    public override int GetHashCode()
    {
        var hash = 17;
        foreach (var input in inputs) hash = (hash * 31) + input.GetHashCode();
        return hash;
    }
}
