using System;
using System.Globalization;
using VSR.Models;

namespace VSR.Helpers;

internal static class NotificationRetention
{
    internal static string ListStart(DateTime today) => Format(today.Date.AddYears(-2));
    internal static string Format(DateTime date) => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    internal static bool ShouldDelete(NotificationItem item, DateTime today)
    {
        // Missing/unknown status must not be treated as read during automatic deletion.
        if (!decimal.TryParse(item.MsgStatus?.ToString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var status)
            || status != 2) return false;
        if (!long.TryParse(item.MsgIdString, out var id) || id <= 0) return false;
        foreach (var raw in new[] { item.SndDt, item.SndDtCp })
        {
            if (DateTime.TryParseExact(raw?.Trim(), new[]
                {
                    "dd/MM/yyyy", "d/M/yyyy", "dd/MM/yyyy HH:mm:ss", "yyyy-MM-dd",
                    "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF", "yyyyMMdd"
                }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var sent))
                return sent.Date < today.Date.AddYears(-1);
        }
        return false;
    }
}
