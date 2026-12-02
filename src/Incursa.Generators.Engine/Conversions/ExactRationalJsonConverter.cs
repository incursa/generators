namespace Incursa.Generators.Engine.Conversions;

using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>
/// Preserves arbitrary-precision rational components as canonical base-10 strings.
/// </summary>
public sealed class ExactRationalJsonConverter : JsonConverter<ExactRational>
{
    public override ExactRational Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject) throw new JsonException("An exact rational must be a JSON object.");
        string? numerator = null;
        string? denominator = null;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            if (reader.TokenType != JsonTokenType.PropertyName) throw new JsonException("An exact rational contains an invalid JSON token.");
            var propertyName = reader.GetString();
            if (!reader.Read() || reader.TokenType != JsonTokenType.String) throw new JsonException("Exact rational components must be base-10 strings.");
            switch (propertyName)
            {
                case "numerator":
                    numerator = reader.GetString();
                    break;
                case "denominator":
                    denominator = reader.GetString();
                    break;
                default:
                    throw new JsonException($"Unknown exact rational property '{propertyName}'.");
            }
        }

        if (numerator is null || denominator is null) throw new JsonException("An exact rational requires numerator and denominator strings.");
        if (!BigInteger.TryParse(numerator, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var parsedNumerator)
            || !BigInteger.TryParse(denominator, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var parsedDenominator))
        {
            throw new JsonException("Exact rational components must be canonical base-10 integers.");
        }

        if (!string.Equals(numerator, parsedNumerator.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            || !string.Equals(denominator, parsedDenominator.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            || parsedDenominator.Sign <= 0)
        {
            throw new JsonException("Exact rational components must use canonical signs, digits, and a positive denominator.");
        }

        return new ExactRational(parsedNumerator, parsedDenominator);
    }

    public override void Write(Utf8JsonWriter writer, ExactRational value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteString("numerator", value.Numerator.ToString(CultureInfo.InvariantCulture));
        writer.WriteString("denominator", value.Denominator.ToString(CultureInfo.InvariantCulture));
        writer.WriteEndObject();
    }
}
