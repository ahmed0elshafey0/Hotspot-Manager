using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HotspotManager.Services;

// Preserve the existing numeric API for normal reports. JSON.parse would round larger
// Int64 counters and ids before the browser could display, filter or export them.
internal sealed class ReportNumbers : JsonConverter<long>
{
    internal static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new ReportNumbers() }
    };

    public override long Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        => reader.TokenType == JsonTokenType.String
            ? long.Parse(reader.GetString()!, CultureInfo.InvariantCulture)
            : reader.GetInt64();

    public override void Write(Utf8JsonWriter writer, long value, JsonSerializerOptions options)
    {
        const long safe = 9007199254740991L;
        if (value < -safe || value > safe)
            writer.WriteStringValue(value.ToString(CultureInfo.InvariantCulture));
        else writer.WriteNumberValue(value);
    }
}
