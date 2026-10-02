using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using VSR.Models;
using VSR.Services;

namespace VSR.Helpers;

internal sealed record ReportListFilter(int SelectedNavIndex, string? SelectedReportFilter,
    string SelectedOrgFilter, string SelectedPeriodFilter, string SelectedStatusFilter, string SearchKeyword);

internal static class ReportListBuilder
{
    public static (List<ReportItem> Rows, int ActualCount) Build(IEnumerable<ReportItem> reports,
        ReportListFilter filter, IEnumerable<NotificationItem> notifications, AuthSession? session,
        IReadOnlyList<NotificationItem> trackingSnapshot, ISet<string> expandedGroups, ISet<string> collapsedGroups)
    {
        var query = reports;

        // 1. Phân loại theo Menu bên trái (Nhập báo cáo số liệu, Gửi báo cáo, Trạng thái báo cáo đã gửi, Duyệt báo cáo, Tổng hợp báo cáo)
        if (filter.SelectedNavIndex == 0)
        {
            query = query.Where(r => r.IsInputCategory);
        }
        else if (filter.SelectedNavIndex == 1)
        {
            query = query.Where(r => r.IsSubmitCategory);
        }
        else if (filter.SelectedNavIndex == 2)
        {
            // Trạng thái báo cáo đã gửi: Chỉ hiện báo cáo đã gửi và báo cáo đã duyệt (kể cả hết hạn)
            query = query.Where(r => r.IsTrackingCategory && (r.StateId == 3 || r.StateId == 4 || r.Status == "3" || r.Status == "4" || r.DisplayStatusName.Contains("đã gửi") || r.DisplayStatusName.Contains("đã duyệt") || r.DisplayStatusName.Contains("hết hạn")));
        }
        else if (filter.SelectedNavIndex == 5)
        {
            query = query.Where(r => r.IsExpiredReport);
        }
        else if (filter.SelectedNavIndex == 3)
        {
            query = query.Where(r => r.IsApprovalCategory);
        }
        else
        {
            query = query.Where(r => r.IsAggregateCategory);
        }

        if (filter.SelectedNavIndex == 2) query = query.Where(r => !r.IsExpiredReport);

        // 2. Lọc theo Biểu mẫu báo cáo được chọn (filter.SelectedReportFilter)
        if (!string.IsNullOrWhiteSpace(filter.SelectedReportFilter) &&
            filter.SelectedReportFilter != "Tất cả biểu mẫu báo cáo" &&
            filter.SelectedReportFilter != "Tất cả báo cáo")
        {
            query = query.Where(r => r.ObjName == filter.SelectedReportFilter || (r.ObjName?.Contains(filter.SelectedReportFilter) ?? false));
        }

        // 2.1. Lọc theo Đơn vị báo cáo (filter.SelectedOrgFilter)
        if (!string.IsNullOrWhiteSpace(filter.SelectedOrgFilter) &&
            filter.SelectedOrgFilter != "Tất cả đơn vị báo cáo" &&
            filter.SelectedOrgFilter != "Tất cả đơn vị")
        {
            query = query.Where(r => 
                (!string.IsNullOrWhiteSpace(r.ReportOrgName) && r.ReportOrgName == filter.SelectedOrgFilter) ||
                (!string.IsNullOrWhiteSpace(r.OrgName) && r.OrgName == filter.SelectedOrgFilter));
        }

        // 3. Lọc theo Từ khóa tìm kiếm nếu có gõ vào ô search (filter.SearchKeyword)
        if (!string.IsNullOrWhiteSpace(filter.SearchKeyword))
        {
            var term = filter.SearchKeyword.Trim().ToLower();
            query = query.Where(r =>
                (r.ObjName?.ToLower().Contains(term) ?? false) ||
                (r.OrgName?.ToLower().Contains(term) ?? false) ||
                (r.TimeName?.ToLower().Contains(term) ?? false) ||
                (r.ObjId?.ToLower().Contains(term) ?? false) ||
                (r.InputGrantId?.ToLower().Contains(term) ?? false) ||
                (r.DisplayStatusName?.ToLower().Contains(term) ?? false) ||
                (r.Note?.ToLower().Contains(term) ?? false)
            );
        }

        // 4. Lọc theo Chu kỳ (Period Filter ComboBox)
        if (!string.IsNullOrWhiteSpace(filter.SelectedPeriodFilter) && filter.SelectedPeriodFilter != "Tất cả kỳ")
        {
            var pTerm = filter.SelectedPeriodFilter.ToLower();
            query = query.Where(r => (r.PeriodTypeName?.ToLower().Contains(pTerm) ?? false) ||
                                     (r.TimeName?.ToLower().Contains(pTerm) ?? false) ||
                                     (r.ObjName?.ToLower().Contains(pTerm) ?? false));
        }

        // 5. Lọc theo Trạng thái (Status Filter ComboBox)
        if (!string.IsNullOrWhiteSpace(filter.SelectedStatusFilter) && filter.SelectedStatusFilter != "Tất cả trạng thái")
        {
            var sTerm = filter.SelectedStatusFilter.ToLower();
            if (sTerm.Contains("hết hạn") || sTerm.Contains("het han"))
                query = query.Where(r => r.DisplayStatusName.ToLower().Contains("hết hạn") || r.DisplayStatusName.ToLower().Contains("het han"));
            else if (sTerm.Contains("nhập"))
                query = query.Where(r => r.DisplayStatusName.ToLower().Contains("nhập") || r.Status == "1" || r.Status == "7");
            else if (sTerm.Contains("giao"))
                query = query.Where(r => r.DisplayStatusName.ToLower().Contains("giao") || r.Status == "1");
            else if (sTerm.Contains("từ chối") || sTerm.Contains("trả lại"))
                query = query.Where(r => r.DisplayStatusName.ToLower().Contains("từ chối") ||
                                         r.DisplayStatusName.ToLower().Contains("trả lại") ||
                                         r.Status == "5" || r.Status == "8" || r.Status == "9");
            else if (sTerm == "báo cáo đã gửi & yêu cầu đính chính")
                query = query.Where(r => (r.StateId == 3 || r.Status == "3" || r.DisplayStatusName.ToLower().Contains("đã gửi")) ||
                                         (r.CorrectionReq > 0));
            else if (sTerm.Contains("đính chính") || sTerm.Contains("dinh chinh"))
                query = query.Where(r => r.CorrectionReq > 0);
            else if (sTerm.Contains("trình"))
                query = query.Where(r => r.DisplayStatusName.ToLower().Contains("trình") || r.Status == "2");
            else if (sTerm.Contains("gửi") || sTerm.Contains("gui"))
                query = query.Where(r => r.StateId == 3 || r.Status == "3" || r.DisplayStatusName.ToLower().Contains("đã gửi"));
            else if (sTerm.Contains("duyệt") || sTerm.Contains("duyet") || sTerm.Contains("phê duyệt"))
                query = query.Where(r => r.StateId == 4 || r.Status == "4" || r.DisplayStatusName.ToLower().Contains("đã duyệt"));
            else
                query = query.Where(r => r.DisplayStatusName.ToLower().Contains(sTerm));
        }

        var sortedQuery = query
            .OrderBy(r => r.ObjName)
            .ThenByDescending(r => r.PeriodSortKey)
            .ThenByDescending(r => r.DateSortKey)
            .ThenBy(r => r.ReportOrgName)
            .ThenBy(r => r.TargetOrgId)
            .ToList();

        int actualCount = sortedQuery.Count;

        var groups = sortedQuery
            .GroupBy(r => !string.IsNullOrWhiteSpace(r.ObjName) ? ReportItem.CleanReportName(r.ObjName) : "Báo cáo khác")
            .ToList();

        var rows = new List<ReportItem>();
        int stt = 1;

        // Tính danh sách thông báo chưa đọc cho mục hiện tại
        var currentNavIndex = filter.SelectedNavIndex;
        var unreadNotifs = NotificationIdentity.LatestUnread(notifications)
            .Where(n => n.IsUnread && n.GetTargetCategoryIndex(session) == currentNavIndex)
            .ToList();

        // Với mục 2 (Trạng thái báo cáo đã gửi), giữ lại snapshot các thông báo mới của phiên xem này để đánh dấu Mới
        if (currentNavIndex == 2 && trackingSnapshot.Count > 0)
        {
            var combined = new List<NotificationItem>(unreadNotifs);
            foreach (var snap in trackingSnapshot)
            {
                if (!combined.Any(n => n.MsgIdString == snap.MsgIdString))
                {
                    combined.Add(snap);
                }
            }
            var olderSnapshotIds = NotificationIdentity.OlderUnreadIds(combined);
            unreadNotifs = combined.Where(n => !olderSnapshotIds.Contains(n.MsgIdString)).ToList();
        }

        foreach (var group in groups)
        {
            // Các dòng con sắp xếp kỳ dữ liệu từ cao xuống thấp
            var groupItems = group
                .OrderByDescending(r => r.PeriodSortKey)
                .ThenByDescending(r => r.DateSortKey)
                .ThenBy(r => r.ReportOrgName)
                .ToList();

            var first = groupItems[0];

            // Cập nhật trạng thái Mới cho từng dòng con trước (khớp chính xác theo biểu mẫu, kỳ dữ liệu và đơn vị gửi)
            foreach (var child in groupItems)
            {
                child.IsGroupHeader = false;
                child.IsChildRow = true;
                child.IsChildNew = unreadNotifs.Count > 0 && unreadNotifs.Any(notif => NotificationReportMatcher.Matches(notif, child));
            }

            // Tính số lượng thông báo mới cho dòng cha này
            int parentNotifCount = 0;
            if (unreadNotifs.Count > 0)
            {
                // Chỉ đếm các thông báo khớp chính xác với từng dòng con trong nhóm
                parentNotifCount = groupItems.Count(child => child.IsChildNew);
            }

            // Dòng cha:
            // - Nếu người dùng đã thu gọn nhóm này (collapsedGroups.Contains) -> isExpanded = false
            // - Nếu người dùng đã mở rộng nhóm này (expandedGroups.Contains) -> isExpanded = true
            // - Nếu chưa tương tác (mới chuyển tab, mới vào ứng dụng):
            //   + Có chu kỳ mới (parentNotifCount > 0) -> mặc định MỞ RỘNG (isExpanded = true)
            //   + Không có chu kỳ mới -> mặc định THU GỌN (isExpanded = false)
            bool isApprovedFilter = filter.SelectedStatusFilter == "Báo cáo đã được duyệt";
            bool hasNewNotification = !isApprovedFilter && parentNotifCount > 0;

            bool isExpanded;
            if (!string.IsNullOrEmpty(group.Key) && collapsedGroups.Contains(group.Key))
            {
                isExpanded = false;
            }
            else if (!string.IsNullOrEmpty(group.Key) && expandedGroups.Contains(group.Key))
            {
                isExpanded = true;
            }
            else
            {
                isExpanded = hasNewNotification;
            }

            // Dòng cha bên cạnh sẽ có các trạng thái báo cáo + số lượng
            var statusGroups = groupItems
                .GroupBy(c => c.DisplayStatusName)
                .OrderBy(g => GetStatusPriority(g.Key));

            var summaries = new List<StatusCountSummary>();
            foreach (var sg in statusGroups)
            {
                summaries.Add(StatusCountSummary.Create(sg.First(), sg.Count()));
            }

            var groupHeader = new ReportItem
            {
                Stt = stt++,
                ObjName = group.Key ?? string.Empty,
                ObjId = first.ObjId ?? string.Empty,
                Category = first.Category,
                IsGroupHeader = true,
                IsChildRow = false,
                IsExpanded = isExpanded,
                GroupChildren = groupItems,
                StatusSummaries = summaries,
                NewNotificationCount = parentNotifCount,
                IsSelected = groupItems.All(c => c.IsSelected)
            };

            rows.Add(groupHeader);

            foreach (var child in groupItems)
            {
                child.ParentGroup = groupHeader;

                if (isExpanded)
                {
                    rows.Add(child);
                }
            }
        }

        return (rows, actualCount);
    }

    internal static int GetStatusPriority(string status)
    {
        var s = (status ?? "").ToLowerInvariant();
        if (s.Contains("đã duyệt") || s.Contains("phê duyệt") || s.Contains("da duyet") || s.Contains("phe duyet")) return 1;
        if (s.Contains("đã gửi") || s.Contains("da gui")) return 2;
        if (s.Contains("trình") || s.Contains("trinh")) return 3;
        if (s.Contains("đã giao") || s.Contains("da giao")) return 4;
        if (s.Contains("nhập") || s.Contains("nhap") || s.Contains("tổng hợp") || s.Contains("tong hop")) return 5;
        if (s.Contains("đính chính") || s.Contains("dinh chinh")) return 6;
        if (s.Contains("từ chối") || s.Contains("trả lại") || s.Contains("nhập lại") || s.Contains("tu choi") || s.Contains("tra lai")) return 7;
        if (s.Contains("hết hạn") || s.Contains("het han")) return 8;
        return 9;
    }

}
