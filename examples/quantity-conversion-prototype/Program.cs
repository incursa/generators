namespace QuantityConversionPrototype;

public static class Program
{
    public static void Main()
    {
        var source = Mass.From(16m, MassUnit.Ounce);

        MassConversions.Precompute(MassConversions.Profiles.UnitedStates);
        var cachedAfterFirstPrecompute = MassConversions.CachedPlanCount;
        MassConversions.Precompute(MassConversions.Profiles.UnitedStates);

        var kilograms = source.To(MassUnit.Kilogram);
        var ouncesAgain = kilograms.To(MassUnit.Ounce);
        var directValue = MassConversions.Convert(
            180m,
            MassUnit.Pound,
            MassUnit.Kilogram);
        var plan = MassConversions.ResolvePlan(MassUnit.Ounce, MassUnit.Kilogram);

        Console.WriteLine($"{source.Amount} oz = {kilograms.Amount} kg");
        Console.WriteLine($"{kilograms.Amount} kg = {ouncesAgain.Amount} oz");
        Console.WriteLine($"180 lb = {directValue} kg");
        Console.WriteLine(
            $"Ounce to kilogram uses {plan.Steps.Count} source descriptors " +
            $"and is derived: {plan.IsDerived}.");
        Console.WriteLine($"Precomputed plans: {MassConversions.CachedPlanCount}.");

        if (kilograms.Amount != 0.45359237m
            || ouncesAgain.Amount != 16m
            || directValue != 81.64662660m
            || plan.Steps.Count != 2
            || !plan.Exact
            || !plan.IsDerived
            || MassConversions.CachedPlanCount != cachedAfterFirstPrecompute)
        {
            throw new InvalidOperationException("Quantity conversion prototype produced an unexpected result.");
        }
    }
}
