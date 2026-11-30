using System.Text.Json;
using Microsoft.AspNetCore.TestHost;

namespace Incursa.Generators.UnionInterop.AspNetOpenApi;

internal static class Program
{
    private static async Task Main()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddOpenApi();

        var app = builder.Build();
        try
        {
            app.MapOpenApi();
            app.MapGet("/result", static () => (OpenApiResult)OpenApiCode.Alpha)
                .Produces<OpenApiResult>();

            await app.StartAsync().ConfigureAwait(false);
            using var client = app.GetTestClient();

            var response = await client.GetStringAsync("/result").ConfigureAwait(false);
            Ensure(string.Equals(response, "\"ALPHA\"", StringComparison.Ordinal), "ASP.NET did not serialize the generated union case canonically.");

            var openApi = await client.GetStringAsync("/openapi/v1.json").ConfigureAwait(false);
            using var document = JsonDocument.Parse(openApi);
            Ensure(ContainsTwoCaseAnyOf(document.RootElement), "OpenAPI did not describe the native union as a two-case anyOf schema.");
        }
        finally
        {
            await app.DisposeAsync().ConfigureAwait(false);
        }
    }

    private static bool ContainsTwoCaseAnyOf(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (string.Equals(property.Name, "anyOf", StringComparison.Ordinal)
                    && property.Value.ValueKind == JsonValueKind.Array
                    && property.Value.GetArrayLength() == 2)
                {
                    return true;
                }

                if (ContainsTwoCaseAnyOf(property.Value))
                {
                    return true;
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                if (ContainsTwoCaseAnyOf(item))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static void Ensure(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
