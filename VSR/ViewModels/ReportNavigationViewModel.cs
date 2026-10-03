namespace VSR.ViewModels;

public sealed class ReportNavigationViewModel : ViewModelBase
{
    private int _selectedIndex;
    public int SelectedIndex
    {
        get => _selectedIndex;
        internal set
        {
            if (SetProperty(ref _selectedIndex, value))
            {
                OnPropertyChanged(nameof(InputTabBackground));
                OnPropertyChanged(nameof(InputTabBorderBrush));
                OnPropertyChanged(nameof(InputTabBorderThickness));
                OnPropertyChanged(nameof(InputTabForeground));
                OnPropertyChanged(nameof(InputTabFontWeight));
                OnPropertyChanged(nameof(InputTabSubForeground));
                OnPropertyChanged(nameof(InputTabBadgeBackground));
                OnPropertyChanged(nameof(InputTabBadgeBorder));
                OnPropertyChanged(nameof(InputTabBadgeForeground));
                OnPropertyChanged(nameof(SubmitTabBackground));
                OnPropertyChanged(nameof(SubmitTabBorderBrush));
                OnPropertyChanged(nameof(SubmitTabBorderThickness));
                OnPropertyChanged(nameof(SubmitTabForeground));
                OnPropertyChanged(nameof(SubmitTabFontWeight));
                OnPropertyChanged(nameof(SubmitTabSubForeground));
                OnPropertyChanged(nameof(SubmitTabBadgeBackground));
                OnPropertyChanged(nameof(SubmitTabBadgeBorder));
                OnPropertyChanged(nameof(SubmitTabBadgeForeground));
                OnPropertyChanged(nameof(TrackingTabBackground));
                OnPropertyChanged(nameof(TrackingTabBorderBrush));
                OnPropertyChanged(nameof(TrackingTabBorderThickness));
                OnPropertyChanged(nameof(TrackingTabForeground));
                OnPropertyChanged(nameof(TrackingTabFontWeight));
                OnPropertyChanged(nameof(TrackingTabSubForeground));
                OnPropertyChanged(nameof(TrackingTabBadgeBackground));
                OnPropertyChanged(nameof(TrackingTabBadgeBorder));
                OnPropertyChanged(nameof(TrackingTabBadgeForeground));
                OnPropertyChanged(nameof(ApprovalTabBackground));
                OnPropertyChanged(nameof(ApprovalTabBorderBrush));
                OnPropertyChanged(nameof(ApprovalTabBorderThickness));
                OnPropertyChanged(nameof(ApprovalTabForeground));
                OnPropertyChanged(nameof(ApprovalTabFontWeight));
                OnPropertyChanged(nameof(ApprovalTabSubForeground));
                OnPropertyChanged(nameof(ApprovalTabBadgeBackground));
                OnPropertyChanged(nameof(ApprovalTabBadgeBorder));
                OnPropertyChanged(nameof(ApprovalTabBadgeForeground));
                OnPropertyChanged(nameof(AggregateTabBackground));
                OnPropertyChanged(nameof(AggregateTabBorderBrush));
                OnPropertyChanged(nameof(AggregateTabBorderThickness));
                OnPropertyChanged(nameof(AggregateTabForeground));
                OnPropertyChanged(nameof(AggregateTabFontWeight));
                OnPropertyChanged(nameof(AggregateTabSubForeground));
                OnPropertyChanged(nameof(AggregateTabBadgeBackground));
                OnPropertyChanged(nameof(AggregateTabBadgeBorder));
                OnPropertyChanged(nameof(AggregateTabBadgeForeground));
                OnPropertyChanged(nameof(ExpiredTabBackground));
                OnPropertyChanged(nameof(ExpiredTabBorderBrush));
                OnPropertyChanged(nameof(ExpiredTabBorderThickness));
                OnPropertyChanged(nameof(ExpiredTabForeground));
                OnPropertyChanged(nameof(ExpiredTabFontWeight));
                OnPropertyChanged(nameof(ExpiredTabSubForeground));
                OnPropertyChanged(nameof(ExpiredTabBadgeBackground));
                OnPropertyChanged(nameof(ExpiredTabBadgeBorder));
                OnPropertyChanged(nameof(ExpiredTabBadgeForeground));
                OnPropertyChanged(nameof(CurrentTabTitle));
                OnPropertyChanged(nameof(CurrentTabDescription));
                OnPropertyChanged(nameof(CurrentTabBadgeBackground));
                OnPropertyChanged(nameof(CurrentTabBadgeForeground));
            }
        }
    }

    // Visual state for Tab 1 (Nhập báo cáo số liệu)
    public string InputTabBackground => (SelectedIndex == 0) ? "#FFF7ED" : "Transparent";
    public string InputTabBorderBrush => (SelectedIndex == 0) ? "#EA580C" : "#E2E8F0";
    public string InputTabBorderThickness => (SelectedIndex == 0) ? "1.5" : "1";
    public string InputTabForeground => (SelectedIndex == 0) ? "#C2410C" : "#334155";
    public string InputTabFontWeight => (SelectedIndex == 0) ? "Bold" : "Normal";
    public string InputTabSubForeground => (SelectedIndex == 0) ? "#EA580C" : "#94A3B8";
    public string InputTabBadgeBackground => (SelectedIndex == 0) ? "#FFEDD5" : "#F8FAFC";
    public string InputTabBadgeBorder => (SelectedIndex == 0) ? "#EA580C" : "#E2E8F0";
    public string InputTabBadgeForeground => (SelectedIndex == 0) ? "#9A3412" : "#64748B";

    // Visual state for Tab 2 (Gửi báo cáo)
    public string SubmitTabBackground => (SelectedIndex == 1) ? "#EFF6FF" : "Transparent";
    public string SubmitTabBorderBrush => (SelectedIndex == 1) ? "#2563EB" : "#E2E8F0";
    public string SubmitTabBorderThickness => (SelectedIndex == 1) ? "1.5" : "1";
    public string SubmitTabForeground => (SelectedIndex == 1) ? "#1E40AF" : "#334155";
    public string SubmitTabFontWeight => (SelectedIndex == 1) ? "Bold" : "Normal";
    public string SubmitTabSubForeground => (SelectedIndex == 1) ? "#2563EB" : "#94A3B8";
    public string SubmitTabBadgeBackground => (SelectedIndex == 1) ? "#DBEAFE" : "#F8FAFC";
    public string SubmitTabBadgeBorder => (SelectedIndex == 1) ? "#2563EB" : "#E2E8F0";
    public string SubmitTabBadgeForeground => (SelectedIndex == 1) ? "#1E3A8A" : "#64748B";

    // Visual state for Tab 3 (Theo dõi trạng thái báo cáo)
    public string TrackingTabBackground => (SelectedIndex == 2) ? "#F0FDF4" : "Transparent";
    public string TrackingTabBorderBrush => (SelectedIndex == 2) ? "#16A34A" : "#E2E8F0";
    public string TrackingTabBorderThickness => (SelectedIndex == 2) ? "1.5" : "1";
    public string TrackingTabForeground => (SelectedIndex == 2) ? "#15803D" : "#334155";
    public string TrackingTabFontWeight => (SelectedIndex == 2) ? "Bold" : "Normal";
    public string TrackingTabSubForeground => (SelectedIndex == 2) ? "#16A34A" : "#94A3B8";
    public string TrackingTabBadgeBackground => (SelectedIndex == 2) ? "#DCFCE7" : "#F8FAFC";
    public string TrackingTabBadgeBorder => (SelectedIndex == 2) ? "#16A34A" : "#E2E8F0";
    public string TrackingTabBadgeForeground => (SelectedIndex == 2) ? "#14532D" : "#64748B";

    // Visual state for Tab 4 (Duyệt báo cáo)
    public string ApprovalTabBackground => (SelectedIndex == 3) ? "#F5F3FF" : "Transparent";
    public string ApprovalTabBorderBrush => (SelectedIndex == 3) ? "#7C3AED" : "#E2E8F0";
    public string ApprovalTabBorderThickness => (SelectedIndex == 3) ? "1.5" : "1";
    public string ApprovalTabForeground => (SelectedIndex == 3) ? "#6D28D9" : "#334155";
    public string ApprovalTabFontWeight => (SelectedIndex == 3) ? "Bold" : "Normal";
    public string ApprovalTabSubForeground => (SelectedIndex == 3) ? "#7C3AED" : "#94A3B8";
    public string ApprovalTabBadgeBackground => (SelectedIndex == 3) ? "#EDE9FE" : "#F8FAFC";
    public string ApprovalTabBadgeBorder => (SelectedIndex == 3) ? "#7C3AED" : "#E2E8F0";
    public string ApprovalTabBadgeForeground => (SelectedIndex == 3) ? "#5B21B6" : "#64748B";

    // Visual state for Tab 5 (Tổng hợp báo cáo)
    public string AggregateTabBackground => (SelectedIndex == 4) ? "#FEF3C7" : "Transparent";
    public string AggregateTabBorderBrush => (SelectedIndex == 4) ? "#D97706" : "#E2E8F0";
    public string AggregateTabBorderThickness => (SelectedIndex == 4) ? "1.5" : "1";
    public string AggregateTabForeground => (SelectedIndex == 4) ? "#B45309" : "#334155";
    public string AggregateTabFontWeight => (SelectedIndex == 4) ? "Bold" : "Normal";
    public string AggregateTabSubForeground => (SelectedIndex == 4) ? "#D97706" : "#94A3B8";
    public string AggregateTabBadgeBackground => (SelectedIndex == 4) ? "#FDE68A" : "#F8FAFC";
    public string AggregateTabBadgeBorder => (SelectedIndex == 4) ? "#D97706" : "#E2E8F0";
    public string AggregateTabBadgeForeground => (SelectedIndex == 4) ? "#92400E" : "#64748B";

    // Visual state for Tab Báo cáo hết hạn (SelectedIndex == 5)
    public string ExpiredTabBackground => SelectedIndex == 5 ? "#FEF2F2" : "Transparent";
    public string ExpiredTabBorderBrush => SelectedIndex == 5 ? "#EF4444" : "#E2E8F0";
    public string ExpiredTabBorderThickness => SelectedIndex == 5 ? "1.5" : "1";
    public string ExpiredTabForeground => SelectedIndex == 5 ? "#B91C1C" : "#334155";
    public string ExpiredTabFontWeight => SelectedIndex == 5 ? "Bold" : "Normal";
    public string ExpiredTabSubForeground => SelectedIndex == 5 ? "#EF4444" : "#94A3B8";
    public string ExpiredTabBadgeBackground => SelectedIndex == 5 ? "#FEE2E2" : "#F8FAFC";
    public string ExpiredTabBadgeBorder => SelectedIndex == 5 ? "#EF4444" : "#E2E8F0";
    public string ExpiredTabBadgeForeground => SelectedIndex == 5 ? "#991B1B" : "#64748B";
    public string CurrentTabTitle => SelectedIndex switch
    {
        0 => "Danh sách nhập báo cáo số liệu",
        1 => "Danh sách gửi báo cáo",
        2 => "Danh sách trạng thái báo cáo đã gửi",
        3 => "Danh sách duyệt báo cáo",
        5 => "Danh sách báo cáo hết hạn",
        _ => "Danh sách tổng hợp báo cáo"
    };

    public string CurrentTabDescription => SelectedIndex switch
    {
        0 => "Bao gồm các báo cáo đang nhập liệu và bị từ chối / yêu cầu nhập lại",
        1 => "Bao gồm các báo cáo đã trình lãnh đạo và lãnh đạo đã phê duyệt",
        2 => "Bao gồm các báo cáo đã gửi và đã được duyệt",
        3 => "Bao gồm các báo cáo chờ duyệt (Đã gửi) và báo cáo đã được duyệt cấp đơn vị",
        5 => "Các báo cáo đã hết thời hạn nộp trên hệ thống IOC",
        _ => "Bao gồm các báo cáo tổng hợp số liệu từ các sở ban ngành"
    };

    public string CurrentTabBadgeBackground => SelectedIndex switch
    {
        0 => "#FFF7ED",
        1 => "#EFF6FF",
        2 => "#F0FDF4",
        3 => "#F5F3FF",
        _ => "#FEF3C7"
    };

    public string CurrentTabBadgeForeground => SelectedIndex switch
    {
        0 => "#C2410C",
        1 => "#1E40AF",
        2 => "#15803D",
        3 => "#6D28D9",
        _ => "#B45309"
    };

}

