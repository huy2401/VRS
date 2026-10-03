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

public sealed class NotificationCenterViewModel : ViewModelBase
{
    private readonly NotificationService _notifications;
    private readonly Func<AuthSession?> _session;
    private AuthSession? Session => _session();
    private readonly LatestRequest _notificationLoads = new();
    private readonly LatestRequest _notificationCounts = new();
    private readonly NotificationReadCache _readNotifications = new();
    public event Action? Changed;
    public Func<AuthSession, int, Task<(List<ReportItem> Reports, string Error)>>? ReportSnapshotLoader { get; set; }
    private readonly HashSet<string> _locallyRead = new();
    private readonly HashSet<string> _locallyDeleted = new();

    public NotificationCenterViewModel(NotificationService notifications, Func<AuthSession?> session)
    {
        _notifications = notifications;
        _session = session;
    }

    public void Reset()
    {
        _notificationLoads.Invalidate();
        _notificationCounts.Invalidate();
        _readNotifications.Invalidate();
        _selectedNotificationFilterIndex = 0;
        OnPropertyChanged(nameof(SelectedNotificationFilterIndex));
        OnPropertyChanged(nameof(IsNotificationUnreadFilterSelected));
        OnPropertyChanged(nameof(IsNotificationReadFilterSelected));
        OnPropertyChanged(nameof(NotificationUnreadFilterBg));
        OnPropertyChanged(nameof(NotificationUnreadFilterFg));
        OnPropertyChanged(nameof(NotificationReadFilterBg));
        OnPropertyChanged(nameof(NotificationReadFilterFg));
        IsLoadingNotifications = false;
        UnreadNotificationCount = 0;
        Notifications.Clear();
        _locallyRead.Clear();
        _locallyDeleted.Clear();
        FilteredNotifications.Clear();
        NotificationStatusMessage = string.Empty;
    }

    public async Task InitializeForLoginAsync()
    {
        var session = Session;
        if (session == null || !session.IsAuthenticated) return;
        bool Current() => ReferenceEquals(session, Session);
        try
        {
            var (synced, syncError) = await _notifications.SyncNotificationsAsync(session);
            if (!Current()) return;
            if (!synced) { NotificationStatusMessage = syncError; return; }
            var (_, cleanupError) = await _notifications.CleanupReadNotificationsAsync(session, Current);
            if (!Current()) return;
            _readNotifications.Invalidate();
            await LoadNotificationsListAsync();
            if (Current() && !string.IsNullOrEmpty(cleanupError))
                NotificationStatusMessage = "Chưa dọn được thông báo cũ: " + cleanupError;
        }
        catch (Exception ex)
        {
            if (Current()) NotificationStatusMessage = IocResponse.FormatExceptionError(ex, "Lỗi khởi tạo thông báo");
        }
    }

    public async Task MarkReadAsync(IEnumerable<string> ids)
    {
        var session = Session;
        if (session == null || !session.IsAuthenticated) return;
        var (_, error) = await _notifications.MarkNotificationsAsReadAsync(session, ids);
        if (!ReferenceEquals(session, Session) || !string.IsNullOrEmpty(error)) return;
        _readNotifications.Invalidate();
        await RefreshNotificationCountAsync();
        if (ReferenceEquals(session, Session)) await LoadNotificationsListAsync(forceReload: true);
    }

    public async Task MarkNotificationsAsReadForReportAsync(ReportItem report)
    {
        if (Session == null || !Session.IsAuthenticated || report == null) return;
        await MarkNotificationsAsReadForReportsAsync(new[] { report });
    }

    public Task MarkNotificationsAsReadForReportsAsync(IEnumerable<ReportItem> reports)
        => MarkNotificationsAsReadForReportsCoreAsync(reports, _ => true);

    public Task MarkCorrectionRequestNotificationsAsReadForReportAsync(ReportItem report)
        => MarkCorrectionRequestNotificationsAsReadForReportsAsync(new[] { report });

    public Task MarkCorrectionRequestNotificationsAsReadForReportsAsync(IEnumerable<ReportItem> reports)
        => MarkNotificationsAsReadForReportsCoreAsync(reports, n => n.IsCorrectionRequestNotification);

    private async Task MarkNotificationsAsReadForReportsCoreAsync(
        IEnumerable<ReportItem> reports,
        Func<NotificationItem, bool> notificationFilter)
    {
        if (Session == null || !Session.IsAuthenticated || reports == null) return;
        var notificationSession = Session;
        try
        {
            var reportList = reports.Where(r => r != null).ToList();
            if (reportList.Count == 0) return;

            var (unreadItems, _, fetchError) = await _notifications.FetchNotificationsAsync(notificationSession, readType: "1");
            if (!ReferenceEquals(notificationSession, Session) || !string.IsNullOrEmpty(fetchError)) return;
            var targetMsgIds = unreadItems
                .Where(n => n.IsUnread)
                .Where(notificationFilter)
                .Where(n => reportList.Any(r => NotificationReportMatcher.Matches(n, r)))
                .Select(n => n.MsgIdString)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct()
                .ToList();

            if (targetMsgIds.Count > 0)
            {
                var (_, markError) = await _notifications.MarkNotificationsAsReadAsync(notificationSession, targetMsgIds);
                if (!ReferenceEquals(notificationSession, Session) || !string.IsNullOrEmpty(markError)) return;
                _readNotifications.Invalidate();
                await RefreshNotificationCountAsync();
                _ = LoadNotificationsListAsync(forceReload: true);
            }
        }
        catch { }
    }


    private int _unreadNotificationCount;
    public int UnreadNotificationCount
    {
        get => _unreadNotificationCount;
        set
        {
            if (SetProperty(ref _unreadNotificationCount, value))
            {
                OnPropertyChanged(nameof(HasUnreadNotifications));
                OnPropertyChanged(nameof(UnreadNotificationBadgeText));
                OnPropertyChanged(nameof(UnreadNotificationFilterTitle));
            }
        }
    }

    public bool HasUnreadNotifications => UnreadNotificationCount > 0;

    public string UnreadNotificationBadgeText => UnreadNotificationCount > 999
        ? "999+"
        : UnreadNotificationCount.ToString();

    public string UnreadNotificationFilterTitle => UnreadNotificationCount > 0
        ? $"Chưa đọc ({UnreadNotificationCount})"
        : "Chưa đọc";

    public ObservableCollection<NotificationItem> Notifications { get; } = new();
    public ObservableCollection<NotificationItem> FilteredNotifications { get; } = new();

    private bool _isLoadingNotifications;
    public bool IsLoadingNotifications
    {
        get => _isLoadingNotifications;
        set
        {
            if (SetProperty(ref _isLoadingNotifications, value))
            {
                OnPropertyChanged(nameof(IsNotificationListEmpty));
            }
        }
    }

    private string _notificationStatusMessage = string.Empty;
    public string NotificationStatusMessage
    {
        get => _notificationStatusMessage;
        set => SetProperty(ref _notificationStatusMessage, value);
    }

    private int _selectedNotificationFilterIndex = 0; // 0 = Chưa đọc, 1 = Đã đọc
    public int SelectedNotificationFilterIndex
    {
        get => _selectedNotificationFilterIndex;
        set
        {
            if (SetProperty(ref _selectedNotificationFilterIndex, value))
            {
                OnPropertyChanged(nameof(IsNotificationUnreadFilterSelected));
                OnPropertyChanged(nameof(IsNotificationReadFilterSelected));
                OnPropertyChanged(nameof(NotificationUnreadFilterBg));
                OnPropertyChanged(nameof(NotificationReadFilterBg));
                OnPropertyChanged(nameof(NotificationUnreadFilterFg));
                OnPropertyChanged(nameof(NotificationReadFilterFg));
                _ = LoadNotificationsListAsync();
            }
        }
    }

    public bool IsNotificationUnreadFilterSelected => SelectedNotificationFilterIndex == 0;
    public bool IsNotificationReadFilterSelected => SelectedNotificationFilterIndex == 1;

    public string NotificationUnreadFilterBg => IsNotificationUnreadFilterSelected ? "#EA580C" : "#F1F5F9";
    public string NotificationUnreadFilterFg => IsNotificationUnreadFilterSelected ? "#FFFFFF" : "#475569";
    public string NotificationReadFilterBg => IsNotificationReadFilterSelected ? "#64748B" : "#F1F5F9";
    public string NotificationReadFilterFg => IsNotificationReadFilterSelected ? "#FFFFFF" : "#475569";

    private string _notificationSearchKeyword = string.Empty;
    public string NotificationSearchKeyword
    {
        get => _notificationSearchKeyword;
        set
        {
            if (SetProperty(ref _notificationSearchKeyword, value))
            {
                ApplyNotificationFilter();
            }
        }
    }

    public bool IsNotificationListEmpty => FilteredNotifications.Count == 0 && !IsLoadingNotifications;

    public async Task RefreshNotificationCountAsync()
    {
        var session = Session;
        if (session == null || !session.IsAuthenticated) return;
        var version = _notificationCounts.Begin();
        var count = await _notifications.FetchUnreadNotificationCountAsync(session);
        if (ReferenceEquals(session, Session) && _notificationCounts.IsCurrent(version) && count >= 0)
            UnreadNotificationCount = count;
    }

    public async Task LoadNotificationsListAsync(bool forceReload = false)
    {
        var session = Session;
        if (session == null || !session.IsAuthenticated) return;
        int filter = SelectedNotificationFilterIndex;
        long version = _notificationLoads.Begin();
        long countVersion = _notificationCounts.Begin();
        bool Current() => ReferenceEquals(session, Session) && _notificationLoads.IsCurrent(version)
            && filter == SelectedNotificationFilterIndex;
        IsLoadingNotifications = true;
        NotificationStatusMessage = "Đang tải danh sách thông báo...";
        var reconciliationError = string.Empty;
        try
        {
            if (forceReload)
            {
                var (synced, syncError) = await _notifications.SyncNotificationsAsync(session);
                if (!Current()) return;
                if (!synced) { NotificationStatusMessage = syncError; return; }
            }
            var (items, unread, error) = await _notifications.FetchNotificationsAsync(session, readType: filter == 0 ? "1" : "2");
            if (!Current()) return;
            if (!string.IsNullOrEmpty(error))
            {
                NotificationStatusMessage = error;
                return; // Preserve the last successful list on network errors.
            }
            items.RemoveAll(n => _locallyDeleted.Contains(n.MsgIdString));
            foreach (var item in items.Where(n => _locallyRead.Contains(n.MsgIdString))) item.MsgStatus = "2";
            if (filter == 0 && items.Count > 0)
            {
                var (readItems, readError) = await _readNotifications.GetAsync(session, async () =>
                {
                    var (history, _, historyError) = await _notifications.FetchNotificationsAsync(session, readType: "2");
                    return (history, historyError);
                });
                if (!Current()) return;
                var olderIds = NotificationIdentity.OlderUnreadIds(string.IsNullOrEmpty(readError) ? items.Concat(readItems) : items);
                olderIds.UnionWith(items.Where(n => n.IsUnread && n.IsCancelledAssignment)
                    .Select(n => n.MsgIdString).Where(id => !string.IsNullOrWhiteSpace(id)));
                if (ReportSnapshotLoader != null)
                {
                    foreach (var category in items.Where(n => n.IsUnread)
                        .Select(n => n.GetTargetCategoryIndex(session)).Where(c => c >= 0 && c <= 4).Distinct())
                    {
                        var (reports, reportError) = await ReportSnapshotLoader(session, category);
                        if (!Current()) return;
                        if (!string.IsNullOrEmpty(reportError)) continue;
                        olderIds.UnionWith(items.Where(n => n.IsUnread && n.GetTargetCategoryIndex(session) == category
                            && !reports.Any(r => NotificationReportMatcher.Matches(n, r)
                                && (!n.IsCorrectionRequestNotification || r.CorrectionReq > 0)))
                            .Select(n => n.MsgIdString).Where(id => !string.IsNullOrWhiteSpace(id)));
                    }
                }
                if (olderIds.Count > 0)
                {
                    var (_, markError) = await _notifications.MarkNotificationsAsReadAsync(session, olderIds);
                    if (!ReferenceEquals(session, Session)) return;
                    _readNotifications.Invalidate();
                    if (!Current()) return;
                    if (string.IsNullOrEmpty(markError))
                    {
                        // Verify the write against IOC, rather than treating an HTTP 200
                        // or an ambiguous affected-row count as a successful cleanup.
                        var (remaining, _, verifyError) = await _notifications.FetchNotificationsAsync(session, readType: "1");
                        if (!Current()) return;
                        if (string.IsNullOrEmpty(verifyError))
                        {
                            items = remaining;
                            if (items.Any(n => n.IsUnread && olderIds.Contains(n.MsgIdString)))
                                reconciliationError = "Máy chủ chưa cập nhật hết thông báo cũ. Hãy làm mới để thử lại.";
                        }
                        else reconciliationError = verifyError;
                    }
                    else reconciliationError = markError;
                }
                unread = items.Count(n => n.IsUnread);
            }
            if (filter != 0)
            {
                // The read list's count is NOT the global unread count.
                unread = await _notifications.FetchUnreadNotificationCountAsync(session);
                if (!Current()) return;
            }
            Notifications.Clear();
            foreach (var item in items.Where(n => filter != 0 || n.IsUnread)) Notifications.Add(item);
            // This verified list supersedes count requests started before cleanup.
            if (filter == 0) _notificationCounts.Invalidate();
            if ((filter == 0 || _notificationCounts.IsCurrent(countVersion)) && unread >= 0) UnreadNotificationCount = unread;
            ApplyNotificationFilter();
            Changed?.Invoke();
            NotificationStatusMessage = string.IsNullOrEmpty(reconciliationError)
                ? $"Đã tải {Notifications.Count} thông báo (Cập nhật lúc {DateTime.Now:HH:mm:ss})"
                : "Chưa dọn được thông báo cũ: " + reconciliationError;
        }
        catch (Exception ex)
        {
            if (Current()) NotificationStatusMessage = IocResponse.FormatExceptionError(ex, "Lỗi tải thông báo");
        }
        finally
        {
            if (_notificationLoads.IsCurrent(version)) IsLoadingNotifications = false;
        }
    }
    public void ApplyNotificationFilter()
    {
        FilteredNotifications.Clear();
        var kw = NotificationSearchKeyword?.Trim().ToLowerInvariant() ?? "";

        foreach (var item in Notifications)
        {
            if (!string.IsNullOrEmpty(kw))
            {
                var match = (item.ObjName?.ToLowerInvariant().Contains(kw) ?? false)
                    || (item.ActionName?.ToLowerInvariant().Contains(kw) ?? false)
                    || (item.OrgName?.ToLowerInvariant().Contains(kw) ?? false)
                    || (item.FullName?.ToLowerInvariant().Contains(kw) ?? false)
                    || (item.TimeName?.ToLowerInvariant().Contains(kw) ?? false);
                if (!match) continue;
            }
            FilteredNotifications.Add(item);
        }

        OnPropertyChanged(nameof(IsNotificationListEmpty));
    }

    public async Task SyncNotificationsAsync()
    {
        _readNotifications.Invalidate();
        await LoadNotificationsListAsync(forceReload: true);
    }

    private bool _isUpdatingNotifications;

    private async Task UpdateNotificationsAsync(IEnumerable<string> messageIds, bool markRead, bool reload = true)
    {
        var session = Session;
        if (session == null || !session.IsAuthenticated || _isUpdatingNotifications) return;
        var ids = messageIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToList();
        if (ids.Count == 0) return;
        _isUpdatingNotifications = true;
        _notificationLoads.Invalidate();
        _notificationCounts.Invalidate();
        IsLoadingNotifications = false;
        try
        {
            var (count, error) = markRead
                ? await _notifications.MarkNotificationsAsReadAsync(session, ids)
                : await _notifications.DeleteNotificationsAsync(session, ids);
            if (!ReferenceEquals(session, Session)) return;
            _readNotifications.Invalidate();
            if (!string.IsNullOrEmpty(error))
            {
                NotificationStatusMessage = error;
                return;
            }
            if (count != ids.Count)
            {
                NotificationStatusMessage = "Chưa cập nhật được toàn bộ thông báo. Vui lòng thử lại.";
                return;
            }
            if (markRead) _locallyRead.UnionWith(ids);
            else _locallyDeleted.UnionWith(ids);
            var removedUnread = Notifications.Count(n => ids.Contains(n.MsgIdString) && n.IsUnread);
            foreach (var item in Notifications.Where(n => ids.Contains(n.MsgIdString)).ToList()) Notifications.Remove(item);
            UnreadNotificationCount = Math.Max(0, UnreadNotificationCount - removedUnread);
            ApplyNotificationFilter();
            Changed?.Invoke();
            NotificationStatusMessage = $"Đã cập nhật {count} thông báo.";
            if (reload) await LoadNotificationsListAsync();
        }
        catch (Exception ex)
        {
            if (ReferenceEquals(session, Session)) NotificationStatusMessage = IocResponse.FormatExceptionError(ex);
        }
        finally { _isUpdatingNotifications = false; }
    }

    public Task MarkNotificationAsReadAsync(NotificationItem item) =>
        UpdateNotificationsAsync(new[] { item.MsgIdString }, SelectedNotificationFilterIndex == 0, reload: false);

    public Task MarkAllNotificationsAsReadAsync() =>
        UpdateNotificationsAsync(FilteredNotifications.Select(n => n.MsgIdString).ToList(), SelectedNotificationFilterIndex == 0);
}
