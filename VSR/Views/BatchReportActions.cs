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

internal sealed class BatchReportActions
{
    private readonly Window _owner;
    private readonly Func<MainViewModel?> _viewModel;
    private readonly Action<string, string, string> _showNotification;
    private readonly VSR.Services.ReportWorkflowService _reportWorkflowService = new();
    private MainViewModel? ViewModel => _viewModel();
    private void ShowBatchNotification(string title, string subTitle, string content = "") => _showNotification(title, subTitle, content);

    public BatchReportActions(Window owner, Func<MainViewModel?> viewModel,
        Action<string, string, string> showNotification)
    {
        _owner = owner;
        _viewModel = viewModel;
        _showNotification = showNotification;
    }

    private async Task ExecuteBatchAggregateAsync(bool onlyApproved)
    {
        if (ViewModel == null) return;

        var selected = ViewModel.ReportList.GetAllSelectedReports().Where(r => r.IsAggregateCategory || r.IsInputCategory).ToList();
        var targetReports = selected.Count > 0
            ? selected
            : ViewModel.ReportList.GetAllActualFilteredReports().Where(r => r.IsAggregateCategory || r.IsInputCategory).ToList();

        if (targetReports.Count == 0)
        {
            ShowBatchNotification(title: "Không có báo cáo", subTitle: "Không tìm thấy biểu mẫu báo cáo nào trong danh sách để tổng hợp", content: "Danh sách hiện tại không có báo cáo nào thuộc mục Tổng hợp hoặc Nhập liệu. Vui lòng kiểm tra lại bộ lọc.");
            return;
        }

        var modeTitle = onlyApproved ? "đã duyệt" : "tất cả";
        var (successCount, failCount, errorMessages) = await ViewModel.BatchAggregateSelectedReportsAsync(onlyApproved: onlyApproved);

        ShowBatchNotification(title: failCount == 0 ? $"Tổng hợp hàng loạt ({modeTitle}) thành công" : $"Hoàn tất tổng hợp ({modeTitle}) có cảnh báo", subTitle: $"Đã xử lý xong {targetReports.Count} báo cáo (Thành công: {successCount}, Thất bại: {failCount})", content: failCount == 0
                ? $"Đã tổng hợp số liệu trực tiếp từ API IOC và lưu thành công cho toàn bộ {successCount} biểu mẫu báo cáo!"
                : $"Thành công: {successCount} báo cáo.\nThất bại ({failCount} báo cáo):\n" + string.Join("\n", errorMessages.Take(10)));
    }

    public void OnBatchAggregateApprovedClick(object? sender, RoutedEventArgs e)
    {
        _ = ExecuteBatchAggregateAsync(onlyApproved: true);
    }

    public void OnBatchAggregateAllClick(object? sender, RoutedEventArgs e)
    {
        _ = ExecuteBatchAggregateAsync(onlyApproved: false);
    }

    public async void OnSubmitMultipleAggregateReportsToLeaderClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel?.Session == null || !ViewModel.Session.IsAuthenticated) return;

        var selected = ViewModel.ReportList.GetAllSelectedReports().Where(r => r.IsAggregateCategory).ToList();
        var targetReports = selected.Count > 0
            ? selected
            : ViewModel.ReportList.GetAllActualFilteredReports().Where(r => r.IsAggregateCategory).ToList();

        if (targetReports.Count == 0)
        {
            ShowBatchNotification(title: "Chưa chọn báo cáo", subTitle: "Vui lòng tích chọn ít nhất một biểu mẫu tổng hợp để trình báo cáo", content: "Tích chọn các báo cáo tổng hợp tại cột đầu tiên (hoặc để trống để trình tất cả báo cáo đang hiển thị), sau đó bấm nút \"Trình báo cáo (Hàng loạt)\".");
            return;
        }

        var summary = new ReportItem { ObjName = $"{targetReports.Count} biểu mẫu tổng hợp đã chọn", TimeName = "Trình cùng ý kiến" };
        var dialog = new SubmitToLeaderDialog(summary, 0, 0);
        await dialog.ShowDialog(_owner);
        if (!dialog.IsConfirmed) return;

        var (success, message) = await _reportWorkflowService.SubmitReportsToLeaderAsync(ViewModel.Session, targetReports, dialog.OpinionText);
        if (!success)
        {
            ShowBatchNotification("Lỗi trình báo cáo hàng loạt", "Không thể trình danh sách báo cáo tổng hợp lên IOC", message);
            return;
        }

        // Đánh dấu các thông báo liên quan sang Đã đọc
        _ = ViewModel.NotificationCenter.MarkNotificationsAsReadForReportsAsync(targetReports);

        ShowBatchNotification("Trình báo cáo hàng loạt thành công", $"Đã trình {targetReports.Count} báo cáo tổng hợp", message);

        // Tự động tải lại danh sách từ API
        await ViewModel.RefreshCurrentTabAsync();
    }

    public async void OnSubmitMultipleReportsToLeaderClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel?.Session == null || !ViewModel.Session.IsAuthenticated) return;

        var selected = ViewModel.ReportList.GetAllSelectedReports().Where(r => r.IsInputCategory).ToList();
        if (selected.Count == 0)
        {
            ShowBatchNotification(title: "Chưa chọn báo cáo", subTitle: "Vui lòng tích chọn ít nhất một báo cáo cần trình lãnh đạo", content: "Tích chọn các báo cáo tại cột đầu tiên, sau đó bấm nút \"Trình lãnh đạo hàng loạt\".");
            return;
        }

        var summary = new ReportItem { ObjName = $"{selected.Count} báo cáo đã chọn", TimeName = "Trình cùng ý kiến" };
        var dialog = new SubmitToLeaderDialog(summary, 0, 0);
        await dialog.ShowDialog(_owner);
        if (!dialog.IsConfirmed) return;

        var (success, message) = await _reportWorkflowService.SubmitReportsToLeaderAsync(ViewModel.Session, selected, dialog.OpinionText);
        if (!success)
        {
            ShowBatchNotification("Lỗi trình lãnh đạo hàng loạt", "Không thể trình danh sách báo cáo lên IOC", message);
            return;
        }

        // Đánh dấu các thông báo liên quan sang Đã đọc
        _ = ViewModel.NotificationCenter.MarkNotificationsAsReadForReportsAsync(selected);

        ShowBatchNotification("Trình lãnh đạo hàng loạt thành công", $"Đã trình {selected.Count} báo cáo", message);

        // Tự động tải lại danh sách từ API
        await ViewModel.RefreshCurrentTabAsync();
    }

    public async void OnRejectMultipleSubmitReportsClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel?.Session == null || !ViewModel.Session.IsAuthenticated) return;

        var successfulReports = new List<ReportItem>();
        var selected = ViewModel.ReportList.GetAllSelectedReports().Where(r => r.IsSubmitCategory).ToList();
        if (selected.Count == 0)
        {
            ShowBatchNotification("Chưa chọn báo cáo", "Vui lòng tích chọn ít nhất một báo cáo để từ chối", "Tích chọn các báo cáo tại cột đầu tiên rồi bấm \"Từ chối nhiều báo cáo\".");
            return;
        }

        var dialog = new RejectReportDialog(selected.Count);
        await dialog.ShowDialog(_owner);
        if (!dialog.IsConfirmed) return;

        var (success, message) = await _reportWorkflowService.RejectReportsAsync(ViewModel.Session, selected, dialog.RejectionReason, successfulReports);
        if (!success)
        {
            ShowBatchNotification("Lỗi từ chối nhiều báo cáo", "Không thể hoàn tất thao tác trên IOC", message);
            return;
        }

        _ = ViewModel.NotificationCenter.MarkNotificationsAsReadForReportsAsync(successfulReports);
        ShowBatchNotification("Từ chối nhiều báo cáo thành công", $"Đã trả lại {selected.Count} báo cáo", message);

        // Tự động tải lại danh sách từ API
        await ViewModel.RefreshCurrentTabAsync();
    }

    public async void OnSendMultipleReportsClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;

        var selected = ViewModel.ReportList.GetAllSelectedReports().Where(r => r.IsSubmitCategory).ToList();
        if (selected.Count == 0)
        {
            ShowBatchNotification(title: "Chưa chọn báo cáo", subTitle: "Vui lòng chọn ít nhất một báo cáo để thực hiện gửi", content: "Bạn chưa tích chọn báo cáo nào trong danh sách. Hãy tích chọn vào ô vuông ở đầu các dòng báo cáo cần gửi (hoặc tích ô trên thanh tiêu đề để chọn tất cả), sau đó bấm \"Gửi nhiều báo cáo\".");
            return;
        }

        if (ViewModel.Session != null && ViewModel.Session.IsAuthenticated)
        {
            var (success, msg) = await _reportWorkflowService.SendReportsAsync(ViewModel.Session, selected);
            if (!success)
            {
                ShowBatchNotification(title: "Lỗi gửi báo cáo", subTitle: "Không thể hoàn tất gửi danh sách báo cáo lên hệ thống IOC", content: msg);
                return;
            }
        }

        // Đánh dấu các thông báo liên quan sang Đã đọc
        _ = ViewModel?.NotificationCenter.MarkNotificationsAsReadForReportsAsync(selected);

        ShowBatchNotification(title: "Gửi nhiều báo cáo thành công", subTitle: $"Đã chuyển {selected.Count} báo cáo sang trạng thái \"Báo cáo đã được gửi\"", content: $"Đã gửi thành công tổng cộng {selected.Count} biểu mẫu báo cáo lên hệ thống IOC Tỉnh. Bạn có thể theo dõi tiến độ phê duyệt tại mục \"Theo dõi trạng thái báo cáo\".");

        // Tự động tải lại danh sách từ API
        if (ViewModel != null)
        {
            await ViewModel.RefreshCurrentTabAsync();
        }
    }

    public async void OnRequestMultipleCorrectionsClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel?.Session is not { IsAuthenticated: true } session) return;

        var allSelected = ViewModel.ReportList.GetAllSelectedReports()
            .Where(r => r.IsTrackingCategory)
            .ToList();
        if (allSelected.Count == 0)
        {
            ShowBatchNotification(
                "Chưa chọn báo cáo",
                "Vui lòng tích chọn ít nhất một báo cáo cần yêu cầu đính chính",
                "Tích chọn các báo cáo tại cột đầu tiên rồi bấm \"Yêu cầu đính chính\".");
            return;
        }

        var eligibleCount = allSelected.Count(r => r.CanRequestCorrection);
        if (eligibleCount == 0)
        {
            ShowBatchNotification(
                "Không có báo cáo hợp lệ",
                "Các báo cáo đã chọn hiện không thể yêu cầu đính chính",
                "Chỉ các báo cáo ở mục Trạng thái báo cáo đã gửi, đang ở trạng thái đã gửi/đã duyệt và chưa có yêu cầu đính chính mới được xử lý.");
            return;
        }

        var result = await _reportWorkflowService.RequestCorrectionsAsync(session, allSelected, maxConcurrency: 4);

        if (result.SuccessCount > 0)
        {
            _ = ViewModel.NotificationCenter.MarkNotificationsAsReadForReportsAsync(result.SuccessfulReports);
            await ViewModel.RefreshCurrentTabAsync();
        }

        if (result.FailureCount == 0)
        {
            var skippedText = result.SkippedCount > 0
                ? $" Bỏ qua {result.SkippedCount} báo cáo không đủ điều kiện."
                : string.Empty;
            ShowBatchNotification(
                "Yêu cầu đính chính hàng loạt thành công",
                $"Đã gửi yêu cầu cho {result.SuccessCount} báo cáo",
                $"Đã gửi thành công {result.SuccessCount} yêu cầu đính chính bằng các request riêng lẻ tới IOC (tối đa 4 request đồng thời).{skippedText}");
            return;
        }

        var failureDetails = string.Join("\n", result.Failures.Take(8)
            .Select(x => $"• {x.Report.ObjName} ({x.Report.TimeName}): {x.Message}"));
        var title = result.SuccessCount > 0
            ? "Yêu cầu đính chính hoàn tất có lỗi"
            : "Lỗi yêu cầu đính chính hàng loạt";
        ShowBatchNotification(
            title,
            $"Thành công: {result.SuccessCount}, thất bại: {result.FailureCount}, bỏ qua: {result.SkippedCount}",
            failureDetails);
    }

    public async void OnApproveMultipleReportsClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;

        var allSelected = ViewModel.ReportList.GetAllSelectedReports().Where(r => r.IsApprovalCategory).ToList();
        if (allSelected.Count == 0)
        {
            ShowBatchNotification(title: "Chưa chọn báo cáo", subTitle: "Vui lòng tích chọn ít nhất 1 biểu mẫu báo cáo để thực hiện phê duyệt", content: "Bạn có thể tích chọn vào các ô vuông ở đầu mỗi dòng hoặc tích ô chọn ở tiêu đề bảng để chọn tất cả báo cáo cần duyệt.");
            return;
        }

        // Lọc ra những báo cáo thực sự ở trạng thái "Đã gửi" (State 3) để duyệt
        var selected = allSelected.Where(r => r.StateId == 3 || r.Status is "3" or "3.0" || r.DisplayStatusName.Contains("đã gửi")).ToList();

        // Những báo cáo đã ở trạng thái "Đã duyệt" (State 4)
        var alreadyApproved = allSelected.Where(r => r.StateId == 4 || r.Status is "4" or "4.0" || r.DisplayStatusName.Contains("đã duyệt") || r.DisplayStatusName.Contains("phê duyệt")).ToList();

        if (selected.Count == 0)
        {
            if (alreadyApproved.Count > 0)
            {
                ShowBatchNotification(title: "Báo cáo đã được duyệt", subTitle: "Tất cả các báo cáo bạn chọn đều đã được phê duyệt trước đó.", content: $"Bạn đã chọn {alreadyApproved.Count} báo cáo, nhưng tất cả đều ở trạng thái 'Báo cáo đã được duyệt'. Hệ thống sẽ không thực hiện duyệt lại.");
            }
            else
            {
                ShowBatchNotification(title: "Không có báo cáo hợp lệ để duyệt", subTitle: "Các báo cáo đã chọn không ở trạng thái \"Đã gửi\".", content: "Chỉ các báo cáo ở trạng thái \"Đã gửi\" (chờ duyệt) mới có thể thực hiện phê duyệt.");
            }
            return;
        }

        var successfulReports = new List<ReportItem>();
        if (ViewModel.Session != null && ViewModel.Session.IsAuthenticated)
        {
            var (success, msg) = await _reportWorkflowService.ApproveReportsAsync(ViewModel.Session, selected, successfulReports);
            if (!success)
            {
                ShowBatchNotification(title: "Lỗi phê duyệt báo cáo", subTitle: "Không thể hoàn tất phê duyệt danh sách báo cáo lên hệ thống IOC", content: msg);
                return;
            }
        }

        // Đánh dấu các thông báo liên quan sang Đã đọc
        _ = ViewModel?.NotificationCenter.MarkNotificationsAsReadForReportsAsync(successfulReports);

        ShowBatchNotification(title: "Phê duyệt nhiều báo cáo thành công", subTitle: $"Đã chuyển {selected.Count} báo cáo sang trạng thái \"Báo cáo đã được duyệt\"", content: $"Đã phê duyệt thành công tổng cộng {selected.Count} biểu mẫu báo cáo trên hệ thống IOC. Các đơn vị cấp dưới đã có thể xem trạng thái báo cáo đã được duyệt.");

        // Tự động tải lại danh sách từ API
        if (ViewModel != null)
        {
            await ViewModel.RefreshCurrentTabAsync();
        }
    }

    public async void OnBatchCorrectionClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;

        var selected = ViewModel.ReportList.GetAllSelectedReports().Where(r => r.IsApprovalCategory && r.CorrectionReq > 0).ToList();
        if (selected.Count == 0)
        {
            ShowBatchNotification(title: "Chưa chọn báo cáo có yêu cầu đính chính", subTitle: "Vui lòng tích chọn các báo cáo đang có yêu cầu xin đính chính số liệu (có icon 📝)", content: "Bạn chưa tích chọn báo cáo nào có cờ xin đính chính số liệu. Hãy tích chọn vào ô vuông ở đầu các dòng báo cáo có icon 📝, sau đó bấm \"Duyệt nhiều yêu cầu đính chính\".");
            return;
        }

        var dialog = new ApproveCorrectionDialog(selected);
        await dialog.ShowDialog(_owner);

        if (dialog.Decision == CorrectionDecision.Cancel)
        {
            return;
        }

        bool agree = dialog.Decision == CorrectionDecision.Agree;

        if (ViewModel.Session != null && ViewModel.Session.IsAuthenticated)
        {
            var (successCount, failCount, msg, successfulReports) = await _reportWorkflowService.BatchProcessCorrectionRequestsAsync(
                ViewModel.Session, selected, agree, dialog.ResponseNote);

            if (failCount > 0 && successCount == 0)
            {
                ShowBatchNotification(title: "Lỗi xử lý yêu cầu đính chính", subTitle: "Không thể hoàn tất xử lý danh sách yêu cầu đính chính", content: msg);
                return;
            }

            if (successfulReports.Count > 0)
            {
                _ = ViewModel.NotificationCenter.MarkNotificationsAsReadForReportsAsync(successfulReports);
            }
        }

        if (agree)
        {
            ShowBatchNotification(title: "Duyệt yêu cầu đính chính thành công", subTitle: $"Đã chuyển {selected.Count} báo cáo sang trạng thái \"Báo cáo cần đính chính\"", content: $"Đã duyệt yêu cầu xin đính chính số liệu cho toàn bộ {selected.Count} biểu mẫu báo cáo đã chọn.\nCác báo cáo này đã được trả lại cho các đơn vị cấp dưới để mở lại quyền nhập số liệu và không còn nằm trong danh sách cần duyệt.");

            // Tự động tải lại danh sách từ API
            await ViewModel.RefreshCurrentTabAsync();
        }
        else
        {
            ShowBatchNotification(title: "Từ chối yêu cầu đính chính", subTitle: $"Đã từ chối yêu cầu đính chính của {selected.Count} báo cáo", content: $"Đã từ chối yêu cầu xin đính chính số liệu cho {selected.Count} biểu mẫu báo cáo đã chọn.\nCác báo cáo này tiếp tục giữ nguyên trạng thái \"Báo cáo đã được duyệt\" và cờ yêu cầu đính chính đã được gỡ bỏ.");

            // Tự động tải lại danh sách từ API
            await ViewModel.RefreshCurrentTabAsync();
        }
    }

    public async void OnRejectMultipleReportsClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;

        var successfulReports = new List<ReportItem>();
        var selected = ViewModel.ReportList.GetAllSelectedReports().Where(r => r.IsApprovalCategory).ToList();
        if (selected.Count == 0)
        {
            ShowBatchNotification(title: "Chưa chọn báo cáo", subTitle: "Vui lòng tích chọn các báo cáo cần từ chối", content: "Vui lòng tích vào ô chọn ở đầu mỗi dòng báo cáo để thực hiện từ chối hàng loạt.");
            return;
        }

        var rejectDialog = new RejectReportDialog(selected.Count);
        await rejectDialog.ShowDialog(_owner);

        if (rejectDialog.IsConfirmed)
        {
            if (ViewModel.Session != null && ViewModel.Session.IsAuthenticated)
            {
                var (success, msg) = await _reportWorkflowService.RejectReportsAsync(ViewModel.Session, selected, rejectDialog.RejectionReason, successfulReports);
                if (!success)
                {
                    ShowBatchNotification(title: "Lỗi từ chối nhiều báo cáo", subTitle: "Không thể hoàn tất từ chối các báo cáo trên hệ thống IOC", content: msg);
                    return;
                }
            }

            _ = ViewModel.NotificationCenter.MarkNotificationsAsReadForReportsAsync(successfulReports);
            ShowBatchNotification(title: "Từ chối báo cáo thành công", subTitle: $"Đã từ chối {selected.Count} báo cáo", content: $"Đã hoàn tất từ chối {selected.Count} báo cáo đã chọn trên hệ thống IOC trong 1 lần gọi API duy nhất.\nCác báo cáo này đã được chuyển về trạng thái bị từ chối.");

            // Tự động tải lại danh sách từ API
            await ViewModel.RefreshCurrentTabAsync();
        }
    }
}
