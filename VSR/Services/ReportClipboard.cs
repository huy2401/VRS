using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using VSR.Helpers;
using VSR.Models;

namespace VSR.Services;

internal static class ReportClipboard
{
    internal sealed record CellEdit(IndicatorItem Item, string ColKey, string OldValue, string NewValue);

    public static List<CellEdit> PlanClear(IReadOnlyList<IndicatorItem> rows,
        IReadOnlyList<string> columns)
    {
        var edits = new List<CellEdit>();
        foreach (var row in rows)
        {
            foreach (var key in columns)
            {
                bool fixedColumn = key is "STT" or "IndCode" or "IndName" or "IndUnit";
                if (!(fixedColumn ? row.IsSubInd : row.IsCellEditable(key))) continue;

                var oldValue = row.GetColumnValue(key) ?? string.Empty;
                if (oldValue.Length > 0)
                {
                    edits.Add(new CellEdit(row, key, oldValue, string.Empty));
                }
            }
        }
        return edits;
    }

    public static (List<CellEdit> Edits, int CellCount) PlanPaste(string text,
        IReadOnlyList<IndicatorItem> rows, IReadOnlyList<string> columns,
        IReadOnlyList<ColumnHeaderInfo> headers, int startRow, int startColumn)
    {
        var edits = new List<CellEdit>();
        int count = 0;
        if (string.IsNullOrWhiteSpace(text) || startRow < 0 || startColumn < 0) return (edits, count);
        var lines = text.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
        if (lines.Length > 1 && string.IsNullOrWhiteSpace(lines[^1])) lines = lines[..^1];
        for (int r = 0; r < lines.Length && startRow + r < rows.Count; r++)
        {
            var row = rows[startRow + r];
            var values = lines[r].Split('\t');
            for (int c = 0; c < values.Length && startColumn + c < columns.Count; c++)
            {
                var key = columns[startColumn + c];
                bool fixedColumn = key is "STT" or "IndCode" or "IndName" or "IndUnit";
                if (!(fixedColumn ? row.IsSubInd : row.IsCellEditable(key))) continue;
                var header = headers.FirstOrDefault(h => h.FldCode.Equals(key, StringComparison.OrdinalIgnoreCase));
                var value = fixedColumn || header?.IsStringColumn == true
                    ? values[c].Trim() : VietnameseNumberHelper.FormatVietnameseNumber(values[c]);
                var oldValue = row.GetColumnValue(key) ?? string.Empty;
                if (value != oldValue) edits.Add(new(row, key, oldValue, value));
                count++;
            }
            // Read-only/group rows still consume their source row, preserving Excel alignment.
        }
        return (edits, count);
    }

    // Keep blank cells and rectangular selections in their original positions.
    public static string ToTsv(IEnumerable<IndicatorItem> rows, IReadOnlyList<string> columns)
    {
        var output = new StringBuilder();
        foreach (var row in rows)
        {
            var values = new List<string>();
            foreach (var key in columns)
            {
                var value = row.GetColumnValue(key) ?? string.Empty;
                bool fixedColumn = key.Equals("STT", StringComparison.OrdinalIgnoreCase)
                    || key.Equals("IndCode", StringComparison.OrdinalIgnoreCase)
                    || key.Equals("IndName", StringComparison.OrdinalIgnoreCase)
                    || key.Equals("IndUnit", StringComparison.OrdinalIgnoreCase);
                if (!row.IsEditable && row.IsHeader && !fixedColumn && value.Length == 0) value = "-";
                values.Add(value.Replace("\r\n", " ").Replace("\n", " ").Replace("\r", " "));
            }
            output.AppendLine(string.Join("\t", values));
        }
        return output.ToString();
    }
}
