using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MarketingAgent.Core;

// RFC 8785 canonicalization of the campaign wire profile: valid Unicode and safe integers.
public static class ApprovalDigest
{
    private static readonly UTF8Encoding Utf8 = new(false, true);

    public static string Compute(JsonElement payload)
    {
        var canonical = new StringBuilder();
        Write(canonical, payload);
        return Convert.ToHexStringLower(SHA256.HashData(Utf8.GetBytes(canonical.ToString())));
    }

    private static void Write(StringBuilder output, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                output.Append('{');
                string? prior = null;
                foreach (var field in value.EnumerateObject().OrderBy(field => field.Name, StringComparer.Ordinal))
                {
                    if (prior == field.Name)
                        throw new ArgumentException("Duplicate approval field.");
                    if (prior is not null)
                        output.Append(',');
                    WriteString(output, field.Name);
                    output.Append(':');
                    Write(output, field.Value);
                    prior = field.Name;
                }
                output.Append('}');
                break;
            case JsonValueKind.Array:
                output.Append('[');
                bool first = true;
                foreach (var element in value.EnumerateArray())
                {
                    if (!first)
                        output.Append(',');
                    Write(output, element);
                    first = false;
                }
                output.Append(']');
                break;
            case JsonValueKind.String:
                WriteString(output, value.GetString()!);
                break;
            case JsonValueKind.Number:
                if (!value.TryGetInt64(out long number) ||
                    number is < -Profitability.MaximumWireMinor or > Profitability.MaximumWireMinor)
                    throw new ArgumentException("Approval values must be safe integers in ordinary JSON integer notation.");
                output.Append(number.ToString(CultureInfo.InvariantCulture));
                break;
            case JsonValueKind.True:
                output.Append("true");
                break;
            case JsonValueKind.False:
                output.Append("false");
                break;
            case JsonValueKind.Null:
                output.Append("null");
                break;
            default:
                throw new ArgumentException("Unsupported approval value.");
        }
    }

    private static void WriteString(StringBuilder output, string value)
    {
        output.Append('"');
        foreach (char character in value)
        {
            switch (character)
            {
                case '"': output.Append("\\\""); break;
                case '\\': output.Append("\\\\"); break;
                case '\b': output.Append("\\b"); break;
                case '\t': output.Append("\\t"); break;
                case '\n': output.Append("\\n"); break;
                case '\f': output.Append("\\f"); break;
                case '\r': output.Append("\\r"); break;
                default:
                    if (character < ' ')
                        output.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                    else
                        output.Append(character);
                    break;
            }
        }
        output.Append('"');
    }
}
