using System;
using System.Text.Json.Serialization;

namespace VSR.Models;

public class NotificationItem
{
    [JsonPropertyName("ID")]
    public object? Id { get; set; }

    [JsonPropertyName("MSG_ID")]
    public object? MsgId { get; set; }

    [JsonPropertyName("OBJ_ID")]
    public object? ObjId { get; set; }

    [JsonPropertyName("INPUT_GRANT_ID")]
    public object? InputGrantId { get; set; }

    [JsonPropertyName("FULL_NAME")]
    public string? FullName { get; set; }

    [JsonPropertyName("ORG_NAME")]
    public string? OrgName { get; set; }

    [JsonPropertyName("OBJ_NAME")]
    public string? ObjName { get; set; }

    [JsonPropertyName("ACTION_NAME")]
    public string? ActionName { get; set; }

    [JsonPropertyName("SND_HOUR")]
    public string? SndHour { get; set; }

    [JsonPropertyName("SND_DT")]
    public string? SndDt { get; set; }

    [JsonPropertyName("SND_DT_CP")]
    public string? SndDtCp { get; set; }

    [JsonPropertyName("TIME_NAME")]
    public string? TimeName { get; set; }

    [JsonPropertyName("MSG_STATUS")]
    public object? MsgStatus { get; set; }

    [JsonPropertyName("STATE_ID")]
    public object? StateId { get; set; }

    [JsonPropertyName("OBJ_TYPE")]
    public object? ObjType { get; set; }

    [JsonPropertyName("ACTION")]
    public object? Action { get; set; }

    [JsonPropertyName("USERGROUP_ROLE")]
    public object? UserGroupRole { get; set; }

    public string MsgIdString
    {
        get
        {
            if (MsgId is System.Text.Json.JsonElement je)
            {
                if (je.ValueKind == System.Text.Json.JsonValueKind.Number)
                {
                    if (je.TryGetInt64(out var l)) return l.ToString();
                    if (je.TryGetDouble(out var d)) return ((long)Math.Round(d)).ToString();
                    return je.GetRawText().Split('.')[0].Trim();
                }
                if (je.ValueKind == System.Text.Json.JsonValueKind.String)
                {
                    var s = je.GetString() ?? string.Empty;
                    return s.Contains('.') ? s.Split('.')[0].Trim() : s.Trim();
                }
                return je.ToString().Split('.')[0].Trim();
            }
            if (MsgId is double dVal) return ((long)Math.Round(dVal)).ToString();
            if (MsgId is float fVal) return ((long)Math.Round(fVal)).ToString();
            if (MsgId is decimal decVal) return ((long)Math.Round(decVal)).ToString();
            if (MsgId is long lVal) return lVal.ToString();
            if (MsgId is int iVal) return iVal.ToString();
            var raw = MsgId?.ToString() ?? string.Empty;
            return raw.Contains('.') ? raw.Split('.')[0].Trim() : raw.Trim();
        }
    }

    public string IdString
    {
        get
        {
            if (Id is System.Text.Json.JsonElement je)
            {
                if (je.ValueKind == System.Text.Json.JsonValueKind.Number)
                {
                    if (je.TryGetInt64(out var l)) return l.ToString();
                    if (je.TryGetDouble(out var d)) return ((long)Math.Round(d)).ToString();
                    return je.GetRawText().Split('.')[0].Trim();
                }
                if (je.ValueKind == System.Text.Json.JsonValueKind.String)
                {
                    var s = je.GetString() ?? string.Empty;
                    return s.Contains('.') ? s.Split('.')[0].Trim() : s.Trim();
                }
                return je.ToString().Split('.')[0].Trim();
            }
            if (Id is double dVal) return ((long)Math.Round(dVal)).ToString();
            if (Id is float fVal) return ((long)Math.Round(fVal)).ToString();
            if (Id is decimal decVal) return ((long)Math.Round(decVal)).ToString();
            if (Id is long lVal) return lVal.ToString();
            if (Id is int iVal) return iVal.ToString();
            var raw = Id?.ToString() ?? string.Empty;
            return raw.Contains('.') ? raw.Split('.')[0].Trim() : raw.Trim();
        }
    }

    public int? StateIdNumber
    {
        get
        {
            if (StateId is System.Text.Json.JsonElement je)
            {
                if (je.ValueKind == System.Text.Json.JsonValueKind.Number && je.TryGetInt32(out var n)) return n;
                if (je.ValueKind == System.Text.Json.JsonValueKind.String && int.TryParse(je.GetString(), out var s)) return s;
            }
            if (StateId is int i) return i;
            if (StateId is long l) return (int)l;
            if (StateId is double d) return (int)d;
            if (int.TryParse(StateId?.ToString()?.Split('.')[0].Trim(), out var parsed)) return parsed;
            return null;
        }
    }

    public int? ActionNumber
    {
        get
        {
            if (Action is System.Text.Json.JsonElement je)
            {
                if (je.ValueKind == System.Text.Json.JsonValueKind.Number && je.TryGetInt32(out var n)) return n;
                if (je.ValueKind == System.Text.Json.JsonValueKind.String && int.TryParse(je.GetString(), out var s)) return s;
            }
            if (Action is int i) return i;
            if (Action is long l) return (int)l;
            if (Action is double d) return (int)d;
            if (int.TryParse(Action?.ToString()?.Split('.')[0].Trim(), out var parsed)) return parsed;
            return null;
        }
    }

    public bool IsUnread
    {
        get
        {
            var raw = MsgStatus?.ToString() ?? string.Empty;
            var s = raw.Contains('.') ? raw.Split('.')[0].Trim() : raw.Trim();
            return s == "1";
        }
    }

    public bool IsCancelledAssignment
    {
        get
        {
            var act = (ActionName ?? "").ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(act))
            {
                act = (NotificationSentence ?? "").ToLowerInvariant();
            }
            return act.Contains("hủy") || act.Contains("huy");
        }
    }

    /// <summary>
    /// Thông báo do đơn vị cấp dưới gửi lên để xin đính chính số liệu.
    /// Không bao gồm thông báo kết quả duyệt/từ chối yêu cầu đính chính.
    /// </summary>
    public bool IsCorrectionRequestNotification
    {
        get
        {
            var act = (ActionName ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(act))
                act = (NotificationSentence ?? string.Empty).Trim().ToLowerInvariant();

            var isDecision = act.Contains("được duyệt yêu cầu đính chính")
                || act.Contains("duyệt yêu cầu đính chính")
                || act.Contains("chấp nhận yêu cầu đính chính")
                || act.Contains("đồng ý đính chính")
                || act.Contains("từ chối yêu cầu đính chính")
                || act.Contains("không đồng ý đính chính");
            if (isDecision) return false;

            if (act.Contains("yêu cầu đính chính")
                || act.Contains("yêu cầu điều chỉnh")
                || act.Contains("xin đính chính")
                || act.Contains("đề nghị đính chính"))
                return true;

            return StateIdNumber == 9 || ActionNumber == 9;
        }
    }

    public string StatusDisplay => IsUnread ? "Chưa đọc" : "Đã đọc";
    public string StatusBadgeColor => IsUnread ? "#EA580C" : "#64748B";
    public string StatusBadgeBg => IsUnread ? "#FFF7ED" : "#F1F5F9";
    public string StatusDotColor => IsUnread ? "#EA580C" : "#CBD5E1";
    public string FontWeightName => IsUnread ? "Bold" : "SemiBold";
    public string CardBackground => IsUnread ? "#FFFDF5" : "#FFFFFF";
    public string CardBorderBrush => IsUnread ? "#FED7AA" : "#E2E8F0";

    public string ActionIcon
    {
        get
        {
            var act = ActionName?.ToLowerInvariant() ?? "";
            if (act.Contains("hủy")) return "❌";
            if (act.Contains("từ chối")) return "🚫";
            if (act.Contains("đính chính")) return "🔄";
            if (act.Contains("duyệt")) return "✅";
            if (act.Contains("gửi")) return "🚀";
            if (act.Contains("giao") || act.Contains("nhập")) return "📥";
            return "🔔";
        }
    }

    public string ActionBadgeBg
    {
        get
        {
            var act = ActionName?.ToLowerInvariant() ?? "";
            if (act.Contains("hủy") || act.Contains("từ chối")) return "#FEF2F2";
            if (act.Contains("đính chính")) return "#FFF7ED";
            if (act.Contains("duyệt")) return "#ECFDF5";
            if (act.Contains("gửi")) return "#F0FDF4";
            if (act.Contains("giao") || act.Contains("nhập")) return "#EFF6FF";
            return "#F1F5F9";
        }
    }

    public string ActionBadgeColor
    {
        get
        {
            var act = ActionName?.ToLowerInvariant() ?? "";
            if (act.Contains("hủy") || act.Contains("từ chối")) return "#DC2626";
            if (act.Contains("đính chính")) return "#EA580C";
            if (act.Contains("duyệt")) return "#059669";
            if (act.Contains("gửi")) return "#16A34A";
            if (act.Contains("giao") || act.Contains("nhập")) return "#2563EB";
            return "#475569";
        }
    }

    public string FormattedTime
    {
        get
        {
            var hour = SndHour?.Trim();
            var date = SndDt?.Trim();
            if (!string.IsNullOrEmpty(hour) && !string.IsNullOrEmpty(date))
                return $"{hour} ngày {date}";
            if (!string.IsNullOrEmpty(hour)) return hour;
            return date ?? string.Empty;
        }
    }

    public string PeriodDisplay => string.IsNullOrWhiteSpace(TimeName) ? string.Empty : $"Kỳ dữ liệu: {TimeName.Trim()}";

    public string SenderInfo
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(FullName) && !string.IsNullOrWhiteSpace(OrgName))
                return $"{FullName.Trim()} ({OrgName.Trim()})";
            if (!string.IsNullOrWhiteSpace(OrgName))
                return OrgName.Trim();
            return FullName?.Trim() ?? string.Empty;
        }
    }

    public string NotificationSentence
    {
        get
        {
            // Báo cáo {ObjName} đã được trình/đã gửi bởi {OrgName} vào lúc {SndHour} ngày {SndDt}.
            var obj = string.IsNullOrWhiteSpace(ObjName) ? "báo cáo" : ObjName.Trim();
            var action = string.IsNullOrWhiteSpace(ActionName) ? "đã được gửi" : ActionName.Trim().ToLowerInvariant();
            
            // Format action nicely: "đã được trình", "đã duyệt", "đã gửi", etc.
            if (!action.StartsWith("đã") && !action.StartsWith("được") && !action.StartsWith("yêu cầu"))
            {
                action = "đã " + action;
            }

            var sender = !string.IsNullOrWhiteSpace(OrgName) ? OrgName.Trim() : (FullName?.Trim() ?? "");
            var bySender = !string.IsNullOrWhiteSpace(sender) ? $" bởi {sender}" : "";

            var hour = SndHour?.Trim();
            var date = SndDt?.Trim();
            var timePart = "";
            if (!string.IsNullOrEmpty(hour) && !string.IsNullOrEmpty(date))
            {
                timePart = $" vào lúc {hour} ngày {date}";
            }
            else if (!string.IsNullOrEmpty(date))
            {
                timePart = $" vào ngày {date}";
            }
            else if (!string.IsNullOrEmpty(hour))
            {
                timePart = $" vào lúc {hour}";
            }

            return $"Báo cáo {obj} {action}{bySender}{timePart}.";
        }
    }

    public string SummaryText => NotificationSentence;

    /// <summary>
    /// Xác định mục (Tab 0 đến 4) mà thông báo này thuộc về:
    /// 0: Nhập báo cáo số liệu (Đang nhập & Trả lại, Yêu cầu nhập, Từ chối, Giao việc, Được duyệt yêu cầu đính chính để nhập lại)
    /// 1: Gửi báo cáo (Đã trình lãnh đạo & Đã duyệt nội bộ chờ gửi)
    /// 2: Trạng thái báo cáo đã gửi (Đã gửi cấp trên, Đã duyệt, Phê duyệt, Hết hạn)
    /// 3: Duyệt báo cáo (Chờ duyệt, Cần duyệt, Đơn vị cấp dưới đã gửi, Đơn vị cấp dưới có yêu cầu đính chính chờ duyệt)
    /// 4: Tổng hợp báo cáo (Tổng hợp số liệu mới)
    /// </summary>
    public int GetTargetCategoryIndex(AuthSession? session = null)
    {
        var act = (ActionName ?? "").ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(act))
        {
            act = (NotificationSentence ?? "").ToLowerInvariant();
        }

        // 0. Trường hợp HỦY / HỦY GIAO -> Không bỏ vào bất kỳ mục nào (trả về -1), không đánh dấu +mới
        if (act.Contains("hủy") || act.Contains("huy") || act.Contains("hủy giao") || act.Contains("huy giao"))
        {
            return -1;
        }

        // 1. Trường hợp đặc biệt quan trọng: ĐÍNH CHÍNH
        // 1.1. Cấp trên DUYỆT YÊU CẦU ĐÍNH CHÍNH (Ảnh 2)
        // -> Đơn vị cấp dưới được mở lại báo cáo để NHẬP LẠI SỐ LIỆU
        if (act.Contains("đã được duyệt yêu cầu đính chính") || 
            act.Contains("được duyệt yêu cầu đính chính") || 
            act.Contains("duyệt yêu cầu đính chính") ||
            act.Contains("chấp nhận yêu cầu đính chính") ||
            act.Contains("đồng ý đính chính"))
        {
            return ResolveInputOrAggregateCategory(session); // Mục 1: Nhập báo cáo số liệu (Tab 0) / Mục 5: Tổng hợp
        }

        // 1.2. Cấp dưới GỬI YÊU CẦU ĐÍNH CHÍNH lên cấp trên (Ảnh 1)
        // -> Cấp trên (đơn vị giao/duyệt) nhận thông báo để DUYỆT YÊU CẦU ĐÍNH CHÍNH
        if (act.Contains("yêu cầu đính chính") || 
            act.Contains("yêu cầu điều chỉnh") || 
            act.Contains("đã có yêu cầu đính chính") ||
            act.Contains("có yêu cầu đính chính") ||
            act.Contains("xin đính chính") ||
            act.Contains("đề nghị đính chính"))
        {
            return 3; // Mục 4: Duyệt báo cáo (Tab 3)
        }

        // 2. Kiểm tra theo STATE_ID chuẩn từ API
        var stateId = StateIdNumber;
        if (stateId.HasValue && stateId.Value > 0)
        {
            switch (stateId.Value)
            {
                case 1: // Đang nhập liệu
                case 5: // Bị từ chối
                case 8: // Bị từ chối cấp đơn vị
                    return ResolveInputOrAggregateCategory(session);

                case 9: // Yêu cầu đính chính
                    if (act.Contains("được duyệt") || act.Contains("duyệt"))
                        return ResolveInputOrAggregateCategory(session);
                    return 3; // Mục 4: Duyệt báo cáo

                case 2: // Đã trình lãnh đạo -> Gửi báo cáo
                    return 1; // Mục 2: Gửi báo cáo

                case 3: // Báo cáo đã gửi -> Duyệt báo cáo
                    return 3; // Mục 4: Duyệt báo cáo

                case 4: // Báo cáo đã được duyệt / phê duyệt -> Theo dõi trạng thái báo cáo
                    return 2; // Mục 3: Trạng thái báo cáo đã gửi
            }
        }

        // 3. Kiểm tra theo ACTION mã số từ API
        var actionNum = ActionNumber;
        if (actionNum.HasValue && actionNum.Value > 0)
        {
            switch (actionNum.Value)
            {
                case 1: // Giao việc / yêu cầu nhập liệu
                case 5: // Từ chối
                case 8:
                    return ResolveInputOrAggregateCategory(session);

                case 9: // Đính chính
                    if (act.Contains("được duyệt") || act.Contains("duyệt"))
                        return ResolveInputOrAggregateCategory(session);
                    return 3; // Mục 4: Duyệt báo cáo

                case 2: // Trình lãnh đạo -> Gửi báo cáo
                    return 1; // Mục 2: Gửi báo cáo

                case 3: // Đã gửi -> Duyệt báo cáo
                    return 3; // Mục 4: Duyệt báo cáo

                case 4: // Duyệt báo cáo -> Theo dõi trạng thái báo cáo
                    return 2; // Mục 3: Trạng thái báo cáo đã gửi
            }
        }

        // 4. Fallback theo chuỗi ActionName / NotificationSentence
        // Đã trình -> Gửi báo cáo
        if (act.Contains("trình"))
            return 1;

        // Đã gửi / Chờ duyệt / Cần duyệt -> Duyệt báo cáo
        if (act.Contains("gửi") || act.Contains("chờ duyệt") || act.Contains("cần duyệt") || act.Contains("yêu cầu duyệt"))
            return 3;

        // Đã duyệt -> Theo dõi trạng thái báo cáo
        if (act.Contains("duyệt") || act.Contains("phê duyệt"))
            return 2;

        // Đã giao, Từ chối, Yêu cầu nhập liệu -> Nhập liệu hoặc Tổng hợp
        if (act.Contains("giao") || act.Contains("từ chối") || act.Contains("trả lại") || act.Contains("điều chỉnh") || act.Contains("nhập"))
        {
            return ResolveInputOrAggregateCategory(session);
        }

        return 2; // Mặc định chuyển về Mục 3: Trạng thái báo cáo đã gửi
    }

    private int ResolveInputOrAggregateCategory(AuthSession? session)
    {
        if (session != null)
        {
            if (session.Role == UserRole.Aggregate && !session.IsInputTabAllowed)
                return 4; // Mục 5: Tổng hợp báo cáo
            if (session.Role == UserRole.InputOnly && !session.IsAggregateTabAllowed)
                return 0; // Mục 1: Nhập báo cáo số liệu
        }

        var objNameLower = (ObjName ?? "").ToLowerInvariant();
        if (objNameLower.Contains("tổng hợp") || objNameLower.Contains("tong hop") || ObjType?.ToString() == "2")
        {
            return 4; // Mục 5: Tổng hợp báo cáo
        }

        return 0; // Mục 1: Nhập báo cáo số liệu
    }
}
