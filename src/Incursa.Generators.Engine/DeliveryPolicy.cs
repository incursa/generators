namespace Incursa.Generators.Engine;

[Flags]
public enum DeliveryMode
{
    None = 0,
    Roslyn = 1,
    Materialized = 2,
}

public static class DeliveryPolicy
{
    public static void Validate(DeliveryMode mode)
    {
        if (mode == DeliveryMode.None) throw new InvalidOperationException("A delivery mode must be selected.");
        if ((mode & DeliveryMode.Roslyn) == DeliveryMode.Roslyn && (mode & DeliveryMode.Materialized) == DeliveryMode.Materialized)
        {
            throw new InvalidOperationException("Roslyn and materialized delivery cannot both compile the same generation selection.");
        }
    }
}
