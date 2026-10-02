using System.Text.Json;

namespace VSR.Helpers;

internal static class IocSaveResponse
{
    public static (bool Success, string Message) Parse(string json)
    {
        const string unknown = "Máy chủ chưa xác nhận lưu thành công. Vui lòng tải lại để kiểm tra trước khi lưu lại.";
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("result", out var result)) return (false, unknown);
            using var body = JsonDocument.Parse(result.ValueKind == JsonValueKind.String
                ? result.GetString() ?? "null" : result.GetRawText());
            if (body.RootElement.ValueKind != JsonValueKind.Object ||
                !body.RootElement.TryGetProperty("MSG_CODE", out var code)) return (false, unknown);
            var valid = code.ValueKind == JsonValueKind.String ? code.GetString() == "1"
                : code.ValueKind == JsonValueKind.Number && code.TryGetDecimal(out var number) && number == 1;
            var message = body.RootElement.TryGetProperty("MSG_TEXT", out var text) && text.ValueKind == JsonValueKind.String
                ? text.GetString() : null;
            return valid ? (true, $"Lưu thành công: {message ?? "Máy chủ đã xác nhận"}")
                : (false, $"Hệ thống từ chối lưu (Mã {code}): {message ?? "Không có nội dung chi tiết"}");
        }
        catch (JsonException) { return (false, unknown); }
    }
}
