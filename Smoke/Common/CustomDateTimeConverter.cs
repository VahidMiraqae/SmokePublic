using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Smoke.Common;

public class CustomDateTimeConverter : JsonConverter<DateTime>
{
    private const string Format = "yyyy-MM-ddTHH:mm:ss.fffzzz";

    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        string dateString = reader.GetString() ?? throw new JsonException("Expected a date string.");

        // Jira may return offsets such as ".000:+0430" or ".000+0430".
        // Normalize the timezone portion so it matches the expected ".fffzzz" format.
        int signIndex = dateString.LastIndexOf('+');
        if (signIndex < 0)
        {
            signIndex = dateString.LastIndexOf('-');
        }

        if (signIndex >= dateString.Length - 6)
        {
            // Remove an occasional colon inserted just before the offset sign
            // (for example ".000:+0430" -> ".000+0430").
            if (signIndex > 0 && dateString[signIndex - 1] == ':')
            {
                dateString = dateString.Remove(signIndex - 1, 1);
                signIndex--;
            }

            // Insert a colon between offset hours and minutes when it is missing
            // (for example "+0430" -> "+04:30").
            if (dateString.IndexOf(':', signIndex + 1) < 0 &&
                dateString.Length - signIndex == 5)
            {
                dateString = dateString.Insert(dateString.Length - 2, ":");
            }
        }

        return DateTime.ParseExact(dateString, Format, CultureInfo.InvariantCulture);
    }

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.ToString(Format, CultureInfo.InvariantCulture));
    }
}