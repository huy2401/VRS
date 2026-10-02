using System;
using System.Linq;
using System.Text.RegularExpressions;
using VSR.Models;

namespace VSR.Helpers;

internal static class NotificationReportMatcher
{
    public static bool Matches(NotificationItem notif, ReportItem report)
    {
        if (notif == null || report == null) return false;

        // A grant identifies the report, period and reporting organization together.
        static string Id(object? value)
        {
            var raw = value?.ToString()?.Trim() ?? "";
            return decimal.TryParse(raw, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var number)
                ? number.ToString("G29", System.Globalization.CultureInfo.InvariantCulture) : raw;
        }
        var notificationGrant = Id(notif.InputGrantId);
        var reportGrant = Id(report.InputGrantId);
        if (!report.IsGroupHeader && notificationGrant.Length > 0 && reportGrant.Length > 0)
            return string.Equals(notificationGrant, reportGrant, StringComparison.OrdinalIgnoreCase);

        // 1. Khớp theo Biểu mẫu / Báo cáo (ObjId hoặc ObjName)
        var nObjId = Id(notif.ObjId);
        var nObjName = notif.ObjName?.Trim() ?? "";
        var rObjId = Id(report.ObjId);
        var rObjName = report.ObjName?.Trim() ?? "";

        bool matchObj = (!string.IsNullOrEmpty(rObjId) && !string.IsNullOrEmpty(nObjId) && string.Equals(rObjId, nObjId, StringComparison.OrdinalIgnoreCase))
            || (!string.IsNullOrEmpty(rObjName) && !string.IsNullOrEmpty(nObjName) && string.Equals(rObjName, nObjName, StringComparison.OrdinalIgnoreCase));

        if (!matchObj) return false;

        // Nếu là dòng cha (group header), kiểm tra nếu có bất kỳ dòng con nào khớp
        if (report.IsGroupHeader)
        {
            if (report.GroupChildren != null && report.GroupChildren.Count > 0)
            {
                return report.GroupChildren.Any(c => Matches(notif, c));
            }
            return true;
        }

        // 2. Khớp theo Kỳ báo cáo / Thời gian (TimeName) nếu thông báo có nêu kỳ
        var nTime = notif.TimeName?.Trim() ?? "";
        if (!string.IsNullOrEmpty(nTime))
        {
            var rTime = report.TimeName?.Trim() ?? "";
            var rDisplay = report.ChildDisplayName?.Trim() ?? "";

            bool matchTime = (!string.IsNullOrEmpty(rTime) && (string.Equals(rTime, nTime, StringComparison.OrdinalIgnoreCase) || rTime.Contains(nTime, StringComparison.OrdinalIgnoreCase) || nTime.Contains(rTime, StringComparison.OrdinalIgnoreCase)))
                || (!string.IsNullOrEmpty(rDisplay) && rDisplay.Contains(nTime, StringComparison.OrdinalIgnoreCase));

            if (!matchTime) return false;
        }

        // 3. Khớp theo Đơn vị / Cơ quan gửi báo cáo (OrgName)
        // LƯU Ý: Chỉ áp dụng lọc đơn vị tại mục DUYỆT BÁO CÁO (Category == ReportCategoryType.Approval).
        // Tại mục Duyệt báo cáo, có nhiều đơn vị cấp dưới cùng gửi báo cáo cho 1 biểu mẫu & kỳ (cần phân biệt đơn vị).
        // Tại các mục khác (Nhập báo cáo số liệu, Gửi báo cáo, Theo dõi trạng thái):
        // Mỗi tài khoản chỉ xem báo cáo của đơn vị mình; còn notif.OrgName là cơ quan cấp trên giao việc / yêu cầu đính chính / duyệt.
        if (report.Category == ReportCategoryType.Approval)
        {
            var notifOrg = notif.OrgName?.Trim() ?? "";
            if (!string.IsNullOrEmpty(notifOrg))
            {
                var cleanNotifOrg = Regex.Replace(notifOrg, @"\s+", " ");
                var orgCandidates = new[] { report.ReportOrgName, report.OrgName, report.SenderOrgName }
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .Select(s => Regex.Replace(s!.Trim(), @"\s+", " "))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                if (orgCandidates.Count > 0)
                {
                    bool matchOrg = orgCandidates.Any(rOrg =>
                        string.Equals(rOrg, cleanNotifOrg, StringComparison.OrdinalIgnoreCase)
                        || (rOrg.Length >= 4 && cleanNotifOrg.Length >= 4 && 
                            (rOrg.Contains(cleanNotifOrg, StringComparison.OrdinalIgnoreCase) || cleanNotifOrg.Contains(rOrg, StringComparison.OrdinalIgnoreCase))));

                    if (!matchOrg) return false;
                }
            }
        }

        return true;
    }
}
