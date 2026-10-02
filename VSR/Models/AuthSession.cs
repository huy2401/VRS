namespace VSR.Models;

public enum UserRole
{
    InputOnly,     // Tài khoản nhập số liệu: Nhập dữ liệu, Gửi báo cáo, Theo dõi báo cáo
    SubmitOnly,    // Tài khoản gửi báo cáo: Gửi báo cáo, Theo dõi báo cáo
    Aggregate,     // Tài khoản tổng hợp: Gửi báo cáo, Theo dõi báo cáo, Tổng hợp báo cáo, Duyệt báo cáo
    Admin          // Toàn quyền
}

public class AuthSession
{
    public string Username { get; set; } = string.Empty;
    public string UnitName { get; set; } = string.Empty;
    public string CookieString { get; set; } = string.Empty;
    public string Uuid { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string OrgId { get; set; } = string.Empty;
    public string OrgType { get; set; } = "7";
    public string TenantId { get; set; } = "85";
    public string ApiUrl { get; set; } = "https://baocao.hatinh.gov.vn/ioc/RestService";
    public bool IsAuthenticated => !string.IsNullOrEmpty(CookieString) && !string.IsNullOrEmpty(Uuid);

    public UserRole Role => ResolveRole(Username, OrgType);

    public bool IsInputTabAllowed => Role is UserRole.InputOnly or UserRole.Admin;
    public bool IsSubmitTabAllowed => true; // Tất cả các loại tài khoản đều có Gửi báo cáo
    public bool IsTrackingTabAllowed => true; // Tất cả các loại tài khoản đều có Theo dõi báo cáo
    public bool IsApprovalTabAllowed => Role is UserRole.Aggregate or UserRole.Admin;
    public bool IsAggregateTabAllowed => Role is UserRole.Aggregate or UserRole.Admin;

    public static UserRole ResolveRole(string? username, string? orgType)
    {
        var u = (username ?? "").ToLowerInvariant().Trim();
        if (u == "admin" || u.StartsWith("admin.") || u.EndsWith(".admin") || u.Contains("admin"))
        {
            return UserRole.Admin;
        }
        if (u.Contains("tonghop") || u.Contains("tong_hop") || u.Contains("tong.hop"))
        {
            return UserRole.Aggregate;
        }
        if (u.Contains("guibaocao") || u.Contains("gui_baocao") || u.Contains(".gui") || u.Contains("lanhdao") || u.Contains("lanh_dao") || u.Contains(".ld"))
        {
            return UserRole.SubmitOnly;
        }
        if (u.Contains("nhapdulieu") || u.Contains("nhap_du_lieu") || u.Contains(".nhap") || u.Contains("input"))
        {
            return UserRole.InputOnly;
        }
        if (orgType == "2" || orgType == "0" || orgType == "1")
        {
            return UserRole.Aggregate;
        }
        return UserRole.InputOnly;
    }
}
