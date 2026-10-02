using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using VSR.Helpers;
using VSR.Models;

namespace VSR.Services;

internal static class ReportMetadata
{

    internal static string ResolvePeriodType(string timeName, string reportName, string explicitPeriodName, string submitType)
    {
        if (!string.IsNullOrWhiteSpace(explicitPeriodName) &&
            explicitPeriodName != "null" &&
            explicitPeriodName != "-1" &&
            explicitPeriodName != "0")
        {
            var expLower = explicitPeriodName.Trim().ToLower();
            if (expLower.Contains("6 tháng") || expLower.Contains("6thang") || expLower.Contains("bán niên"))
                return "6 Tháng";
            if (expLower.Contains("quý") || expLower.Contains("quy"))
                return "Quý";
            if (expLower.Contains("tháng") || expLower.Contains("thang"))
                return "Tháng";
            if (expLower.Contains("tuần") || expLower.Contains("tuan"))
                return "Tuần";
            if (expLower.Contains("năm") || expLower.Contains("nam"))
                return "Năm";
            if (expLower.Contains("ngày") || expLower.Contains("ngay"))
                return "Ngày";

            return explicitPeriodName.Trim();
        }

        var combined = $"{timeName} {reportName}".ToLower();

        if (combined.Contains("6 tháng") || combined.Contains("6thang") || combined.Contains("bán niên") || combined.Contains("ban nien"))
            return "6 Tháng";
        if (combined.Contains("quý") || combined.Contains("quy") || Regex.IsMatch(combined, @"\b(quý|quy|q)[1-4]\b"))
            return "Quý";
        if (combined.Contains("tháng") || combined.Contains("thang") || Regex.IsMatch(combined, @"\b(tháng|thang|t)(0?[1-9]|1[0-2])\b"))
            return "Tháng";
        if (combined.Contains("tuần") || combined.Contains("tuan"))
            return "Tuần";
        if (combined.Contains("năm") || combined.Contains("nam"))
            return "Năm";
        if (combined.Contains("ngày") || combined.Contains("ngay"))
            return "Ngày";

        var st = (submitType ?? "").Trim();
        return st switch
        {
            "1" or "5" => "Ngày",
            "6" => "Tuần",
            "2" => "Tháng",
            "3" => "Quý",
            "4" => "Năm",
            "8" => "6 Tháng",
            _ => "Tháng"
        };
    }

    internal static string ResolveReportName(string rawName, string periodTypeName)
    {
        var cleanRaw = ReportItem.CleanReportName(rawName);
        if (!string.IsNullOrWhiteSpace(cleanRaw) && cleanRaw != "null")
            return cleanRaw;

        if (!string.IsNullOrWhiteSpace(periodTypeName))
            return $"Báo cáo ({periodTypeName.Trim()})";

        return "Báo cáo số liệu";
    }

    internal static string FormatReportDate(string rawDate)
    {
        if (string.IsNullOrWhiteSpace(rawDate))
            return string.Empty;

        var cleaned = rawDate.Trim();
        var parts = cleaned.Split(new[] { '/', '-', ' ', ':', '.' }, StringSplitOptions.RemoveEmptyEntries);

        // Case 1: yyyy/MM/dd/HH/mm/ss or yyyy-MM-dd HH:mm:ss
        if (parts.Length >= 3 && parts[0].Length == 4 && int.TryParse(parts[0], out var year) && int.TryParse(parts[1], out var month) && int.TryParse(parts[2], out var day))
        {
            if (parts.Length >= 6 && int.TryParse(parts[3], out var h) && int.TryParse(parts[4], out var min) && int.TryParse(parts[5], out var sec))
            {
                // Nếu giờ, phút, giây đều là 0 hoặc 23:59:59 (thường là mốc đầu/cuối ngày mặc định), chỉ hiển thị dd/MM/yyyy
                if ((h == 0 && min == 0 && sec == 0) || (h == 23 && min == 59 && sec == 59))
                {
                    return $"{day:D2}/{month:D2}/{year:D4}";
                }
                return $"{day:D2}/{month:D2}/{year:D4} {h:D2}:{min:D2}:{sec:D2}";
            }
            return $"{day:D2}/{month:D2}/{year:D4}";
        }

        // Case 2: dd/MM/yyyy/HH/mm/ss or dd/MM/yyyy HH:mm:ss (Ví dụ: "15/09/2026 09:09:00" từ SND_DATE/UPDATE_DATE)
        if (parts.Length >= 3 && parts[2].Length == 4 && int.TryParse(parts[0], out var d) && int.TryParse(parts[1], out var m) && int.TryParse(parts[2], out var y))
        {
            if (parts.Length >= 5 && int.TryParse(parts[3], out var h) && int.TryParse(parts[4], out var min))
            {
                var sec = (parts.Length >= 6 && int.TryParse(parts[5], out var s)) ? s : 0;
                if ((h == 0 && min == 0 && sec == 0) || (h == 23 && min == 59 && sec == 59))
                {
                    return $"{d:D2}/{m:D2}/{y:D4}";
                }
                return $"{d:D2}/{m:D2}/{y:D4} {h:D2}:{min:D2}:{sec:D2}";
            }
            return $"{d:D2}/{m:D2}/{y:D4}";
        }

        // Fallback DateTime parser
        if (DateTime.TryParse(cleaned, out var dt))
        {
            if (dt.TimeOfDay != TimeSpan.Zero && dt.TimeOfDay != new TimeSpan(23, 59, 59))
            {
                return dt.ToString("dd/MM/yyyy HH:mm:ss");
            }
            return dt.ToString("dd/MM/yyyy");
        }

        return cleaned;
    }

    internal static string ResolveSubmitType(string periodTypeName, string timeName)
    {
        var combined = $"{periodTypeName} {timeName}".ToLower();
        if (combined.Contains("6 tháng") || combined.Contains("6thang") || combined.Contains("bán niên") || combined.Contains("ban nien")) return "8";
        if (combined.Contains("quý") || combined.Contains("quy") || Regex.IsMatch(combined, @"\b(quý|quy|q)[1-4]\b")) return "3";
        if (combined.Contains("tháng") || combined.Contains("thang") || Regex.IsMatch(combined, @"\b(tháng|thang|t)(0?[1-9]|1[0-2])\b")) return "2";
        if (combined.Contains("tuần") || combined.Contains("tuan")) return "6";
        if (combined.Contains("năm") || combined.Contains("nam")) return "4";
        if (combined.Contains("ngày") || combined.Contains("ngay")) return "5";
        return "2";
    }

    internal static string CalculatePreTimeId(string timeId, string submitType)
    {
        if (string.IsNullOrWhiteSpace(timeId)) return timeId;
        var s = timeId.Trim();

        try
        {
            if (submitType == "2") // Tháng (yyyyMM)
            {
                if (s.Length >= 6 && int.TryParse(s[..4], out var y) && int.TryParse(s[4..], out var m))
                {
                    return m == 1 ? $"{y - 1}12" : $"{y}{m - 1:D2}";
                }
            }
            else if (submitType == "3") // Quý (yyyyQ)
            {
                if (s.Length >= 5 && int.TryParse(s[..4], out var y) && int.TryParse(s[4..], out var q))
                {
                    return q == 1 ? $"{y - 1}4" : $"{y}{q - 1}";
                }
            }
            else if (submitType == "4") // Năm (yyyy)
            {
                if (int.TryParse(s, out var y)) return (y - 1).ToString();
            }
            else if (submitType == "5") // Ngày (yyyyMMdd)
            {
                if (DateTime.TryParseExact(s, "yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var dt))
                {
                    return dt.AddDays(-1).ToString("yyyyMMdd");
                }
            }
            else if (submitType == "6") // Tuần (yyyyWWW)
            {
                if (s.Length >= 7 && int.TryParse(s[..4], out var y) && int.TryParse(s[4..], out var w))
                {
                    return w == 1 ? $"{y - 1}052" : $"{y}{w - 1:D3}";
                }
            }
            else if (submitType == "8") // 6 Tháng (yyyy1 hoặc yyyy06/yyyy12)
            {
                if (s.Length >= 5 && int.TryParse(s[..4], out var y))
                {
                    var code = s[4..];
                    return (code == "1" || code == "06") ? $"{y - 1}2" : $"{y}1";
                }
            }
        }
        catch { }

        return s;
    }

}
