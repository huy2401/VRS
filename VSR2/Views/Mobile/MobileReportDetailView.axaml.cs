using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using VSR.ViewModels;

namespace VSR.Views.Mobile;

public partial class MobileReportDetailView : UserControl
{
    public event Action? BackRequested;

    public MobileReportDetailView()
    {
        InitializeComponent();
    }

    private MobileReportDetailViewModel? ViewModel => DataContext as MobileReportDetailViewModel;

    private void OnBackClicked(object? sender, RoutedEventArgs e)
    {
        BackRequested?.Invoke();
    }

    private void OnUndoClicked(object? sender, RoutedEventArgs e)
    {
        if (ViewModel != null)
        {
            ViewModel.Undo();
        }
    }

    private async void OnSaveClicked(object? sender, RoutedEventArgs e)
    {
        if (ViewModel != null)
        {
            await ViewModel.SaveAsync();
        }
    }

    private async void OnGetPrePeriodClicked(object? sender, RoutedEventArgs e)
    {
        if (ViewModel != null)
        {
            await ViewModel.GetPrePeriodDataAsync();
        }
    }

    private async void OnAggregateClicked(object? sender, RoutedEventArgs e)
    {
        if (ViewModel != null)
        {
            await ViewModel.AggregateAsync();
        }
    }

    private async void OnViewUnitsStatusClicked(object? sender, RoutedEventArgs e)
    {
        if (ViewModel != null && UnitsStatusDrawer != null && UnitsStatusList != null)
        {
            UnitsStatusDrawer.IsVisible = true;
            var units = await ViewModel.GetAssignedUnitsStatusAsync();
            UnitsStatusList.ItemsSource = units;
        }
    }

    private void OnCloseUnitsStatusDrawerClicked(object? sender, RoutedEventArgs e)
    {
        if (UnitsStatusDrawer != null)
        {
            UnitsStatusDrawer.IsVisible = false;
        }
    }

    private void OnSubmitToLeaderClicked(object? sender, RoutedEventArgs e)
    {
        if (SubmitConfirmOverlay != null)
        {
            SubmitConfirmOverlay.IsVisible = true;
            if (SubmitOpinionBox != null)
            {
                SubmitOpinionBox.Text = string.Empty;
            }
        }
    }

    private void OnCancelSubmitClicked(object? sender, RoutedEventArgs e)
    {
        if (SubmitConfirmOverlay != null)
        {
            SubmitConfirmOverlay.IsVisible = false;
        }
    }

    private async void OnConfirmSubmitClicked(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;

        if (SubmitConfirmOverlay != null)
        {
            SubmitConfirmOverlay.IsVisible = false;
        }

        // Lưu trước khi trình
        await ViewModel.SaveAsync();

        string opinion = SubmitOpinionBox?.Text?.Trim() ?? string.Empty;

        // Thực hiện gửi lệnh trình lãnh đạo
        var (success, msg) = await ViewModel.SubmitToLeaderAsync(opinion);
        if (success)
        {
            BackRequested?.Invoke();
        }
    }
}
