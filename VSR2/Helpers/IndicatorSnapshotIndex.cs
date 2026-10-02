using System;
using System.Collections.Generic;
using System.Linq;
using VSR.Models;

namespace VSR.Helpers;

// IOC assigns real IDs only after saving new rows; their codes survive the reload.
internal sealed class IndicatorSnapshotIndex<T>
{
    private readonly Dictionary<string, T> _byId;
    private readonly Dictionary<string, T> _byCode;

    public IndicatorSnapshotIndex(IEnumerable<IndicatorItem> indicators, Func<IndicatorItem, T> capture)
    {
        var entries = indicators.Select(item => (
            Id: !item.IsNewSubIndicator && !string.IsNullOrWhiteSpace(item.IndId) && item.IndId != "-1"
                ? item.IndId : string.Empty,
            Code: item.IndCode,
            Value: capture(item))).ToList();

        // Ambiguous keys must not restore another row's values.
        _byId = entries.Where(e => !string.IsNullOrWhiteSpace(e.Id))
            .GroupBy(e => e.Id, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() == 1)
            .ToDictionary(g => g.Key, g => g.Single().Value, StringComparer.OrdinalIgnoreCase);
        _byCode = entries.Where(e => !string.IsNullOrWhiteSpace(e.Code))
            .GroupBy(e => e.Code, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() == 1)
            .ToDictionary(g => g.Key, g => g.Single().Value, StringComparer.OrdinalIgnoreCase);
    }

    public bool TryGetValue(IndicatorItem item, out T value)
    {
        if (!item.IsNewSubIndicator && !string.IsNullOrWhiteSpace(item.IndId) && item.IndId != "-1"
            && _byId.TryGetValue(item.IndId, out value!))
            return true;
        if (!string.IsNullOrWhiteSpace(item.IndCode) && _byCode.TryGetValue(item.IndCode, out value!))
            return true;
        value = default!;
        return false;
    }
}
