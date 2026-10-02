using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Platform.Storage;
using System.IO;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using VSR.Models;
using VSR.ViewModels;

using VSR.Views;

namespace VSR.Views;

internal sealed class SingleReportActions
{
    private readonly Window _owner;
    private readonly Func<MainViewModel?> _viewModel;
    private readonly Action<ReportItem?> _markNotificationRead;
    private readonly Action<string, string, string> _showNotification;
    private readonly VSR.Services.ReportWorkflowService _reportWorkflowService = new();
    private MainViewModel? ViewModel => _viewModel();
    private void MarkNotificationReadIfApplicable(ReportItem? report) => _markNotificationRead(report);
    private void ShowBatchNotification(string title, string subTitle, string content = "") => _showNotification(title, subTitle, content);

    public SingleReportActions(Window owner, Func<MainViewModel?> viewModel, Action<ReportItem?> markNotificationRead,
        Action<string, string, string> showNotification)
    {
        _owner = owner;
        _viewModel = viewModel;
        _markNotificationRead = markNotificationRead;
        _showNotification = showNotification;
    }

    public async void OnSendReportClick(object? sender, RoutedEventArgs e)
    {
        var report = (sender as Button)?.CommandParameter as ReportItem ??
                     (sender as Button)?.DataContext as ReportItem;

        if (report != null)
        {
            var grid = _owner.FindControl<DataGrid>("ReportsDataGrid");
            if (grid != null) grid.SelectedItem = report;
        }

        if (report != null && ViewModel != null)
        {
            if (ViewModel.Session != null && ViewModel.Session.IsAuthenticated)
            {
                var (success, msg) = await _reportWorkflowService.SendReportsAsync(ViewModel.Session, new List<ReportItem> { report });
                if (!success)
                {
                    var errDialog = new RejectionReasonDialog(
                        report,
                        title: "Lỗi gửi báo cáo",
                        subTitle: "Không thể hoàn tất gửi báo cáo lên hệ thống IOC",
                        reasonLabel: "Chi tiết lỗi:",
                        content: msg,
                        icon: "⚠️",
                        headerBg: "#FEF2F2",
                        headerBorder: "#FECACA",
                        headerFg: "#DC2626"
                    );
                    await errDialog.ShowDialog(_owner);
                    return;
                }
            }

            // Đánh dấu thông báo liên quan sang Đã đọc
            _ = ViewModel.NotificationCenter.MarkNotificationsAsReadForReportAsync(report);

            var dialog = new RejectionReasonDialog(
                report,
                title: "Gửi báo cáo thành công",
                subTitle: "Báo cáo đã được chuyển sang trạng thái \"Báo cáo đã được gửi\"",
                reasonLabel: "Thông báo chi tiết:",
                content: $"Báo cáo \"{report.ObjName}\" kỳ {report.TimeName} đã được gửi lên hệ thống IOC Tỉnh thành công. Bạn có thể theo dõi tiến độ phê duyệt tại mục \"Theo dõi trạng thái báo cáo\".",
                icon: "✈️",
                headerBg: "#DCFCE7",
                headerBorder: "#86EFAC",
                headerFg: "#15803D"
            );
            await dialog.ShowDialog(_owner);

            // Tự động tải lại danh sách từ API
            await ViewModel.RefreshCurrentTabAsync();
        }
    }

    public async void OnRejectReportClick(object? sender, RoutedEventArgs e)
    {
        var report = (sender as Button)?.CommandParameter as ReportItem ??
                     (sender as Button)?.DataContext as ReportItem;

        if (report != null)
        {
            var grid = _owner.FindControl<DataGrid>("ReportsDataGrid");
            if (grid != null) grid.SelectedItem = report;
        }

        if (report != null && ViewModel != null)
        {
            var rejectDialog = new RejectReportDialog(report);
            await rejectDialog.ShowDialog(_owner);

            if (rejectDialog.IsConfirmed)
            {
                if (ViewModel.Session != null && ViewModel.Session.IsAuthenticated)
                {
                    var (success, msg) = await _reportWorkflowService.RejectApprovalReportAsync(ViewModel.Session, report, rejectDialog.RejectionReason);
                    if (!success)
                    {
                        var errDialog = new RejectionReasonDialog(
                            report,
                            title: "Lỗi từ chối báo cáo",
                            subTitle: "Không thể hoàn tất thao tác từ chối trên hệ thống IOC",
                            reasonLabel: "Chi tiết lỗi:",
                            content: msg,
                            icon: "⚠️",
                            headerBg: "#FEF2F2",
                            headerBorder: "#FECACA",
                            headerFg: "#DC2626"
                        );
                        await errDialog.ShowDialog(_owner);
                        return;
                    }
                }

                var successDialog = new RejectionReasonDialog(
                    report,
                    title: "Từ chối báo cáo thành công",
                    subTitle: "Báo cáo đã chuyển về mục \"Nhập báo cáo số liệu\"",
                    reasonLabel: "Lý do từ chối đã gửi:",
                    content: !string.IsNullOrWhiteSpace(rejectDialog.RejectionReason) ? rejectDialog.RejectionReason : "Báo cáo đã bị từ chối và yêu cầu nhập lại số liệu.",
                    icon: "🚫",
                    headerBg: "#FEF2F2",
                    headerBorder: "#FECACA",
                    headerFg: "#DC2626"
                );
                await successDialog.ShowDialog(_owner);

                // Tự động tải lại danh sách từ API
                await ViewModel.RefreshCurrentTabAsync();
            }
        }
    }

    public async void OnShowRejectionReasonClick(object? sender, RoutedEventArgs e)
    {
        var report = (sender as Button)?.CommandParameter as ReportItem ??
                     (sender as Button)?.DataContext as ReportItem;

        if (report != null)
        {
            var grid = _owner.FindControl<DataGrid>("ReportsDataGrid");
            if (grid != null) grid.SelectedItem = report;
            MarkNotificationReadIfApplicable(report);
            var dialog = new RejectionReasonDialog(report);
            await dialog.ShowDialog(_owner);
        }
    }

    public async void OnShowOpinionClick(object? sender, RoutedEventArgs e)
    {
        var report = (sender as Button)?.CommandParameter as ReportItem ??
                     (sender as Button)?.DataContext as ReportItem;

        if (report != null)
        {
            var grid = _owner.FindControl<DataGrid>("ReportsDataGrid");
            if (grid != null) grid.SelectedItem = report;
            MarkNotificationReadIfApplicable(report);
        }

        if (report != null)
        {
            var opinion = !string.IsNullOrWhiteSpace(report.SubmitOpinion) ? report.SubmitOpinion : report.Note;
            var dialog = new RejectionReasonDialog(
                report,
                title: "Ý kiến khi trình lãnh đạo",
                subTitle: "Nội dung ghi chú do người lập biểu mẫu nhập khi bấm Trình lãnh đạo",
                reasonLabel: "Nội dung ý kiến:",
                content: opinion,
                icon: "💬",
                headerBg: "#F5F3FF",
                headerBorder: "#DDD6FE",
                headerFg: "#6D28D9"
            );
            await dialog.ShowDialog(_owner);
        }
    }

    public async void OnRequestCorrectionClick(object? sender, RoutedEventArgs e)
    {
        var report = (sender as Button)?.CommandParameter as ReportItem ??
                     (sender as Button)?.DataContext as ReportItem;

        if (report != null)
        {
            var grid = _owner.FindControl<DataGrid>("ReportsDataGrid");
            if (grid != null) grid.SelectedItem = report;
            MarkNotificationReadIfApplicable(report);
        }

        if (report != null && ViewModel != null)
        {
            if (ViewModel.Session != null && ViewModel.Session.IsAuthenticated)
            {
                var (success, msg) = await _reportWorkflowService.RequestCorrectionAsync(ViewModel.Session, report, "");
                if (!success)
                {
                    ViewModel.StatusMessage = $"Lỗi gửi yêu cầu đính chính: {msg}";
                    var errorDialog = new RejectionReasonDialog(
                        report,
                        title: "Lỗi gửi yêu cầu đính chính",
                        subTitle: "Không thể hoàn tất gửi yêu cầu lên hệ thống IOC",
                        reasonLabel: "Chi tiết lỗi:",
                        content: msg,
                        icon: "⚠️",
                        headerBg: "#FEF2F2",
                        headerBorder: "#FECACA",
                        headerFg: "#DC2626"
                    );
                    await errorDialog.ShowDialog(_owner);
                    return;
                }
            }

            var dialog = new RejectionReasonDialog(
                report,
                title: "Yêu cầu đính chính thành công",
                subTitle: "Gửi yêu cầu xin đính chính số liệu lên đơn vị quản lý",
                reasonLabel: "Thông báo chi tiết:",
                content: $"Đã gửi thành công yêu cầu đính chính số liệu cho biểu mẫu \"{report.ObjName}\" ({report.TimeName}) lên hệ thống IOC Tỉnh.\nĐơn vị quản lý cấp trên sẽ xem xét và mở lại quyền sửa đổi số liệu cho biểu mẫu.",
                icon: "🔄",
                headerBg: "#FFF7ED",
                headerBorder: "#FED7AA",
                headerFg: "#EA580C"
            );
            await dialog.ShowDialog(_owner);

            // Tự động tải lại danh sách từ API
            await ViewModel.RefreshCurrentTabAsync();
        }
    }

    public async void OnApproveReportClick(object? sender, RoutedEventArgs e)
    {
        var report = (sender as Button)?.CommandParameter as ReportItem ??
                     (sender as Button)?.DataContext as ReportItem;

        if (report != null)
        {
            var grid = _owner.FindControl<DataGrid>("ReportsDataGrid");
            if (grid != null) grid.SelectedItem = report;
            MarkNotificationReadIfApplicable(report);
        }

        if (report != null && ViewModel != null)
        {
            if (ViewModel.Session != null && ViewModel.Session.IsAuthenticated)
            {
                var (success, msg) = await _reportWorkflowService.ApproveReportAsync(ViewModel.Session, report);
                if (!success)
                {
                    var errDialog = new RejectionReasonDialog(
                        report,
                        title: "Lỗi phê duyệt báo cáo",
                        subTitle: "Không thể hoàn tất phê duyệt trên hệ thống IOC",
                        reasonLabel: "Chi tiết lỗi:",
                        content: msg,
                        icon: "⚠️",
                        headerBg: "#FEF2F2",
                        headerBorder: "#FECACA",
                        headerFg: "#DC2626"
                    );
                    await errDialog.ShowDialog(_owner);
                    return;
                }
            }

            var dialog = new RejectionReasonDialog(
                report,
                title: "Phê duyệt báo cáo thành công",
                subTitle: "Báo cáo đã được chuyển sang trạng thái \"Báo cáo đã được duyệt\"",
                reasonLabel: "Thông báo chi tiết:",
                content: $"Biểu mẫu \"{report.ObjName}\" kỳ {report.TimeName} của đơn vị {report.OrgName} đã được phê duyệt thành công trên hệ thống IOC.",
                icon: "✅",
                headerBg: "#DCFCE7",
                headerBorder: "#86EFAC",
                headerFg: "#15803D"
            );
            await dialog.ShowDialog(_owner);

            // Tự động tải lại danh sách từ API
            await ViewModel.RefreshCurrentTabAsync();
        }
    }

    public async void OnApproveCorrectionClick(object? sender, RoutedEventArgs e)
    {
        var report = (sender as Button)?.CommandParameter as ReportItem ??
                     (sender as Button)?.DataContext as ReportItem;

        if (report != null)
        {
            var grid = _owner.FindControl<DataGrid>("ReportsDataGrid");
            if (grid != null) grid.SelectedItem = report;
        }

        if (report == null || ViewModel == null) return;

        var dialog = new ApproveCorrectionDialog(report);
        await dialog.ShowDialog(_owner);

        if (dialog.Decision == CorrectionDecision.Cancel)
        {
            return;
        }

        if (dialog.Decision == CorrectionDecision.Agree)
        {
            // PHƯƠNG ÁN 1: ĐỒNG Ý -> Trả lại cho đơn vị giao
            if (ViewModel.Session != null && ViewModel.Session.IsAuthenticated)
            {
                var (success, msg) = await _reportWorkflowService.ApproveCorrectionRequestAsync(
                    ViewModel.Session, report, dialog.ResponseNote);
                if (!success)
                {
                    var errDialog = new RejectionReasonDialog(
                        report,
                        title: "Lỗi duyệt đính chính",
                        subTitle: "Không thể hoàn tất duyệt yêu cầu đính chính",
                        reasonLabel: "Chi tiết lỗi:",
                        content: msg,
                        icon: "⚠️",
                        headerBg: "#FEF2F2",
                        headerBorder: "#FECACA",
                        headerFg: "#DC2626"
                    );
                    await errDialog.ShowDialog(_owner);
                    return;
                }
            }

            await ViewModel.NotificationCenter.MarkCorrectionRequestNotificationsAsReadForReportAsync(report);

            var successDialog = new RejectionReasonDialog(
                report,
                title: "Duyệt yêu cầu đính chính thành công",
                subTitle: "Báo cáo đã chuyển sang trạng thái \"Báo cáo cần đính chính\"",
                reasonLabel: "Thông báo chi tiết:",
                content: $"Đã duyệt yêu cầu xin đính chính số liệu cho biểu mẫu \"{report.ObjName}\" kỳ {report.TimeName} của đơn vị {report.OrgName}.\nBáo cáo đã được trả lại cho đơn vị để chỉnh sửa số liệu và không còn nằm trong danh sách cần duyệt.",
                icon: "🔄",
                headerBg: "#FFF7ED",
                headerBorder: "#FED7AA",
                headerFg: "#EA580C"
            );
            await successDialog.ShowDialog(_owner);

            // Tự động tải lại danh sách từ API
            await ViewModel.RefreshCurrentTabAsync();
        }
        else if (dialog.Decision == CorrectionDecision.Disagree)
        {
            // PHƯƠNG ÁN 2: KHÔNG ĐỒNG Ý -> Báo cáo vẫn giữ nguyên trạng thái, nút yêu cầu đính chính không còn nữa
            if (ViewModel.Session != null && ViewModel.Session.IsAuthenticated)
            {
                var (success, msg) = await _reportWorkflowService.RejectCorrectionRequestAsync(
                    ViewModel.Session, report, dialog.ResponseNote);
                if (!success)
                {
                    var errDialog = new RejectionReasonDialog(
                        report,
                        title: "Lỗi từ chối đính chính",
                        subTitle: "Không thể hoàn tất từ chối yêu cầu đính chính trên hệ thống",
                        reasonLabel: "Chi tiết lỗi:",
                        content: msg,
                        icon: "⚠️",
                        headerBg: "#FEF2F2",
                        headerBorder: "#FECACA",
                        headerFg: "#DC2626"
                    );
                    await errDialog.ShowDialog(_owner);
                    return;
                }
            }

            await ViewModel.NotificationCenter.MarkCorrectionRequestNotificationsAsReadForReportAsync(report);

            var noticeDialog = new RejectionReasonDialog(
                report,
                title: "Từ chối yêu cầu đính chính",
                subTitle: "Báo cáo vẫn giữ nguyên trạng thái đã duyệt",
                reasonLabel: "Thông báo chi tiết:",
                content: $"Đã từ chối yêu cầu xin đính chính số liệu cho biểu mẫu \"{report.ObjName}\" kỳ {report.TimeName}.\nBáo cáo tiếp tục giữ nguyên trạng thái \"Báo cáo đã được duyệt\" và nút yêu cầu đính chính đã được gỡ bỏ.",
                icon: "ℹ️",
                headerBg: "#EFF6FF",
                headerBorder: "#BFDBFE",
                headerFg: "#1E40AF"
            );
            await noticeDialog.ShowDialog(_owner);

            // Tự động tải lại danh sách từ API
            await ViewModel.RefreshCurrentTabAsync();
        }
    }

    public async void OnApprovalRejectClick(object? sender, RoutedEventArgs e)
    {
        var report = (sender as Button)?.CommandParameter as ReportItem ?? 
                     (sender as Button)?.DataContext as ReportItem;

        if (report != null)
        {
            var grid = _owner.FindControl<DataGrid>("ReportsDataGrid");
            if (grid != null) grid.SelectedItem = report;
            MarkNotificationReadIfApplicable(report);
        }

        if (report != null && ViewModel != null)
        {
            var rejectDialog = new RejectReportDialog(report);
            await rejectDialog.ShowDialog(_owner);

            if (rejectDialog.IsConfirmed)
            {
                if (ViewModel.Session != null && ViewModel.Session.IsAuthenticated)
                {
                    var (success, msg) = await _reportWorkflowService.RejectApprovalReportAsync(ViewModel.Session, report, rejectDialog.RejectionReason);
                    if (!success)
                    {
                        var errDialog = new RejectionReasonDialog(
                            report,
                            title: "Lỗi từ chối báo cáo",
                            subTitle: "Không thể hoàn tất thao tác từ chối trên hệ thống IOC",
                            reasonLabel: "Chi tiết lỗi:",
                            content: msg,
                            icon: "⚠️",
                            headerBg: "#FEF2F2",
                            headerBorder: "#FECACA",
                            headerFg: "#DC2626"
                        );
                        await errDialog.ShowDialog(_owner);
                        return;
                    }
                }

                var successDialog = new RejectionReasonDialog(
                    report,
                    title: "Từ chối báo cáo thành công",
                    subTitle: "Báo cáo đã chuyển sang trạng thái bị từ chối và trả lại cho đơn vị",
                    reasonLabel: "Lý do từ chối đã gửi:",
                    content: !string.IsNullOrWhiteSpace(rejectDialog.RejectionReason) ? rejectDialog.RejectionReason : "Báo cáo đã bị từ chối và yêu cầu đơn vị chỉnh sửa lại số liệu.",
                    icon: "🚫",
                    headerBg: "#FEF2F2",
                    headerBorder: "#FECACA",
                    headerFg: "#DC2626"
                );
                await successDialog.ShowDialog(_owner);

                // Tự động tải lại danh sách từ API
                await ViewModel.RefreshCurrentTabAsync();
            }
        }
    }
}
