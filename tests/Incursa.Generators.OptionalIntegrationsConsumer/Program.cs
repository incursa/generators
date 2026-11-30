namespace Incursa.Generators.OptionalIntegrationsConsumer;

internal static class Program
{
    private static void Main()
    {
        var customer = CustomerDto.Create("Ada");
        customer.Validate();
        if (!string.Equals(customer.Name, "Ada", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("FluentValidation integration consumer failed.");
        }

        var converter = IntegrationCodeValueConverter.Instance;
        if (converter is null)
        {
            throw new InvalidOperationException("Entity Framework Core integration consumer failed.");
        }

        Console.WriteLine("Optional runtime integration consumer passed.");
    }
}
