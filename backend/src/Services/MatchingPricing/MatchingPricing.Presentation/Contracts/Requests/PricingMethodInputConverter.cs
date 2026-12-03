using System.Text.Json;
using System.Text.Json.Serialization;
using MatchingPricing.Domain.Enumerators;

namespace MatchingPricing.Presentation.Contracts.Requests;

public sealed class PricingMethodInputConverter : JsonConverter<string>
{
    public override string Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        // Older clients could send a numeric enum or a case-insensitive built-in name.
        if (reader.TokenType == JsonTokenType.String)
        {
            var code = reader.GetString()!;
            return Enum.TryParse<PricingMethod>(code, true, out var legacy) && Enum.IsDefined(legacy)
                ? legacy.ToString()
                : code;
        }

        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var number)
            && Enum.IsDefined((PricingMethod)number))
        {
            return ((PricingMethod)number).ToString();
        }

        throw new JsonException("Invalid pricing method.");
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value);
}
