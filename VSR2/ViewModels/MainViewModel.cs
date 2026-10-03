using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using VSR.Models;
using VSR.Services;
using VSR.Helpers;

namespace VSR.ViewModels;

public class MainViewModel : ViewModelBase
{
    public ReportNavigationViewModel Navigation { get; } = new();
    public ReportListViewModel ReportList { get; }
    public NotificationCenterViewModel NotificationCenter { get; }
    private void OnNotificationsChanged()
    {
        if (SelectedNavIndex == 2 && Session != null)
        {
            foreach (var item in NotificationCenter.Notifications.Where(n => n.IsUnread && n.GetTargetCategoryIndex(Session) == 2))
                if (!_trackingNewNotifsSnapshot.Any(n => n.MsgIdString == item.MsgIdString)) _trackingNewNotifsSnapshot.Add(item);
        }
        ApplyFilter();
        NotifyCountersChanged();
    }

    private readonly AuthService _authService;
    private readonly VSR.Services.ReportAggregationService _reportAggregationService = new();
    private readonly VSR.Services.ReportCatalogService _reportCatalogService = new();

    private bool _isLoggedIn;
    private AuthSession? _session;
    private bool _isLoadingReports;
    private string _statusMessage = string.Empty;

    // Navigation state: 0 = Nhập báo cáo số liệu, 1 = Gửi báo cáo
    private int _selectedNavIndex = 0;
    private CancellationTokenSource? _tabCts;

    // Unified Search & Filters
    private string _searchKeyword = string.Empty;
    private string? _selectedReportFilter = "Tất cả biểu mẫu báo cáo";
    private string _selectedPeriodFilter = "Tất cả kỳ";
    private string _selectedStatusFilter = "Tất cả trạng thái";
    private string _selectedOrgFilter = "Tất cả đơn vị báo cáo";

    public ObservableCollection<string> OrgFilters { get; } = new();
    public ObservableCollection<ReportItem> MobileReports { get; } = new();
    public ObservableCollection<MobileNavigationItem> MobileNavigationItems { get; } = new();

    private List<ReportItem> _allReports = new();
    private readonly UpdateService _updateService = new();

    public LoginViewModel LoginVM { get; }

    public string AppVersion => UpdateService.AppVersion;
    public string AppVersionDisplay => $"Phiên bản {UpdateService.AppVersion}";

    private bool _hasUpdate;
    public bool HasUpdate
    {
        get => _hasUpdate;
        set => SetProperty(ref _hasUpdate, value);
    }

    private string _updateMessage = string.Empty;
    public string UpdateMessage
    {
        get => _updateMessage;
        set => SetProperty(ref _updateMessage, value);
    }

    private string _updateDownloadUrl = string.Empty;
    public string UpdateDownloadUrl
    {
        get => _updateDownloadUrl;
        set => SetProperty(ref _updateDownloadUrl, value);
    }

    public bool IsLoggedIn
    {
        get => _isLoggedIn;
        set => SetProperty(ref _isLoggedIn, value);
    }

    public AuthSession? Session
    {
        get => _session;
        set
        {
            if (SetProperty(ref _session, value))
            {
                NotificationCenter.Reset();
                OnPropertyChanged(nameof(UserDisplayInfo));
                OnPropertyChanged(nameof(SessionDetails));
                OnPropertyChanged(nameof(IsInputTabVisible));
                OnPropertyChanged(nameof(IsSubmitTabVisible));
                OnPropertyChanged(nameof(IsTrackingTabVisible));
                OnPropertyChanged(nameof(IsApprovalTabVisible));
                OnPropertyChanged(nameof(IsAggregateTabVisible));
                RebuildMobileNavigationItems();
            }
        }
    }

    public bool IsInputTabVisible => Session?.IsInputTabAllowed ?? true;
    public bool IsSubmitTabVisible => Session?.IsSubmitTabAllowed ?? true;
    public bool IsTrackingTabVisible => Session?.IsTrackingTabAllowed ?? true;
    public bool IsApprovalTabVisible => Session?.IsApprovalTabAllowed ?? true;
    public bool IsAggregateTabVisible => Session?.IsAggregateTabAllowed ?? true;

    public string UserDisplayInfo => Session != null
        ? $"{Session.Username} (Org ID: {Session.OrgId}, User ID: {Session.UserId})"
        : "Chưa đăng nhập";

    public string SessionDetails => Session != null
        ? $"UUID: {Session.Uuid} | Tenant: {Session.TenantId} | {Session.ApiUrl}"
        : "";

    public bool IsLoadingReports
    {
        get => _isLoadingReports;
        set
        {
            if (SetProperty(ref _isLoadingReports, value))
            {
                OnPropertyChanged(nameof(IsEmptyStateVisible));
            }
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    public int SelectedNavIndex
    {
        get => _selectedNavIndex;
        set
        {
            if (SetProperty(ref _selectedNavIndex, value))
            {
                Navigation.SelectedIndex = value;
                OnPropertyChanged(nameof(IsInputTabSelected));
                OnPropertyChanged(nameof(IsSubmitTabSelected));
                OnPropertyChanged(nameof(IsTrackingTabSelected));
                OnPropertyChanged(nameof(IsApprovalTabSelected));
                OnPropertyChanged(nameof(IsAggregateTabSelected));
                OnPropertyChanged(nameof(IsSelectionColumnVisible));
                OnPropertyChanged(nameof(CanShowBatchAggregate));

                UpdateStatusFilterOptions();
                UpdateAvailableOrgNames();
                ApplyFilter();
                OnPropertyChanged(nameof(CanShowBatchApproveButton));
                OnPropertyChanged(nameof(CanShowBatchRejectButton));
                OnPropertyChanged(nameof(CanShowBatchCorrectionButton));
            }
        }
    }

    public bool IsInputTabSelected => SelectedNavIndex == 0;
    public bool IsSubmitTabSelected => SelectedNavIndex == 1;
    public bool IsTrackingTabSelected => SelectedNavIndex == 2;
    private int _expiredReportsCount;
    public int ExpiredReportsCount => _expiredReportsCount;
    public bool HasExpiredReports => ExpiredReportsCount > 0;
    private void SetExpiredCount(int count)
    {
        _expiredReportsCount = count;
        OnPropertyChanged(nameof(ExpiredReportsCount));
        OnPropertyChanged(nameof(HasExpiredReports));
        UpdateMobileNavigationBadges();
    }
    private async Task RefreshExpiredCountAsync()
    {
        var session = Session;
        if (session == null || !session.IsTrackingTabAllowed) return;
        var (reports, error) = await _reportCatalogService.GetReportsForTabAsync(session, 5);
        if (ReferenceEquals(Session, session) && string.IsNullOrEmpty(error))
            SetExpiredCount(reports.Count(r => r.IsExpiredReport));
    }
    public void SelectExpiredTab()
    {
        if (Session?.IsTrackingTabAllowed != true) return;
        if (SelectedNavIndex == 5 && !IsLoadingReports) return;
        SelectedNavIndex = 5;
        _ = SwitchTabAndReloadAsync(5);
    }
    public bool IsApprovalTabSelected => SelectedNavIndex == 3;
    public bool IsAggregateTabSelected => SelectedNavIndex == 4;
    public bool IsSelectionColumnVisible => SelectedNavIndex == 5 || IsInputTabSelected || IsSubmitTabSelected || IsTrackingTabSelected || IsApprovalTabSelected || IsAggregateTabSelected;
    public bool CanShowBatchAggregate => IsAggregateTabSelected;
    public bool CanShowBatchApproveButton => IsApprovalTabSelected && SelectedStatusFilter != "Báo cáo đã được duyệt";
    public bool CanShowBatchRejectButton => IsApprovalTabSelected && SelectedStatusFilter == "Báo cáo đã được duyệt";
    public bool CanShowBatchCorrectionButton => IsApprovalTabSelected && SelectedStatusFilter != "Báo cáo đã được duyệt";

    private double _firstColumnWidth = 50;
    public double FirstColumnWidth
    {
        get => _firstColumnWidth;
        set => SetProperty(ref _firstColumnWidth, value);
    }

    private int _threadCount = 3;
    public int ThreadCount
    {
        get => _threadCount;
        set => SetProperty(ref _threadCount, Math.Max(1, Math.Min(20, value)));
    }

    private bool _isBatchAggregating;
    public bool IsBatchAggregating
    {
        get => _isBatchAggregating;
        set => SetProperty(ref _isBatchAggregating, value);
    }

    private double _batchProgress;
    public double BatchProgress
    {
        get => _batchProgress;
        set => SetProperty(ref _batchProgress, value);
    }

    private string _batchProgressText = string.Empty;
    public string BatchProgressText
    {
        get => _batchProgressText;
        set => SetProperty(ref _batchProgressText, value);
    }

    /// <summary>
    /// Từ khóa tìm kiếm trong dropdown (gõ vào ô search thứ 2 để lọc danh sách)
    /// </summary>
    public string SearchKeyword
    {
        get => _searchKeyword;
        set
        {
            if (SetProperty(ref _searchKeyword, value))
            {
                UpdateFilteredReportNames();
                ApplyFilter();
            }
        }
    }

    /// <summary>
    /// Biểu mẫu báo cáo được chọn (ô trên cùng)
    /// </summary>
    public string? SelectedReportFilter
    {
        get => _selectedReportFilter;
        set
        {
            if (SetProperty(ref _selectedReportFilter, value))
            {
                OnPropertyChanged(nameof(SelectedReportDisplay));
                ApplyFilter();
            }
        }
    }

    public string SelectedReportDisplay => !string.IsNullOrWhiteSpace(SelectedReportFilter)
        ? SelectedReportFilter
        : "Tất cả biểu mẫu báo cáo";

    public string FilterText
    {
        get => _searchKeyword;
        set => SearchKeyword = value;
    }

    public string SelectedPeriodFilter
    {
        get => _selectedPeriodFilter;
        set
        {
            if (SetProperty(ref _selectedPeriodFilter, value))
            {
                ApplyFilter();
            }
        }
    }

    public string SelectedOrgFilter
    {
        get => _selectedOrgFilter;
        set
        {
            if (SetProperty(ref _selectedOrgFilter, value))
            {
                ApplyFilter();
            }
        }
    }

    private bool _hasLoadedApprovalApprovedReports;

    public string SelectedStatusFilter
    {
        get => _selectedStatusFilter;
        set
        {
            if (SetProperty(ref _selectedStatusFilter, value))
            {
                OnPropertyChanged(nameof(CanShowBatchApproveButton));
                OnPropertyChanged(nameof(CanShowBatchRejectButton));
                OnPropertyChanged(nameof(CanShowBatchCorrectionButton));

                if (value == "Báo cáo đã được duyệt")
                {
                    ReportList.ExpandedGroups.Clear();
                    ReportList.CollapsedGroups.Clear();
                }

                if (SelectedNavIndex == 3 && value == "Báo cáo đã được duyệt" && !_hasLoadedApprovalApprovedReports)
                {
                    _ = LoadApprovedApprovalReportsAsync();
                }
                else
                {
                    ApplyFilter();
                }
            }
        }
    }

    public async Task LoadApprovedApprovalReportsAsync()
    {
        if (_hasLoadedApprovalApprovedReports || Session == null || !Session.IsAuthenticated) return;

        IsLoadingReports = true;
        StatusMessage = "Đang tải danh sách báo cáo đã được duyệt...";

        var (reports, error) = await _reportCatalogService.FetchApprovalReportsAsync(Session, includeApproved: true);

        IsLoadingReports = false;

        if (string.IsNullOrEmpty(error))
        {
            _hasLoadedApprovalApprovedReports = true;

            // Thêm các báo cáo đã duyệt vào _allReports
            var existingKeys = new HashSet<string>(_allReports.Where(r => r.IsApprovalCategory).Select(r => $"{r.InputGrantId}_{r.ObjId}_{r.TimeId}_{r.TargetOrgId}"));

            foreach (var r in reports.Where(r => r.StateId == 4))
            {
                var key = $"{r.InputGrantId}_{r.ObjId}_{r.TimeId}_{r.TargetOrgId}";
                if (!existingKeys.Contains(key))
                {
                    _allReports.Add(r);
                    existingKeys.Add(key);
                }
            }

            StatusMessage = $"Đã tải danh sách báo cáo đã duyệt ({reports.Count(r => r.StateId == 4)} báo cáo).";
            UpdateAvailableReportNames();
            UpdateAvailableOrgNames();
            ApplyFilter();
        }
        else
        {
            StatusMessage = $"Lỗi tải báo cáo đã duyệt: {error}";
            ApplyFilter();
        }
    }

    public ObservableCollection<string> AvailableReportNames { get; } = new();
    public ObservableCollection<string> FilteredReportNames { get; } = new();
    public ObservableCollection<string> PeriodFilters { get; } = new();
    public ObservableCollection<string> StatusFilters { get; } = new();

    private readonly List<NotificationItem> _trackingNewNotifsSnapshot = new();
    private int _lastFilteredActualReportsCount = 0;

    public int TotalCount => _allReports.Count;
    public int FilteredCount => _lastFilteredActualReportsCount;
    public bool IsEmptyStateVisible => FilteredCount == 0 && !IsLoadingReports;
    private bool _reportSessionExpired;
    public string EmptyStateTitle => _reportSessionExpired
        ? "Có thể đã hết phiên đăng nhập."
        : "Không tìm thấy báo cáo nào phù hợp";
    public string EmptyStateDescription => _reportSessionExpired
        ? "Vui lòng thử đăng xuất và đăng nhập lại."
        : "Thử chọn biểu mẫu khác, đơn vị hoặc đổi bộ lọc kỳ / trạng thái.";

    private void SetReportSessionExpired(bool expired)
    {
        _reportSessionExpired = expired;
        OnPropertyChanged(nameof(EmptyStateTitle));
        OnPropertyChanged(nameof(EmptyStateDescription));
    }

    /// <summary>
    /// Đếm số lượng thông báo chưa đọc liên quan đến mục (Tab)
    /// </summary>
    public int GetUnreadNotificationCountForCategory(int categoryIndex)
    {
        var unread = NotificationIdentity.LatestUnread(NotificationCenter.Notifications);
        if (unread.Count == 0) return 0;
        return unread.Count(n => n.GetTargetCategoryIndex(Session) == categoryIndex);
    }

    public int InputNotificationCount => GetUnreadNotificationCountForCategory(0);
    public int SubmitNotificationCount => GetUnreadNotificationCountForCategory(1);
    public int TrackingNotificationCount => GetUnreadNotificationCountForCategory(2);
    public int ApprovalNotificationCount => GetUnreadNotificationCountForCategory(3);
    public int AggregateNotificationCount => GetUnreadNotificationCountForCategory(4);

    // Chuyển số bên cạnh mục từ số lượng báo cáo bên trong sang số thông báo liên quan theo yêu cầu
    public int InputReportsCount => InputNotificationCount;
    public int SubmitReportsCount => SubmitNotificationCount;
    public int TrackingReportsCount => TrackingNotificationCount;
    public int ApprovalReportsCount => ApprovalNotificationCount;
    public int AggregateReportsCount => AggregateNotificationCount;

    // Các thuộc tính hiển thị huy hiệu "+n mới" bên cạnh các tab menu (nền đỏ, chữ trắng)
    public string InputTabBadgeText => InputReportsCount > 0 ? $"+{InputReportsCount} mới" : "";
    public bool HasInputTabBadge => InputReportsCount > 0;

    public string SubmitTabBadgeText => SubmitReportsCount > 0 ? $"+{SubmitReportsCount} mới" : "";
    public bool HasSubmitTabBadge => SubmitReportsCount > 0;

    public string TrackingTabBadgeText => TrackingReportsCount > 0 ? $"+{TrackingReportsCount} mới" : "";
    public bool HasTrackingTabBadge => TrackingReportsCount > 0;

    public string ApprovalTabBadgeText => ApprovalReportsCount > 0 ? $"+{ApprovalReportsCount} mới" : "";
    public bool HasApprovalTabBadge => ApprovalReportsCount > 0;

    public string AggregateTabBadgeText => AggregateReportsCount > 0 ? $"+{AggregateReportsCount} mới" : "";
    public bool HasAggregateTabBadge => AggregateReportsCount > 0;

    public int CurrentTabTotalCount => SelectedNavIndex switch
    {
        0 => InputReportsCount,
        1 => SubmitReportsCount,
        2 => TrackingReportsCount,
        5 => ExpiredReportsCount,
        3 => ApprovalReportsCount,
        _ => AggregateReportsCount
    };

    /// <summary>
    /// Xóa một báo cáo khỏi danh sách dữ liệu (ví dụ: báo cáo đã duyệt đính chính được trả lại cho đơn vị)
    /// </summary>
    public void RemoveReport(ReportItem report)
    {
        _allReports.Remove(report);
    }

    /// <summary>
    /// Gỡ một dòng khỏi danh sách đang hiển thị mà không gọi lại IOC hoặc dựng lại toàn bộ DataGrid.
    /// Dùng khi trạng thái vừa đổi tại màn hình chi tiết để giữ nguyên vị trí cuộn.
    /// </summary>
    public void RemoveReportFromCurrentList(ReportItem report)
    {
        ReportList.FilteredReports.Remove(report);
        if (report.ParentGroup != null)
        {
            report.ParentGroup.GroupChildren.Remove(report);
            if (report.ParentGroup.GroupChildren.Count == 0)
            {
                ReportList.FilteredReports.Remove(report.ParentGroup);
            }
            else if (report.ParentGroup.GroupChildren.Count == 1)
            {
                // Chỉ còn 1 chu kỳ duy nhất -> không còn hiển thị cha nữa
                ApplyFilter();
                return;
            }
            else
            {
                // Cập nhật lại số lượng và summary trạng thái của dòng cha
                var statusGroups = report.ParentGroup.GroupChildren
                    .GroupBy(c => c.DisplayStatusName)
                    .OrderBy(g => ReportListBuilder.GetStatusPriority(g.Key));

                var summaries = new List<StatusCountSummary>();
                foreach (var sg in statusGroups)
                {
                    summaries.Add(StatusCountSummary.Create(sg.First(), sg.Count()));
                }
                report.ParentGroup.StatusSummaries = summaries;
                report.ParentGroup.NotifyGroupSummaryChanged();
            }
        }
        NotifyCountersChanged();
        OnPropertyChanged(nameof(FilteredCount));
    }

    /// <summary>
    /// Tổng hợp hàng loạt các báo cáo được chọn (hoặc tất cả các báo cáo đang lọc trong danh sách Tổng hợp)
    /// </summary>
    public async Task<(int SuccessCount, int FailCount, List<string> ErrorMessages)> BatchAggregateSelectedReportsAsync(bool onlyApproved = false)
    {
        if (Session == null || !Session.IsAuthenticated)
            return (0, 0, new List<string> { "Chưa xác thực phiên đăng nhập" });

        var selected = ReportList.FilteredReports.Where(r => !r.IsGroupHeader && r.IsSelected && (r.IsAggregateCategory || r.IsInputCategory)).ToList();
        var targetReports = selected.Count > 0
            ? selected
            : ReportList.FilteredReports.Where(r => !r.IsGroupHeader && (r.IsAggregateCategory || r.IsInputCategory)).ToList();

        if (targetReports.Count == 0)
            return (0, 0, new List<string> { "Không tìm thấy báo cáo nào phù hợp để tổng hợp" });

        IsBatchAggregating = true;
        BatchProgress = 0;
        var modeName = onlyApproved ? "đã duyệt" : "tất cả";
        BatchProgressText = $"Bắt đầu tổng hợp ({modeName}) 0/{targetReports.Count}...";

        try
        {
            var progress = new Progress<(int Current, int Total, string ReportName, bool Success, string Message)>(p =>
            {
                BatchProgress = (double)p.Current / p.Total * 100.0;
                BatchProgressText = $"Đang tổng hợp {p.Current}/{p.Total}: {p.ReportName} {(p.Success ? "✓" : "❌")}";
            });

            var successfulReports = new List<ReportItem>();
            var result = await _reportAggregationService.BatchAggregateReportsAsync(Session, targetReports, ThreadCount, progress, onlyApproved: onlyApproved, successfulReports: successfulReports);
            _ = NotificationCenter.MarkNotificationsAsReadForReportsAsync(successfulReports);
            BatchProgressText = $"Hoàn tất ({modeName}): Thành công {result.SuccessCount}/{targetReports.Count}, Thất bại {result.FailCount}";

            // Refresh report list
            await LoadReportsAsync();
            return result;
        }
        finally
        {
            IsBatchAggregating = false;
        }
    }

    public MainViewModel() : this(new NotificationService()) { }

    internal MainViewModel(NotificationService notifications)
    {
        ReportList = new ReportListViewModel(ApplyFilter);
        _authService = new AuthService();
        NotificationCenter = new NotificationCenterViewModel(notifications, () => Session);
        NotificationCenter.Changed += OnNotificationsChanged;

        LoginVM = new LoginViewModel(_authService);
        LoginVM.LoginSuccess += OnLoginSuccess;

        InitializePeriodFilters();
        UpdateStatusFilterOptions();
    }

    private void InitializePeriodFilters()
    {
        PeriodFilters.Clear();
        PeriodFilters.Add("Tất cả kỳ");
        PeriodFilters.Add("Tháng");
        PeriodFilters.Add("Quý");
        PeriodFilters.Add("Tuần");
        PeriodFilters.Add("6 Tháng");
        PeriodFilters.Add("Năm");
        PeriodFilters.Add("Ngày");
        SelectedPeriodFilter = "Tất cả kỳ";
    }

    private void UpdateStatusFilterOptions()
    {
        StatusFilters.Clear();

        if (SelectedNavIndex == 0)
        {
            // Tab 1: Nhập báo cáo số liệu
            StatusFilters.Add("Tất cả trạng thái");
            StatusFilters.Add("Đang nhập liệu, tổng hợp");
            StatusFilters.Add("Báo cáo bị từ chối cấp đơn vị");
            StatusFilters.Add("Báo cáo cần đính chính");
            StatusFilters.Add("Đã giao");
            SelectedStatusFilter = "Tất cả trạng thái";
        }
        else if (SelectedNavIndex == 1)
        {
            // Tab 2: Gửi báo cáo
            StatusFilters.Add("Tất cả trạng thái");
            StatusFilters.Add("Đã trình lãnh đạo");
            SelectedStatusFilter = "Tất cả trạng thái";
        }
        else if (SelectedNavIndex == 2)
        {
            // Tab 3: Trạng thái báo cáo đã gửi (Đã gửi, Đã duyệt và Báo cáo đã hết hạn)
            StatusFilters.Add("Tất cả trạng thái");
            StatusFilters.Add("Báo cáo đã được gửi");
            StatusFilters.Add("Báo cáo đã được duyệt");
            SelectedStatusFilter = "Tất cả trạng thái";
        }
        else if (SelectedNavIndex == 5)
        {
            StatusFilters.Add("Tất cả trạng thái");
            StatusFilters.Add("Báo cáo đã hết hạn");
            SelectedStatusFilter = "Tất cả trạng thái";
        }
        else if (SelectedNavIndex == 3)
        {
            // Tab 4: Duyệt báo cáo (Chỉ có 2 phần tử theo yêu cầu, Mặc định là Báo cáo đã gửi & Yêu cầu đính chính)
            StatusFilters.Add("Báo cáo đã gửi & Yêu cầu đính chính");
            StatusFilters.Add("Báo cáo đã được duyệt");
            SelectedStatusFilter = "Báo cáo đã gửi & Yêu cầu đính chính";
        }
        else
        {
            // Tab 5: Tổng hợp báo cáo
            StatusFilters.Add("Tất cả trạng thái");
            StatusFilters.Add("Đang nhập liệu, tổng hợp");
            StatusFilters.Add("Đã giao");
            StatusFilters.Add("Báo cáo bị từ chối");
            SelectedStatusFilter = "Tất cả trạng thái";
        }
    }

    public async Task InitializeAsync()
    {
        await LoginVM.InitializeAsync();
        await CheckForAppUpdatesAsync();
    }

    public async Task CheckForAppUpdatesAsync()
    {
        try
        {
            var updateInfo = await _updateService.CheckForUpdatesAsync();
            if (updateInfo.HasUpdate)
            {
                HasUpdate = true;
                UpdateMessage = $"Đã có phiên bản mới v{updateInfo.LatestVersion}!";
                UpdateDownloadUrl = updateInfo.DownloadUrl;
                LoginVM.IsLoginBlocked = true;
            }
        }
        catch { }
    }

    public Task<(bool Success, string Message)> DownloadAndInstallUpdateAsync() =>
        _updateService.DownloadAndInstallAsync(UpdateDownloadUrl);

    private async void OnLoginSuccess(AuthSession session)
    {
        Session = session;
        SetExpiredCount(0);
        _ = RefreshExpiredCountAsync();
        NotificationCenter.ReportSnapshotLoader = async (currentSession, category) =>
        {
            var allowed = category switch
            {
                0 => currentSession.IsInputTabAllowed, 1 => currentSession.IsSubmitTabAllowed,
                2 => currentSession.IsTrackingTabAllowed, 3 => currentSession.IsApprovalTabAllowed,
                4 => currentSession.IsAggregateTabAllowed, _ => false
            };
            if (!allowed) return (new List<ReportItem>(), "Không có quyền xem mục này");
            return await _reportCatalogService.GetReportsForTabAsync(currentSession, category, includeApproved: true);
        };
        IsLoggedIn = true;

        ReportList.ExpandedGroups.Clear();
        ReportList.CollapsedGroups.Clear();
        _allReports.Clear();
        ReportList.Clear();
        MobileReports.Clear();

        // Cập nhật hiển thị các mục (Tab) theo phân quyền
        OnPropertyChanged(nameof(IsInputTabVisible));
        OnPropertyChanged(nameof(IsSubmitTabVisible));
        OnPropertyChanged(nameof(IsTrackingTabVisible));
        OnPropertyChanged(nameof(IsApprovalTabVisible));
        OnPropertyChanged(nameof(IsAggregateTabVisible));

        // Phân hệ mặc định khi mới đăng nhập:
        // - Tài khoản nhập số liệu: Mặc định bật tab Nhập báo cáo số liệu (0)
        // - Tài khoản gửi báo cáo: Mặc định bật tab Gửi báo cáo (1)
        // - Tài khoản tổng hợp: Mặc định bật tab Tổng hợp (4)
        // - Tài khoản Admin: Mặc định bật tab Nhập báo cáo số liệu (0)
        if (session.Role == UserRole.InputOnly)
        {
            SelectedNavIndex = 0;
        }
        else if (session.Role == UserRole.SubmitOnly)
        {
            SelectedNavIndex = 1;
        }
        else if (session.Role == UserRole.Aggregate)
        {
            SelectedNavIndex = 4;
        }
        else if (session.Role == UserRole.Admin)
        {
            SelectedNavIndex = 0;
        }
        else
        {
            SelectedNavIndex = session.IsInputTabAllowed ? 0 : (session.IsSubmitTabAllowed ? 1 : 4);
        }

        // Dọn thông báo một lần cho phiên đăng nhập, song song với tải báo cáo.
        var notificationStartup = NotificationCenter.InitializeForLoginAsync();
        // Tải danh sách báo cáo cho mục được chọn từ API
        await LoadTabReportsAsync(SelectedNavIndex);

        // Tải danh sách thông báo để hiển thị badge số lượng thông báo cho 5 mục và các dòng
        await notificationStartup;
    }

    public async Task LoadTabReportsAsync(int tabIndex, CancellationToken cancellationToken = default)
    {
        if (Session == null || !Session.IsAuthenticated) return;

        // Lưu snapshot các thông báo chưa đọc của mục 2 trước khi chuyển sang đã đọc
        if (tabIndex == 2)
        {
            var currentUnreadTracking = NotificationCenter.Notifications
                .Where(n => n.IsUnread && n.GetTargetCategoryIndex(Session) == 2)
                .ToList();
            if (currentUnreadTracking.Count > 0)
            {
                _trackingNewNotifsSnapshot.Clear();
                _trackingNewNotifsSnapshot.AddRange(currentUnreadTracking);
            }
        }
        else
        {
            _trackingNewNotifsSnapshot.Clear();
        }

        IsLoadingReports = true;
        SetReportSessionExpired(false);
        StatusMessage = $"Đang tải danh sách cho {Navigation.CurrentTabTitle}...";

        bool includeApproved = tabIndex == 3 && SelectedStatusFilter == "Báo cáo đã được duyệt";
        var (reports, error) = await _reportCatalogService.GetReportsForTabAsync(Session, tabIndex, includeApproved);

        // Nếu người dùng đã chuyển sang tab khác trong khi request đang chạy -> Hủy cập nhật UI của tab cũ
        if (cancellationToken.IsCancellationRequested || tabIndex != SelectedNavIndex)
        {
            return;
        }

        IsLoadingReports = false;

        if (string.IsNullOrEmpty(error))
        {
            if (tabIndex is 2 or 5)
            {
                SetExpiredCount(reports.Count(r => r.IsExpiredReport));
                reports = reports.Where(r => tabIndex == 5 ? r.IsExpiredReport : !r.IsExpiredReport).ToList();
            }
            _allReports = reports;
            StatusMessage = $"Đã tải thành công {reports.Count} báo cáo cho {Navigation.CurrentTabTitle}.";

            UpdateAvailableReportNames();
            UpdateAvailableOrgNames();
            ApplyFilter();
            _ = NotificationCenter.RefreshNotificationCountAsync();
            NotifyCountersChanged();

            // Nếu người dùng vào mục "Trạng thái báo cáo đã gửi" (tabIndex == 2), sau khi load danh sách xong và đánh dấu Mới, tự động chuyển thông báo tương ứng sang đã đọc
            if (tabIndex == 2)
            {
                _ = MarkTrackingNotificationsAsReadAsync();
            }
        }
        else
        {
            StatusMessage = $"Lỗi tải {Navigation.CurrentTabTitle}: {error}";
            SetReportSessionExpired(error == IocResponse.SessionExpiredMessage);
            _allReports = new List<ReportItem>();
            ReportList.Clear();
            MobileReports.Clear();
            _lastFilteredActualReportsCount = 0;
            AvailableReportNames.Clear();
            NotifyCountersChanged();
            ReportList.NotifySelectionChanged();
        }
    }

    /// <summary>
    /// Chuyển tất cả thông báo thuộc mục "Trạng thái báo cáo đã gửi" (mục 3) sang đã đọc khi người dùng nhấn vào tab
    /// </summary>
    public async Task MarkTrackingNotificationsAsReadAsync()
    {
        if (Session == null || !Session.IsAuthenticated) return;
        var notificationSession = Session;
        try
        {
            var trackingNotifs = NotificationCenter.Notifications
                .Where(n => n.IsUnread && n.GetTargetCategoryIndex(Session) == 2)
                .Select(n => n.MsgIdString)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct()
                .ToList();

            if (_trackingNewNotifsSnapshot.Count > 0)
            {
                var snapIds = _trackingNewNotifsSnapshot
                    .Select(n => n.MsgIdString)
                    .Where(id => !string.IsNullOrWhiteSpace(id));
                trackingNotifs = trackingNotifs.Concat(snapIds).Distinct().ToList();
            }

            if (trackingNotifs.Count > 0)
            {
                await NotificationCenter.MarkReadAsync(trackingNotifs);
            }
        }
        catch { }
    }

    /// <summary>
    /// Chuyển các thông báo liên quan đến danh sách báo cáo sang ĐÃ ĐỌC khi người dùng thực hiện thao tác (đơn lẻ hoặc hàng loạt)
    /// </summary>

    public async Task LoadReportsAsync()
    {
        await RefreshCurrentTabAsync();
    }

    /// <summary>
    /// Làm mới dữ liệu cho mục (Tab) hiện tại và đồng bộ lại danh sách thông báo
    /// (Bảo toàn 100% trạng thái mở rộng hoặc thu gọn của các báo cáo)
    /// </summary>
    public async Task RefreshCurrentTabAsync()
    {
        if (Session == null || !Session.IsAuthenticated) return;

        // Lưu lại trạng thái mở rộng/thu gọn của tất cả các nhóm hiện tại trước khi làm mới
        foreach (var gh in ReportList.FilteredReports.Where(r => r.IsGroupHeader && !string.IsNullOrEmpty(r.ObjName)))
        {
            if (gh.IsExpanded)
            {
                ReportList.ExpandedGroups.Add(gh.ObjName);
                ReportList.CollapsedGroups.Remove(gh.ObjName);
            }
            else
            {
                ReportList.CollapsedGroups.Add(gh.ObjName);
                ReportList.ExpandedGroups.Remove(gh.ObjName);
            }
        }

        _trackingNewNotifsSnapshot.Clear();
        await LoadTabReportsAsync(SelectedNavIndex);
        if (SelectedNavIndex is not (2 or 5)) _ = RefreshExpiredCountAsync();
        _ = NotificationCenter.LoadNotificationsListAsync(forceReload: true);
    }

    public async Task SwitchTabAndReloadAsync(int tabIndex)
    {
        ReportList.ExpandedGroups.Clear();
        ReportList.CollapsedGroups.Clear();
        // 1. Hủy bất kỳ request tải dữ liệu tab cũ nào đang chạy dở
        _tabCts?.Cancel();
        _tabCts?.Dispose();
        _tabCts = new CancellationTokenSource();
        var token = _tabCts.Token;

        try
        {
            await LoadTabReportsAsync(tabIndex, token);
            if (!token.IsCancellationRequested && tabIndex == SelectedNavIndex)
            {
                _ = NotificationCenter.LoadNotificationsListAsync(forceReload: false);
            }
        }
        catch (OperationCanceledException)
        {
            // Bỏ qua khi request bị hủy do người dùng chuyển tab nhanh
        }
    }

    private void UpdateAvailableReportNames()
    {
        AvailableReportNames.Clear();
        AvailableReportNames.Add("Tất cả biểu mẫu báo cáo");

        var distinctNames = _allReports
            .Select(r => r.ObjName)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct()
            .OrderBy(name => name);

        foreach (var name in distinctNames)
        {
            AvailableReportNames.Add(name);
        }

        _selectedReportFilter = "Tất cả biểu mẫu báo cáo";
        OnPropertyChanged(nameof(SelectedReportFilter));
        OnPropertyChanged(nameof(SelectedReportDisplay));
        UpdateFilteredReportNames();
    }

    public void UpdateAvailableOrgNames()
    {
        OrgFilters.Clear();
        OrgFilters.Add("Tất cả đơn vị báo cáo");

        var query = _allReports.AsEnumerable();
        if (SelectedNavIndex == 0) query = query.Where(r => r.IsInputCategory);
        else if (SelectedNavIndex == 1) query = query.Where(r => r.IsSubmitCategory);
        else if (SelectedNavIndex is 2 or 5) query = query.Where(r => r.IsTrackingCategory);
        else if (SelectedNavIndex == 3) query = query.Where(r => r.IsApprovalCategory);
        else query = query.Where(r => r.IsAggregateCategory);

        var distinctOrgs = query
            .Select(r => !string.IsNullOrWhiteSpace(r.ReportOrgName) ? r.ReportOrgName : r.OrgName)
            .Where(org => !string.IsNullOrWhiteSpace(org))
            .Distinct()
            .OrderBy(org => org);

        foreach (var org in distinctOrgs)
        {
            OrgFilters.Add(org);
        }

        _selectedOrgFilter = "Tất cả đơn vị báo cáo";
        OnPropertyChanged(nameof(SelectedOrgFilter));
    }

    public void UpdateFilteredReportNames()
    {
        FilteredReportNames.Clear();
        var term = _searchKeyword?.Trim().ToLower() ?? "";
        if (string.IsNullOrEmpty(term))
        {
            foreach (var name in AvailableReportNames)
            {
                FilteredReportNames.Add(name);
            }
        }
        else
        {
            foreach (var name in AvailableReportNames)
            {
                if (name.ToLower().Contains(term))
                {
                    FilteredReportNames.Add(name);
                }
            }
        }
    }

    public void SelectInputTab()
    {
        if (Session?.IsInputTabAllowed != true) return;
        if (SelectedNavIndex == 0 && !_isLoadingReports) return; // Debounce / Chặn click lại tab đang chọn
        SelectedNavIndex = 0;
        _ = SwitchTabAndReloadAsync(0);
    }

    public void SelectSubmitTab()
    {
        if (Session?.IsSubmitTabAllowed != true) return;
        if (SelectedNavIndex == 1 && !_isLoadingReports) return; // Debounce / Chặn click lại tab đang chọn
        SelectedNavIndex = 1;
        _ = SwitchTabAndReloadAsync(1);
    }

    public void SelectTrackingTab()
    {
        if (Session?.IsTrackingTabAllowed != true) return;
        if (SelectedNavIndex == 2 && !_isLoadingReports) return; // Debounce / Chặn click lại tab đang chọn
        SelectedNavIndex = 2;
        _ = SwitchTabAndReloadAsync(2);
    }

    public void SelectApprovalTab()
    {
        if (Session?.IsApprovalTabAllowed != true) return;
        if (SelectedNavIndex == 3 && !_isLoadingReports) return; // Debounce / Chặn click lại tab đang chọn
        SelectedNavIndex = 3;
        _ = SwitchTabAndReloadAsync(3);
    }

    public void SelectAggregateTab()
    {
        if (Session?.IsAggregateTabAllowed != true) return;
        if (SelectedNavIndex == 4 && !_isLoadingReports) return; // Debounce / Chặn click lại tab đang chọn
        SelectedNavIndex = 4;
        _ = SwitchTabAndReloadAsync(4);
    }

    public void ResetFilters()
    {
        ReportList.ExpandedGroups.Clear();
        ReportList.CollapsedGroups.Clear();
        _searchKeyword = string.Empty;
        _selectedReportFilter = "Tất cả biểu mẫu báo cáo";
        _selectedOrgFilter = "Tất cả đơn vị báo cáo";
        _selectedPeriodFilter = "Tất cả kỳ";
        _selectedStatusFilter = SelectedNavIndex == 3 ? "Báo cáo đã gửi & Yêu cầu đính chính" : "Tất cả trạng thái";

        OnPropertyChanged(nameof(SearchKeyword));
        OnPropertyChanged(nameof(SelectedReportFilter));
        OnPropertyChanged(nameof(SelectedReportDisplay));
        OnPropertyChanged(nameof(SelectedOrgFilter));
        OnPropertyChanged(nameof(FilterText));
        OnPropertyChanged(nameof(SelectedPeriodFilter));
        OnPropertyChanged(nameof(SelectedStatusFilter));
        OnPropertyChanged(nameof(CanShowBatchApproveButton));
        OnPropertyChanged(nameof(CanShowBatchRejectButton));
        OnPropertyChanged(nameof(CanShowBatchCorrectionButton));

        UpdateFilteredReportNames();
        UpdateAvailableOrgNames();
        ApplyFilter();
    }

    public void ApplyFilter()
    {
        var filter = new ReportListFilter(SelectedNavIndex, SelectedReportFilter, SelectedOrgFilter,
            SelectedPeriodFilter, SelectedStatusFilter, SearchKeyword);
        var result = ReportListBuilder.Build(_allReports, filter, NotificationCenter.Notifications, Session,
            _trackingNewNotifsSnapshot, ReportList.ExpandedGroups, ReportList.CollapsedGroups);
        _lastFilteredActualReportsCount = result.ActualCount;
        ReportList.ReplaceRows(result.Rows);
        ReplaceMobileReports(result.Rows);
        NotifyCountersChanged();
    }

    private void ReplaceMobileReports(IEnumerable<ReportItem> rows)
    {
        var rowList = rows.ToList();
        var groupHeaders = rowList.Where(r => r.IsGroupHeader).ToList();
        var mobileRows = groupHeaders.Count > 0
            ? groupHeaders
            : rowList.Where(r => !r.IsChildRow).ToList();

        MobileReports.Clear();
        foreach (var report in mobileRows.Distinct())
            MobileReports.Add(report);
    }

    private void RebuildMobileNavigationItems()
    {
        MobileNavigationItems.Clear();
        var session = Session;
        if (session == null) return;

        if (session.IsInputTabAllowed) MobileNavigationItems.Add(new(0, "✏️", "Nhập"));
        if (session.IsSubmitTabAllowed) MobileNavigationItems.Add(new(1, "🚀", "Gửi"));
        if (session.IsTrackingTabAllowed)
        {
            MobileNavigationItems.Add(new(2, "📊", "Theo dõi"));
            MobileNavigationItems.Add(new(5, "⏰", "Hết hạn"));
        }
        if (session.IsApprovalTabAllowed) MobileNavigationItems.Add(new(3, "🛡️", "Duyệt"));
        if (session.IsAggregateTabAllowed) MobileNavigationItems.Add(new(4, "⚡", "Tổng hợp"));

        UpdateMobileNavigationBadges();
    }

    private void UpdateMobileNavigationBadges()
    {
        foreach (var item in MobileNavigationItems)
        {
            item.BadgeText = item.Index switch
            {
                0 => InputTabBadgeText,
                1 => SubmitTabBadgeText,
                2 => TrackingTabBadgeText,
                3 => ApprovalTabBadgeText,
                4 => AggregateTabBadgeText,
                5 => ExpiredReportsCount > 0 ? ExpiredReportsCount.ToString() : string.Empty,
                _ => string.Empty
            };
        }
    }

    public void NotifyCountersChanged()
    {
        OnPropertyChanged(nameof(TotalCount));
        OnPropertyChanged(nameof(FilteredCount));
        OnPropertyChanged(nameof(InputReportsCount));
        OnPropertyChanged(nameof(SubmitReportsCount));
        OnPropertyChanged(nameof(TrackingReportsCount));
        OnPropertyChanged(nameof(ApprovalReportsCount));
        OnPropertyChanged(nameof(AggregateReportsCount));
        OnPropertyChanged(nameof(InputTabBadgeText));
        OnPropertyChanged(nameof(HasInputTabBadge));
        OnPropertyChanged(nameof(SubmitTabBadgeText));
        OnPropertyChanged(nameof(HasSubmitTabBadge));
        OnPropertyChanged(nameof(TrackingTabBadgeText));
        OnPropertyChanged(nameof(HasTrackingTabBadge));
        OnPropertyChanged(nameof(ApprovalTabBadgeText));
        OnPropertyChanged(nameof(HasApprovalTabBadge));
        OnPropertyChanged(nameof(AggregateTabBadgeText));
        OnPropertyChanged(nameof(HasAggregateTabBadge));
        OnPropertyChanged(nameof(CurrentTabTotalCount));
        OnPropertyChanged(nameof(IsEmptyStateVisible));
        UpdateMobileNavigationBadges();
    }

    public void Logout()
    {
        NotificationCenter.Reset();
        SetReportSessionExpired(false);
        var currentUsername = Session?.Username ?? LoginVM.Username;
        Session = null;
        SetExpiredCount(0);
        IsLoggedIn = false;
        ReportList.ExpandedGroups.Clear();
        ReportList.CollapsedGroups.Clear();
        _allReports.Clear();
        ReportList.Clear();
        MobileReports.Clear();
        AvailableReportNames.Clear();
        ReportList.NotifySelectionChanged();
        StatusMessage = string.Empty;
        LoginVM.StatusMessage = string.Empty;
        LoginVM.HasError = false;

        _tabCts?.Cancel();
        _tabCts?.Dispose();
        _tabCts = null;

        // Tải lại danh sách tài khoản và tự động điền sẵn mật khẩu cho tài khoản hiện tại
        _ = LoginVM.ReloadSavedAccountsAsync(currentUsername);

        // Check for updates when returning to the login screen
        _ = CheckForAppUpdatesAsync();
    }

}

