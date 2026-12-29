using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PrintApp.Models;

// Hệ thống cũ của khách hàng gửi StartDate/EndDate KHÔNG đệm 0 tháng/ngày/giờ (VD
// "2026-3-24 00:00:00") — System.Text.Json mặc định không parse được format này (không phải
// ISO-8601 chuẩn), khiến field bị null âm thầm. Converter này parse rộng rãi: thử vài format
// tường minh trước, không được thì fallback DateTime.Parse (invariant) để chấp nhận cả biến thể
// có đệm 0 hoặc dùng dấu "/".
public class FlexibleDateTimeConverter : JsonConverter<DateTime?>
{
    private static readonly string[] Formats =
    {
        "yyyy-M-d H:mm:ss", "yyyy-MM-dd HH:mm:ss",
        "yyyy/M/d H:mm:ss", "yyyy/MM/dd HH:mm:ss",
        "yyyy-M-d", "yyyy-MM-dd", "yyyy/M/d", "yyyy/MM/dd"
    };

    public override DateTime? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null) return null;
        string? s = reader.GetString();
        if (string.IsNullOrWhiteSpace(s)) return null;

        if (DateTime.TryParseExact(s, Formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var exact))
            return exact;
        if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var loose))
            return loose;

        return null;
    }

    public override void Write(Utf8JsonWriter writer, DateTime? value, JsonSerializerOptions options)
    {
        if (value.HasValue)
            writer.WriteStringValue(value.Value.ToString("yyyy-MM-ddTHH:mm:ss"));
        else
            writer.WriteNullValue();
    }
}
