using System;
using System.Collections.Generic;
using System.Globalization;
using VSR.Models;

namespace VSR.Helpers;

internal static class IndicatorSaveMerge
{
    internal static List<string> Apply(IEnumerable<IndicatorItem> indicators, IReadOnlyList<ColumnHeaderInfo> headers,
        Dictionary<string, Dictionary<string, string>> serverValues)
    {
        var conflicts = new List<string>();
        foreach (var item in indicators)
        {
            if (item.IsNewSubIndicator || !serverValues.TryGetValue(item.IndId, out var latest)) continue;
            foreach (var col in headers)
            {
                if (!latest.TryGetValue(col.FldCode, out var server)) continue;
                server ??= string.Empty;
                var key = col.FldCode;
                var local = item.GetColumnValue(key);
                var original = item.GetOriginalColumnValue(key);
                bool Same(string a, string b)
                {
                    var left = ReportValueCodec.ForSave(col, a);
                    var right = ReportValueCodec.ForSave(col, b);
                    if (!col.IsStringColumn && decimal.TryParse(left, NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
                        && decimal.TryParse(right, NumberStyles.Float, CultureInfo.InvariantCulture, out var y)) return x == y;
                    return string.Equals(left, right, StringComparison.Ordinal);
                }
                if (!item.IsCellModified(key) || Same(local, original) || Same(local, server))
                {
                    item.RestoreSavedCellValue(key, server);
                    item.ClearConflict(key);
                    if (!Same(local, server)) item.MarkExternallyUpdated(key);
                }
                else if (!Same(original, server))
                {
                    // Keep local edits on top of the refreshed data until the user chooses.
                    // Do not advance this baseline: retrying Save must still detect the conflict.
                    item.SetConflict(key, server);
                    conflicts.Add($"{item.IndName} – {col.HeaderName}");
                }
                else item.ClearConflict(key);
            }
        }
        return conflicts;
    }
}
