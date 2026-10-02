using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using VSR.Models;

namespace VSR.Helpers;

internal static class NotificationIdentity
{
    private static string Normalize(string? text) => Regex.Replace(text?.Trim() ?? "", @"\s+", " ").ToUpperInvariant();

    private static DateTime SentAt(NotificationItem item)
    {
        foreach (var value in new[] { $"{item.SndDt} {item.SndHour}", item.SndDtCp, item.SndDt })
            if (DateTime.TryParse(value, CultureInfo.GetCultureInfo("vi-VN"), DateTimeStyles.AllowWhiteSpaces, out var date)) return date;
        return DateTime.MinValue;
    }

    public static HashSet<string> OlderUnreadIds(IEnumerable<NotificationItem> items) => items
        .Where(n => !string.IsNullOrWhiteSpace(n.ObjName) && !string.IsNullOrWhiteSpace(n.TimeName))
        .GroupBy(n => (Normalize(n.ObjName), Normalize(n.TimeName)))
        .SelectMany(g => g.GroupBy(n => n.MsgIdString).Select(x => x.First())
            .OrderByDescending(SentAt)
            .ThenByDescending(n => long.TryParse(n.MsgIdString, out var id) ? id : 0).Skip(1))
        .Where(n => n.IsUnread && !string.IsNullOrWhiteSpace(n.MsgIdString))
        .Select(n => n.MsgIdString).ToHashSet(StringComparer.Ordinal);

    public static List<NotificationItem> LatestUnread(IEnumerable<NotificationItem> items)
    {
        var list = items.ToList();
        var older = OlderUnreadIds(list);
        return list.Where(n => n.IsUnread && !older.Contains(n.MsgIdString))
            .DistinctBy(n => n.MsgIdString).ToList();
    }
}
