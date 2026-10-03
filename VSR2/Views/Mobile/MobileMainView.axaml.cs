using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using VSR.Models;
using VSR.Services;
using VSR.ViewModels;

namespace VSR.Views.Mobile;

public partial class MobileMainView : UserControl
{
    private bool _initialized;
    private ReportItem? _selectedMobileGroup;

    public MobileMainView()
    {
        InitializeComponent();
        if (DataContext == null)
        {
            DataContext = new MainViewModel();
        }
        SetupDetailView();
        AttachedToVisualTree += OnAttachedToVisualTree;
    }

    public MobileMainView(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        SetupDetailView();
        AttachedToVisualTree += OnAttachedToVisualTree;
    }

    private async void OnAttachedToVisualTree(object? sender, Avalonia.VisualTreeAttachmentEventArgs e)
    {
        if (_initialized || ViewModel == null) return;
        _initialized = true;
        await ViewModel.InitializeAsync();
    }

    private void SetupDetailView()
    {
        if (DetailViewPanel != null)
        {
            DetailViewPanel.BackRequested += async () =>
            {
                DetailViewPanel.IsVisible = false;
                if (ViewModel != null)
                {
                    await ViewModel.RefreshCurrentTabAsync();
                    RebindSelectedMobileGroup();
                }
            };
        }
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    private async void OnLoginButtonClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel != null)
        {
            ViewModel.LoginVM.IsAccountDropdownOpen = false;
            await ViewModel.LoginVM.ExecuteLoginAsync();
        }
    }

    private async void OnOpenReportDetailClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.DataContext is ReportItem report && ViewModel?.Session != null)
        {
            if (report.IsGroupHeader)
            {
                ShowGroupPeriods(report);
                return;
            }

            await OpenReportDetailAsync(report);
        }
    }

    private async void OnOpenCycleDetailClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.DataContext is ReportItem report && ViewModel?.Session != null)
            await OpenReportDetailAsync(report);
    }

    private async Task OpenReportDetailAsync(ReportItem report)
    {
        if (DetailViewPanel == null || ViewModel?.Session == null) return;
        var detailVm = new MobileReportDetailViewModel(report, ViewModel.Session);
        DetailViewPanel.DataContext = detailVm;
        DetailViewPanel.IsVisible = true;
        await detailVm.InitializeAsync();
    }

    private void ShowGroupPeriods(ReportItem group)
    {
        _selectedMobileGroup = group;
        if (GroupPeriodsTitle != null) GroupPeriodsTitle.Text = group.ObjName;
        if (GroupPeriodsCount != null) GroupPeriodsCount.Text = $"{group.ChildCount} chu kỳ";
        if (GroupPeriodsItems != null) GroupPeriodsItems.ItemsSource = group.GroupChildren;
        if (GroupPeriodsPanel != null) GroupPeriodsPanel.IsVisible = true;
    }

    private void RebindSelectedMobileGroup()
    {
        if (_selectedMobileGroup == null || ViewModel == null || GroupPeriodsPanel?.IsVisible != true) return;
        var groupName = ReportItem.CleanReportName(_selectedMobileGroup.ObjName);
        var refreshed = ViewModel.MobileReports.FirstOrDefault(r =>
            r.IsGroupHeader && string.Equals(ReportItem.CleanReportName(r.ObjName), groupName, StringComparison.OrdinalIgnoreCase));
        if (refreshed != null)
            ShowGroupPeriods(refreshed);
        else
            CloseGroupPeriods();
    }

    private void OnCloseGroupPeriodsClicked(object? sender, RoutedEventArgs e) => CloseGroupPeriods();

    private void CloseGroupPeriods()
    {
        if (GroupPeriodsPanel != null) GroupPeriodsPanel.IsVisible = false;
        if (GroupPeriodsItems != null) GroupPeriodsItems.ItemsSource = null;
        _selectedMobileGroup = null;
    }

    private void OnNavTabClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn)
        {
            int? tabIndex = btn.DataContext is MobileNavigationItem item
                ? item.Index
                : btn.Tag is string tagStr && int.TryParse(tagStr, out var parsed) ? parsed : null;
            if (tabIndex.HasValue && ViewModel != null)
            {
                CloseGroupPeriods();
                if (DetailViewPanel != null) DetailViewPanel.IsVisible = false;
                switch (tabIndex.Value)
                {
                    case 0: ViewModel.SelectInputTab(); break;
                    case 1: ViewModel.SelectSubmitTab(); break;
                    case 2: ViewModel.SelectTrackingTab(); break;
                    case 3: ViewModel.SelectApprovalTab(); break;
                    case 4: ViewModel.SelectAggregateTab(); break;
                    case 5: ViewModel.SelectExpiredTab(); break;
                }
            }
        }
    }

    private async void OnRefreshClicked(object? sender, RoutedEventArgs e)
    {
        if (ViewModel != null)
        {
            await ViewModel.RefreshCurrentTabAsync();
            RebindSelectedMobileGroup();
        }
    }

    private void OnLogoutClicked(object? sender, RoutedEventArgs e)
    {
        if (DetailViewPanel != null) DetailViewPanel.IsVisible = false;
        CloseGroupPeriods();
        if (NotificationDrawer != null) NotificationDrawer.IsVisible = false;
        ViewModel?.Logout();
    }

    private async void OnQuickApproveClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.DataContext is ReportItem report && ViewModel?.Session != null)
        {
            bool confirmed = await ShowConfirmDialogAsync(
                "Phê duyệt báo cáo",
                $"Bạn có chắc chắn muốn phê duyệt báo cáo:\n{report.ObjName} ({report.TimeName})?",
                "Phê duyệt",
                "#16A34A"
            );

            if (confirmed)
            {
                var service = new ReportWorkflowService();
                var (success, message) = await service.ApproveReportAsync(ViewModel.Session, report);
                if (success)
                {
                    await ShowAlertDialogAsync("Thành công", "Đã phê duyệt báo cáo thành công.");
                    await ViewModel.RefreshCurrentTabAsync();
                }
                else
                {
                    await ShowAlertDialogAsync("Thất bại", message ?? "Không thể phê duyệt báo cáo.");
                }
            }
        }
    }

    private async void OnQuickRejectClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.DataContext is ReportItem report && ViewModel?.Session != null)
        {
            string? reason = await ShowPromptDialogAsync(
                "Từ chối báo cáo",
                $"Nhập lý do từ chối báo cáo:\n{report.ObjName} ({report.TimeName})"
            );

            if (!string.IsNullOrWhiteSpace(reason))
            {
                var service = new ReportWorkflowService();
                var (success, message) = await service.RejectReportsAsync(ViewModel.Session, new List<ReportItem> { report }, reason);
                if (success)
                {
                    await ShowAlertDialogAsync("Thành công", "Đã từ chối và trả lại báo cáo thành công.");
                    await ViewModel.RefreshCurrentTabAsync();
                }
                else
                {
                    await ShowAlertDialogAsync("Thất bại", message ?? "Không thể từ chối báo cáo.");
                }
            }
        }
    }

    private void OnToggleNotificationsClicked(object? sender, RoutedEventArgs e)
    {
        if (NotificationDrawer != null)
        {
            NotificationDrawer.IsVisible = !NotificationDrawer.IsVisible;
        }
    }

    private void OnCloseNotificationDrawerClicked(object? sender, RoutedEventArgs e)
    {
        if (NotificationDrawer != null)
        {
            NotificationDrawer.IsVisible = false;
        }
    }

    private Task<bool> ShowConfirmDialogAsync(string title, string message, string confirmText, string confirmColor)
    {
        var tcs = new TaskCompletionSource<bool>();

        var overlay = this.FindControl<Border>("DialogOverlay");
        var titleBlock = this.FindControl<TextBlock>("DialogTitle");
        var msgBlock = this.FindControl<TextBlock>("DialogMessage");
        var confirmBtn = this.FindControl<Button>("DialogConfirmBtn");
        var cancelBtn = this.FindControl<Button>("DialogCancelBtn");
        var promptBox = this.FindControl<TextBox>("DialogPromptBox");

        if (overlay == null || titleBlock == null || msgBlock == null || confirmBtn == null || cancelBtn == null)
            return Task.FromResult(false);

        titleBlock.Text = title;
        msgBlock.Text = message;
        confirmBtn.Content = confirmText;
        if (promptBox != null) promptBox.IsVisible = false;

        EventHandler<RoutedEventArgs>? onConfirm = null;
        EventHandler<RoutedEventArgs>? onCancel = null;

        onConfirm = (_, _) =>
        {
            confirmBtn.Click -= onConfirm;
            cancelBtn.Click -= onCancel;
            overlay.IsVisible = false;
            tcs.TrySetResult(true);
        };

        onCancel = (_, _) =>
        {
            confirmBtn.Click -= onConfirm;
            cancelBtn.Click -= onCancel;
            overlay.IsVisible = false;
            tcs.TrySetResult(false);
        };

        confirmBtn.Click += onConfirm;
        cancelBtn.Click += onCancel;
        overlay.IsVisible = true;

        return tcs.Task;
    }

    private Task<string?> ShowPromptDialogAsync(string title, string message)
    {
        var tcs = new TaskCompletionSource<string?>();

        var overlay = this.FindControl<Border>("DialogOverlay");
        var titleBlock = this.FindControl<TextBlock>("DialogTitle");
        var msgBlock = this.FindControl<TextBlock>("DialogMessage");
        var confirmBtn = this.FindControl<Button>("DialogConfirmBtn");
        var cancelBtn = this.FindControl<Button>("DialogCancelBtn");
        var promptBox = this.FindControl<TextBox>("DialogPromptBox");

        if (overlay == null || titleBlock == null || msgBlock == null || confirmBtn == null || cancelBtn == null || promptBox == null)
            return Task.FromResult<string?>(null);

        titleBlock.Text = title;
        msgBlock.Text = message;
        confirmBtn.Content = "Xác nhận";
        promptBox.Text = "";
        promptBox.IsVisible = true;

        EventHandler<RoutedEventArgs>? onConfirm = null;
        EventHandler<RoutedEventArgs>? onCancel = null;

        onConfirm = (_, _) =>
        {
            confirmBtn.Click -= onConfirm;
            cancelBtn.Click -= onCancel;
            overlay.IsVisible = false;
            tcs.TrySetResult(promptBox.Text);
        };

        onCancel = (_, _) =>
        {
            confirmBtn.Click -= onConfirm;
            cancelBtn.Click -= onCancel;
            overlay.IsVisible = false;
            tcs.TrySetResult(null);
        };

        confirmBtn.Click += onConfirm;
        cancelBtn.Click += onCancel;
        overlay.IsVisible = true;

        return tcs.Task;
    }

    private Task ShowAlertDialogAsync(string title, string message)
    {
        var tcs = new TaskCompletionSource<bool>();

        var overlay = this.FindControl<Border>("DialogOverlay");
        var titleBlock = this.FindControl<TextBlock>("DialogTitle");
        var msgBlock = this.FindControl<TextBlock>("DialogMessage");
        var confirmBtn = this.FindControl<Button>("DialogConfirmBtn");
        var cancelBtn = this.FindControl<Button>("DialogCancelBtn");
        var promptBox = this.FindControl<TextBox>("DialogPromptBox");

        if (overlay == null || titleBlock == null || msgBlock == null || confirmBtn == null)
            return Task.CompletedTask;

        titleBlock.Text = title;
        msgBlock.Text = message;
        confirmBtn.Content = "Đồng ý";
        if (cancelBtn != null) cancelBtn.IsVisible = false;
        if (promptBox != null) promptBox.IsVisible = false;

        EventHandler<RoutedEventArgs>? onConfirm = null;
        onConfirm = (_, _) =>
        {
            confirmBtn.Click -= onConfirm;
            if (cancelBtn != null) cancelBtn.IsVisible = true;
            overlay.IsVisible = false;
            tcs.TrySetResult(true);
        };

        confirmBtn.Click += onConfirm;
        overlay.IsVisible = true;

        return tcs.Task;
    }
}
