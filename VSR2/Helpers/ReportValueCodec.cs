using VSR.Models;
using System.Text.Json;

namespace VSR.Helpers;

internal static class ReportValueCodec
{
    public static string Read(JsonElement row, string key, ColumnHeaderInfo column)
    {
        if (!row.TryGetProperty(key, out var value)) return string.Empty;
        if (value.ValueKind == JsonValueKind.String)
            return column.IsStringColumn ? value.GetString() ?? "" : value.GetString()?.Trim() ?? "";
        return value.ValueKind == JsonValueKind.Number ? value.GetRawText() : string.Empty;
    }

    public static string ReadFirst(JsonElement row, ColumnHeaderInfo column, params string[] keys)
    {
        foreach (var key in keys)
        {
            var value = Read(row, key, column);
            if (HasValue(column, value)) return value;
        }
        return string.Empty;
    }

    public static string ForSave(ColumnHeaderInfo column, string? value) => column.IsStringColumn
        ? value ?? string.Empty
        : string.IsNullOrWhiteSpace(value) || value == "-" ? string.Empty
        : VietnameseNumberHelper.ToStandardDecimalString(value);

    public static string ForDisplay(ColumnHeaderInfo column, string? value) => column.IsStringColumn
        ? value ?? string.Empty
        : VietnameseNumberHelper.FormatVietnameseNumberFromIoc(value ?? string.Empty);

    public static bool HasValue(ColumnHeaderInfo column, string? value) => column.IsStringColumn
        ? !string.IsNullOrEmpty(value)
        : !string.IsNullOrWhiteSpace(value) && value != "null" && value != "-";
}
