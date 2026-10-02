using Avalonia.Media;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using VSR.ViewModels;

namespace VSR.Models;

public enum ReportCategoryType
{
    Input,      // Muc 1: Nhap bao cao so lieu
    Submit,     // Muc 2: Gui bao cao
    Tracking,   // Muc 3: Trang thai bao cao da gui
    Approval,   // Muc 4: Duyet bao cao
    Aggregate   // Muc 5: Tong hop bao cao
}

public class StatusCountSummary
{
    public string StatusName { get; set; } = string.Empty;
    public int Count { get; set; }
    public string DisplayText => $"{StatusName}: {Count}";

    public string BackgroundColor { get; set; } = "#EEF2FF";
    public string ForegroundColor { get; set; } = "#4338CA";
    public string BorderColor { get; set; } = "#C7D2FE";

    public IBrush BackgroundBrush => Brush.Parse(BackgroundColor);
    public IBrush ForegroundBrush => Brush.Parse(ForegroundColor);
    public IBrush BorderBrush => Brush.Parse(BorderColor);

    public static StatusCountSummary Create(string statusName, int count, string? bg = null, string? fg = null, string? border = null)
    {
        var s = new StatusCountSummary
        {
            StatusName = statusName ?? "",
            Count = count
        };

        if (!string.IsNullOrWhiteSpace(bg) && !string.IsNullOrWhiteSpace(fg))
        {
            s.BackgroundColor = bg;
            s.ForegroundColor = fg;
            s.BorderColor = border ?? bg;
            return s;
        }

        var nameLower = (statusName ?? "").ToLowerInvariant();
        if (nameLower.Contains("hết hạn") || nameLower.Contains("het han") ||
            nameLower.Contains("từ chối") || nameLower.Contains("trả lại") || nameLower.Contains("nhập lại") || nameLower.Contains("đính chính") ||
            nameLower.Contains("tu choi") || nameLower.Contains("tra lai") || nameLower.Contains("dinh chinh"))
        {
            s.BackgroundColor = "#FEE2E2";
            s.ForegroundColor = "#DC2626";
            s.BorderColor = "#FECACA";
        }
        else if (nameLower.Contains("đã duyệt") || nameLower.Contains("phê duyệt") || nameLower.Contains("da duyet") || nameLower.Contains("phe duyet"))
        {
            s.BackgroundColor = "#DCFCE7";
            s.ForegroundColor = "#15803D";
            s.BorderColor = "#86EFAC";
        }
        else if (nameLower.Contains("đã gửi") || nameLower.Contains("da gui"))
        {
            s.BackgroundColor = "#FEF3C7";
            s.ForegroundColor = "#B45309";
            s.BorderColor = "#FDE68A";
        }
        else if (nameLower.Contains("trình") || nameLower.Contains("trinh"))
        {
            s.BackgroundColor = "#EFF6FF";
            s.ForegroundColor = "#1E40AF";
            s.BorderColor = "#BFDBFE";
        }
        else if (nameLower.Contains("đã giao") || nameLower.Contains("da giao"))
        {
            s.BackgroundColor = "#E0F2FE";
            s.ForegroundColor = "#0369A1";
            s.BorderColor = "#BAE6FD";
        }
        else if (nameLower.Contains("nhập") || nameLower.Contains("nhap") || nameLower.Contains("tổng hợp") || nameLower.Contains("tong hop"))
        {
            s.BackgroundColor = "#EEF2FF";
            s.ForegroundColor = "#4338CA";
            s.BorderColor = "#C7D2FE";
        }
        else
        {
            s.BackgroundColor = "#F1F5F9";
            s.ForegroundColor = "#475569";
            s.BorderColor = "#CBD5E1";
        }

        return s;
    }

    public static StatusCountSummary Create(ReportItem sample, int count)
    {
        var bg = sample.StatusBadgeBackground;
        var fg = sample.StatusBadgeForeground;
        var border = sample.StatusBadgeBorder;
        return Create(sample.DisplayStatusName, count, bg, fg, border);
    }
}

public class ReportItem : ViewModelBase
{
    private bool _isSelected;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    // Hierarchical / Grouping properties for Tree View (Giải pháp 1)
    public bool IsGroupHeader { get; set; }
    public bool IsChildRow { get; set; }
    public bool IsStandaloneRow => !IsGroupHeader && !IsChildRow;

    private bool _isExpanded;
    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (SetProperty(ref _isExpanded, value))
            {
                OnPropertyChanged(nameof(GroupExpandIcon));
                OnPropertyChanged(nameof(GroupFolderIcon));
                OnPropertyChanged(nameof(GroupExpandHint));
            }
        }
    }

    public string GroupExpandIcon => IsExpanded ? "▼" : "▶";
    public string GroupFolderIcon => IsExpanded ? "📂" : "📁";
    public string GroupPeriodSummary => $"({ChildCount} kỳ)";
    public string GroupExpandHint => IsExpanded ? "Thu gọn ▴" : $"Mở rộng ({ChildCount} kỳ) ▾";

    public List<ReportItem> GroupChildren { get; set; } = new();
    public int ChildCount => GroupChildren?.Count ?? 0;
    public List<StatusCountSummary> StatusSummaries { get; set; } = new();
    public ReportItem? ParentGroup { get; set; }

    private int _newNotificationCount;
    public int NewNotificationCount
    {
        get => _newNotificationCount;
        set
        {
            if (SetProperty(ref _newNotificationCount, value))
            {
                OnPropertyChanged(nameof(HasNewNotification));
                OnPropertyChanged(nameof(NewNotificationBadgeText));
            }
        }
    }

    public bool HasNewNotification => NewNotificationCount > 0;
    public string NewNotificationBadgeText => IsTrackingCategory ? $"+{NewNotificationCount} đã duyệt" : $"+{NewNotificationCount} mới";

    private bool _isChildNew;
    public bool IsChildNew
    {
        get => _isChildNew;
        set
        {
            if (SetProperty(ref _isChildNew, value))
            {
                OnPropertyChanged(nameof(ChildNewBadgeText));
                OnPropertyChanged(nameof(ChildNewBadgeBackground));
                OnPropertyChanged(nameof(ChildNewBadgeForeground));
                OnPropertyChanged(nameof(ChildNewBadgeBorder));
            }
        }
    }

    public string ChildNewBadgeText => IsTrackingCategory ? "Đã duyệt" : "Mới";
    public string ChildNewBadgeBackground => "#EF4444";
    public string ChildNewBadgeForeground => "#FFFFFF";
    public string ChildNewBadgeBorder => "#DC2626";

    public void NotifyGroupSummaryChanged()
    {
        OnPropertyChanged(nameof(StatusSummaries));
        OnPropertyChanged(nameof(ChildCount));
        OnPropertyChanged(nameof(GroupPeriodSummary));
        OnPropertyChanged(nameof(GroupExpandHint));
        OnPropertyChanged(nameof(IsSelected));
        OnPropertyChanged(nameof(NewNotificationCount));
        OnPropertyChanged(nameof(HasNewNotification));
        OnPropertyChanged(nameof(NewNotificationBadgeText));
        OnPropertyChanged(nameof(IsChildNew));
        OnPropertyChanged(nameof(ChildNewBadgeText));
        OnPropertyChanged(nameof(ChildNewBadgeBackground));
        OnPropertyChanged(nameof(ChildNewBadgeForeground));
        OnPropertyChanged(nameof(ChildNewBadgeBorder));
    }

    public int Stt { get; set; }
    public string SttDisplay => IsChildRow ? "•" : (Stt > 0 ? Stt.ToString() : "");
    public string SttFontWeight => "Normal";

    public string InputGrantId { get; set; } = string.Empty;
    public string ObjId { get; set; } = string.Empty;

    private string _objName = string.Empty;
    public string ObjName
    {
        get => _objName;
        set => SetProperty(ref _objName, CleanReportName(value));
    }

    public static string CleanReportName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return string.Empty;
        var cleaned = Regex.Replace(name.Trim(), @"[\s\u00A0\u1680\u2000-\u200B\u2028\u2029\u202F\u205F\u3000\uFEFF]+", " ");
        return cleaned.Trim();
    }

    public string TimeId { get; set; } = string.Empty;
    public string TimeName { get; set; } = string.Empty;
    public string ChildDisplayName => !string.IsNullOrWhiteSpace(TimeName) ? TimeName.Trim() : (!string.IsNullOrWhiteSpace(ObjName) ? ObjName.Trim() : string.Empty);
    public string PeriodTypeName { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string StatusName { get; set; } = string.Empty;
    public string StartDate { get; set; } = string.Empty;
    public string EndDate { get; set; } = string.Empty;
    public string ApprovedDate { get; set; } = string.Empty;
    public string OrgName { get; set; } = string.Empty;

    public string ObjCode { get; set; } = string.Empty;
    public int? DecimalDigits { get; set; }

    private string _senderOrgName = string.Empty;
    public string SenderOrgName
    {
        get => !string.IsNullOrWhiteSpace(_senderOrgName) ? _senderOrgName : (!string.IsNullOrWhiteSpace(OrgName) ? OrgName : string.Empty);
        set => _senderOrgName = value;
    }

    private string _reportOrgName = string.Empty;
    public string ReportOrgName
    {
        get => !string.IsNullOrWhiteSpace(_reportOrgName) ? _reportOrgName : (!string.IsNullOrWhiteSpace(OrgName) ? OrgName : string.Empty);
        set => _reportOrgName = value;
    }

    public string TargetOrgId { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public string Note { get; set; } = string.Empty;
    public string SubmitOpinion { get; set; } = string.Empty;
    public int CorrectionReq { get; set; } = 0;
    public int StateId { get; set; } = 0;
    public ReportCategoryType Category { get; set; } = ReportCategoryType.Input;
    public string DisplayStatusName => ResolveStatusName();

    public bool IsExpired => IsExpiredAt(EndDate);

    public static bool IsExpiredAt(string? endDate)
    {
            if (string.IsNullOrWhiteSpace(endDate)) return false;
            var cleaned = endDate.Trim();
            var parts = cleaned.Split(new[] { '/', '-', ' ', ':', '.' }, StringSplitOptions.RemoveEmptyEntries);

            DateTime? endDt = null;
            bool hasTime = false;

            if (parts.Length >= 3 && parts[2].Length == 4 &&
                int.TryParse(parts[0], out var d) &&
                int.TryParse(parts[1], out var m) &&
                int.TryParse(parts[2], out var y))
            {
                if (y >= 1900 && y <= 2100 && m >= 1 && m <= 12 && d >= 1 && d <= 31)
                {
                    var clampedDay = Math.Min(d, DateTime.DaysInMonth(y, m));
                    if (parts.Length >= 5 && int.TryParse(parts[3], out var hour) && int.TryParse(parts[4], out var min))
                    {
                        var sec = (parts.Length >= 6 && int.TryParse(parts[5], out var s)) ? s : 0;
                        endDt = new DateTime(y, m, clampedDay, Math.Clamp(hour, 0, 23), Math.Clamp(min, 0, 59), Math.Clamp(sec, 0, 59));
                        hasTime = true;
                    }
                    else
                    {
                        endDt = new DateTime(y, m, clampedDay);
                    }
                }
            }
            else if (parts.Length >= 3 && parts[0].Length == 4 &&
                     int.TryParse(parts[0], out var y2) &&
                     int.TryParse(parts[1], out var m2) &&
                     int.TryParse(parts[2], out var d2))
            {
                if (y2 >= 1900 && y2 <= 2100 && m2 >= 1 && m2 <= 12 && d2 >= 1 && d2 <= 31)
                {
                    var clampedDay = Math.Min(d2, DateTime.DaysInMonth(y2, m2));
                    if (parts.Length >= 5 && int.TryParse(parts[3], out var hour) && int.TryParse(parts[4], out var min))
                    {
                        var sec = (parts.Length >= 6 && int.TryParse(parts[5], out var s)) ? s : 0;
                        endDt = new DateTime(y2, m2, clampedDay, Math.Clamp(hour, 0, 23), Math.Clamp(min, 0, 59), Math.Clamp(sec, 0, 59));
                        hasTime = true;
                    }
                    else
                    {
                        endDt = new DateTime(y2, m2, clampedDay);
                    }
                }
            }
            else if (DateTime.TryParse(cleaned, out var dtParsed))
            {
                endDt = dtParsed;
                hasTime = dtParsed.TimeOfDay != TimeSpan.Zero && dtParsed.TimeOfDay != new TimeSpan(23, 59, 59);
            }

            if (!endDt.HasValue) return false;

            // Nếu có thành phần giờ:phút:giây thì so sánh chính xác với thời điểm hiện tại DateTime.Now
            // Nếu chỉ có ngày (không có giờ hoặc mốc 00:00:00 / 23:59:59) thì so sánh với hết ngày hôm nay (hoặc DateTime.Today)
            if (hasTime)
            {
                return endDt.Value < DateTime.Now;
            }

            return endDt.Value.Date < DateTime.Today;
    }

    public static bool IsWithinOneYear(string? startDate, string? timeName, string? endDate)
    {
        var today = DateTime.Today;
        var oneYearAgo = today.AddYears(-1);

        if (!string.IsNullOrWhiteSpace(startDate))
        {
            var cleaned = startDate.Trim();
            var parts = cleaned.Split(new[] { '/', '-', ' ', ':', '.' }, StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length >= 3 && parts[2].Length == 4 &&
                int.TryParse(parts[0], out var d) &&
                int.TryParse(parts[1], out var m) &&
                int.TryParse(parts[2], out var y))
            {
                if (y >= 1900 && y <= 2100 && m >= 1 && m <= 12 && d >= 1 && d <= 31)
                {
                    var dt = new DateTime(y, m, Math.Min(d, DateTime.DaysInMonth(y, m)));
                    return dt >= oneYearAgo;
                }
            }
            else if (parts.Length >= 3 && parts[0].Length == 4 &&
                     int.TryParse(parts[0], out var y2) &&
                     int.TryParse(parts[1], out var m2) &&
                     int.TryParse(parts[2], out var d2))
            {
                if (y2 >= 1900 && y2 <= 2100 && m2 >= 1 && m2 <= 12 && d2 >= 1 && d2 <= 31)
                {
                    var dt = new DateTime(y2, m2, Math.Min(d2, DateTime.DaysInMonth(y2, m2)));
                    return dt >= oneYearAgo;
                }
            }
            else if (DateTime.TryParse(cleaned, out var dtParsed))
            {
                return dtParsed.Date >= oneYearAgo;
            }
        }

        var raw = (timeName ?? "") + " " + (endDate ?? "");
        var match = Regex.Match(raw, @"\b(19\d\d|20\d\d)\b");
        if (match.Success && int.TryParse(match.Value, out var yMatch))
        {
            return yMatch >= (today.Year - 1);
        }

        return true;
    }

    public string DisplayDateColumn
    {
        get
        {
            if (IsTrackingCategory || IsApprovalCategory)
            {
                var isApproved = StateId == 4 || Status is "4" or "4.0" || DisplayStatusName.Contains("đã duyệt") || DisplayStatusName.Contains("phê duyệt");
                if (isApproved)
                {
                    return !string.IsNullOrWhiteSpace(ApprovedDate) ? ApprovedDate : EndDate;
                }
                if (IsExpired)
                {
                    return EndDate;
                }
                return string.Empty;
            }

            return EndDate;
        }
    }

    public long DateSortKey => CalculateDateSortKey(DisplayDateColumn);

    public static long CalculateDateSortKey(string? dateStr)
    {
        if (string.IsNullOrWhiteSpace(dateStr)) return 0;

        var cleaned = dateStr.Trim();
        var parts = cleaned.Split(new[] { '/', '-', ' ', ':', '.' }, StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length >= 3 && parts[2].Length == 4 &&
            int.TryParse(parts[0], out var d) &&
            int.TryParse(parts[1], out var m) &&
            int.TryParse(parts[2], out var y))
        {
            var h = (parts.Length >= 4 && int.TryParse(parts[3], out var hour)) ? hour : 0;
            var min = (parts.Length >= 5 && int.TryParse(parts[4], out var minute)) ? minute : 0;
            var s = (parts.Length >= 6 && int.TryParse(parts[5], out var sec)) ? sec : 0;
            return (y * 10000L + m * 100L + d) * 1000000L + (h * 10000L + min * 100L + s);
        }

        if (parts.Length >= 3 && parts[0].Length == 4 &&
            int.TryParse(parts[0], out var y2) &&
            int.TryParse(parts[1], out var m2) &&
            int.TryParse(parts[2], out var d2))
        {
            var h = (parts.Length >= 4 && int.TryParse(parts[3], out var hour)) ? hour : 0;
            var min = (parts.Length >= 5 && int.TryParse(parts[4], out var minute)) ? minute : 0;
            var s = (parts.Length >= 6 && int.TryParse(parts[5], out var sec)) ? sec : 0;
            return (y2 * 10000L + m2 * 100L + d2) * 1000000L + (h * 10000L + min * 100L + s);
        }

        if (DateTime.TryParse(cleaned, out var dt))
        {
            return (dt.Year * 10000L + dt.Month * 100L + dt.Day) * 1000000L +
                   (dt.Hour * 10000L + dt.Minute * 100L + dt.Second);
        }

        return 0;
    }

    public long PeriodSortKey => CalculatePeriodSortKey(TimeName, StartDate, EndDate);

    public static long CalculatePeriodSortKey(string? timeName, string? startDate, string? endDate)
    {
        var raw = (timeName ?? "").Trim().ToLower();
        int year = 0;

        var yearMatch = Regex.Match(raw, @"\b(19\d\d|20\d\d)\b");
        if (yearMatch.Success && int.TryParse(yearMatch.Value, out var y))
        {
            year = y;
        }
        else if (!string.IsNullOrWhiteSpace(endDate))
        {
            var endYearMatch = Regex.Match(endDate, @"\b(19\d\d|20\d\d)\b");
            if (endYearMatch.Success && int.TryParse(endYearMatch.Value, out var ey))
            {
                year = ey;
            }
        }
        else if (!string.IsNullOrWhiteSpace(startDate))
        {
            var startYearMatch = Regex.Match(startDate, @"\b(19\d\d|20\d\d)\b");
            if (startYearMatch.Success && int.TryParse(startYearMatch.Value, out var sy))
            {
                year = sy;
            }
        }

        if (year == 0) year = 2000;

        long subKey = 0;

        var monthMatch = Regex.Match(raw, @"(?:tháng|thang|t)\s*0?(\d+)");
        if (monthMatch.Success && int.TryParse(monthMatch.Groups[1].Value, out var m))
        {
            subKey = 1000 + m * 100;
        }
        else if (Regex.IsMatch(raw, @"(?:quý|quy|q)\s*([1-4])"))
        {
            var qMatch = Regex.Match(raw, @"(?:quý|quy|q)\s*([1-4])");
            if (int.TryParse(qMatch.Groups[1].Value, out var q))
            {
                subKey = 3000 + q * 250;
            }
        }
        else if (raw.Contains("6 tháng") || raw.Contains("6thang") || raw.Contains("bán niên"))
        {
            if (raw.Contains("cuối") || raw.Contains("cuoi"))
                subKey = 5200;
            else
                subKey = 5100;
        }
        else if (raw.Contains("9 tháng") || raw.Contains("9thang"))
        {
            subKey = 6000;
        }
        else if (Regex.IsMatch(raw, @"(?:tuần|tuan)\s*0?(\d+)"))
        {
            var wMatch = Regex.Match(raw, @"(?:tuần|tuan)\s*0?(\d+)");
            if (int.TryParse(wMatch.Groups[1].Value, out var w))
            {
                subKey = 500 + w * 10;
            }
        }
        else if (Regex.IsMatch(raw, @"(?:ngày|ngay)\s*0?(\d+)"))
        {
            var dMatch = Regex.Match(raw, @"(?:ngày|ngay)\s*0?(\d+)");
            if (int.TryParse(dMatch.Groups[1].Value, out var d))
            {
                subKey = 100 + d;
            }
        }
        else if (raw.Contains("năm") || raw.Contains("nam"))
        {
            subKey = 8000;
        }
        else
        {
            subKey = 9000;
        }

        return (long)year * 100000 + subKey;
    }

    public bool IsInputCategory => Category == ReportCategoryType.Input;
    public bool IsSubmitCategory => Category == ReportCategoryType.Submit;
    public bool IsTrackingCategory => Category == ReportCategoryType.Tracking;
    public bool IsApprovalCategory => Category == ReportCategoryType.Approval;
    public bool IsAggregateCategory => Category == ReportCategoryType.Aggregate;

    public bool CanEdit => IsInputCategory || IsAggregateCategory;
    public bool HasRejectionReason => IsInputCategory && (StateId is 8 or 5 or 9 || Status is "8" or "5" or "9" || !string.IsNullOrWhiteSpace(Note) || DisplayStatusName.Contains("từ chối") || DisplayStatusName.Contains("trả lại"));
    public bool CanSubmitView => IsSubmitCategory;
    public bool CanSendReport => IsSubmitCategory;
    public bool CanSubmitReject => IsSubmitCategory;
    public bool HasSubmitOpinion => IsSubmitCategory && (!string.IsNullOrWhiteSpace(SubmitOpinion) || !string.IsNullOrWhiteSpace(Note));
    public bool IsExpiredReport => IsTrackingCategory && DisplayStatusName.Contains("hết hạn");
    public bool CanTrackingView => IsTrackingCategory;
    public bool CanRequestCorrection => IsTrackingCategory &&
        (StateId == 3 || StateId == 4 || Status is "3" or "3.0" or "4" or "4.0" || DisplayStatusName.ToLower().Contains("đã gửi") || DisplayStatusName.ToLower().Contains("đã duyệt") || DisplayStatusName.ToLower().Contains("phê duyệt")) &&
        CorrectionReq != 1;
    public bool CanApprovalView => IsApprovalCategory;
    public bool CanApprovalApprove => IsApprovalCategory && (StateId == 3 || Status is "3" or "3.0" || DisplayStatusName.Contains("đã gửi"));
    public bool CanApprovalApproveCorrection => IsApprovalCategory && (StateId == 4 || Status is "4" or "4.0" || DisplayStatusName.Contains("đã duyệt")) && CorrectionReq > 0;
    public bool CanApprovalReject => IsApprovalCategory;

    public void NotifyStatusChanged()
    {
        OnPropertyChanged(nameof(Category));
        OnPropertyChanged(nameof(IsInputCategory));
        OnPropertyChanged(nameof(IsSubmitCategory));
        OnPropertyChanged(nameof(IsTrackingCategory));
        OnPropertyChanged(nameof(IsApprovalCategory));
        OnPropertyChanged(nameof(IsAggregateCategory));
        OnPropertyChanged(nameof(StateId));
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(StatusName));
        OnPropertyChanged(nameof(CorrectionReq));
        OnPropertyChanged(nameof(DisplayStatusName));
        OnPropertyChanged(nameof(DisplayDateColumn));
        OnPropertyChanged(nameof(DateSortKey));
        OnPropertyChanged(nameof(StatusBadgeBackground));
        OnPropertyChanged(nameof(StatusBadgeForeground));
        OnPropertyChanged(nameof(StatusBadgeBorder));
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(CanSubmitView));
        OnPropertyChanged(nameof(CanSendReport));
        OnPropertyChanged(nameof(CanSubmitReject));
        OnPropertyChanged(nameof(HasSubmitOpinion));
        OnPropertyChanged(nameof(CanApprovalApprove));
        OnPropertyChanged(nameof(CanApprovalApproveCorrection));
        OnPropertyChanged(nameof(CanApprovalReject));
        OnPropertyChanged(nameof(CanRequestCorrection));
        OnPropertyChanged(nameof(HasRejectionReason));
    }

    private string ResolveStatusName()
    {
        if (IsTrackingCategory)
        {
            var isApproved = StateId == 4 || Status is "4" or "4.0" || (StatusName?.ToLowerInvariant().Contains("đã duyệt") ?? false) || (StatusName?.ToLowerInvariant().Contains("phe duyet") ?? false);
            if (!isApproved && IsExpired)
            {
                return "Báo cáo đã hết hạn";
            }
        }

        var nameToCheck = (!string.IsNullOrWhiteSpace(StatusName) && !StatusName.Equals("null", StringComparison.OrdinalIgnoreCase))
            ? StatusName.Trim()
            : (Status?.Trim() ?? string.Empty);

        if (string.IsNullOrWhiteSpace(nameToCheck) || nameToCheck.Equals("null", StringComparison.OrdinalIgnoreCase))
            return "Đang nhập liệu";

        var sLower = nameToCheck.ToLowerInvariant();

        if (nameToCheck is "1" or "1.0" || sLower.Contains("đã giao") || sLower.Contains("da giao"))
            return "Đã giao";

        if (nameToCheck is "7" or "7.0" || sLower.Contains("đang nhập") || sLower.Contains("dang nhập") || sLower.Contains("dang nhap") || sLower.Contains("tổng hợp") || sLower.Contains("tong hop"))
        {
            if (sLower.Contains("tổng hợp") || sLower.Contains("tong hop"))
                return "Đang nhập liệu, tổng hợp";
            return "Đang nhập liệu";
        }

        if (nameToCheck is "2" or "2.0" || sLower.Contains("đã trình") || sLower.Contains("da trinh") || sLower.Contains("trình lãnh đạo"))
            return "Đã trình lãnh đạo";

        if (nameToCheck is "3" or "3.0" || sLower.Contains("đã gửi") || sLower.Contains("da gui"))
            return "Báo cáo đã được gửi";

        if (nameToCheck is "4" or "4.0" || sLower.Contains("cấp đơn vị giao") || sLower.Contains("đã duyệt") || sLower.Contains("da duyet") || sLower.Contains("phê duyệt") || sLower.Contains("phe duyet"))
            return "Báo cáo đã được duyệt";

        if (nameToCheck is "8" or "8.0" || sLower.Contains("từ chối cấp đơn vị"))
            return "Báo cáo bị từ chối cấp đơn vị";

        if (nameToCheck is "5" or "5.0" || nameToCheck is "9" or "9.0" || sLower.Contains("nhập lại") || sLower.Contains("nhap lai") || sLower.Contains("từ chối") || sLower.Contains("tu choi") || sLower.Contains("trả lại") || sLower.Contains("tra lai"))
            return "Báo cáo bị từ chối cấp đơn vị";

        if (nameToCheck is "6" or "6.0" || sLower.Contains("đính chính") || sLower.Contains("dinh chinh"))
            return "Báo cáo cần đính chính";

        if (sLower.Contains("hết hạn") || sLower.Contains("het han"))
            return "Báo cáo đã hết hạn";

        if (nameToCheck.StartsWith("Dang ", StringComparison.OrdinalIgnoreCase))
            return "Đang " + nameToCheck.Substring(5);

        return nameToCheck;
    }

    public string StatusBadgeBackground => ResolveStatusBadgeColors().Background;
    public string StatusBadgeForeground => ResolveStatusBadgeColors().Foreground;
    public string StatusBadgeBorder => ResolveStatusBadgeColors().Border;

    private (string Background, string Foreground, string Border) ResolveStatusBadgeColors()
    {
        var name = DisplayStatusName.ToLowerInvariant();

        if (name.Contains("hết hạn") || name.Contains("het han") ||
            StateId is 8 or 5 or 9 or 6 || Status is "8" or "8.0" or "5" or "5.0" or "9" or "9.0" or "6" or "6.0" ||
            name.Contains("từ chối") || name.Contains("trả lại") || name.Contains("đính chính") || name.Contains("nhập lại") ||
            name.Contains("tu choi") || name.Contains("tra lai") || name.Contains("dinh chinh"))
            return ("#FEE2E2", "#DC2626", "#FECACA");

        if (StateId == 4 || Status is "4" or "4.0" || name.Contains("đã duyệt") || name.Contains("phê duyệt") || name.Contains("da duyet") || name.Contains("phe duyet"))
            return ("#DCFCE7", "#15803D", "#86EFAC");

        if (StateId == 3 || Status is "3" or "3.0" || name.Contains("đã gửi") || name.Contains("da gui"))
            return ("#FEF3C7", "#B45309", "#FDE68A");

        if (StateId == 2 || Status is "2" or "2.0" || name.Contains("trình") || name.Contains("trinh"))
            return ("#EFF6FF", "#1E40AF", "#BFDBFE");

        if (name.Contains("đã giao") || name.Contains("da giao"))
            return ("#E0F2FE", "#0369A1", "#BAE6FD");

        if (name.Contains("nhập") || name.Contains("nhap") || name.Contains("tổng hợp") || name.Contains("tong hop"))
            return ("#EEF2FF", "#4338CA", "#C7D2FE");

        return ("#F1F5F9", "#475569", "#CBD5E1");
    }
}
