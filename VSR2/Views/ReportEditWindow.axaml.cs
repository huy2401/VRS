using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using VSR.Helpers;
using VSR.Services;
using VSR.Models;
using VSR.ViewModels;

namespace VSR.Views;

public partial class ReportEditWindow : Window
{
    private ReportEditViewModel? ViewModel => DataContext as ReportEditViewModel;
    public bool HasSavedOrSubmitted { get; private set; } = false;
    // ── Zoom state ──────────────────────────────────────────────────────────
    private const double ZoomMin  = 0.50;
    private const double ZoomMax  = 2.00;
    private const double ZoomStep = 0.10;
    private double _zoomLevel = 1.0;
    private bool _zoomSliderUpdating = false; // guard to avoid circular update
    private readonly ScaleTransform _gridScale = new ScaleTransform(1, 1);

    private readonly ReportGridInteraction _gridInteraction;
    private readonly ReportGridColumnBuilder _gridColumns;
    private readonly Dictionary<(IndicatorItem Item, string Field), string> _excelDifferences = new();
    private bool _isComparingExcel;

    public ReportEditWindow()
    {
        InitializeComponent();
        Resources["ExcelCellCursor"] = ReportGridCursors.ExcelCellCursor.Value;
        _gridInteraction = new ReportGridInteraction(this, IndicatorsGrid, GridScrollViewer, () => ViewModel,
            (item, field) => _isComparingExcel && _excelDifferences.ContainsKey((item, field)), ShowToast);
        _gridColumns = new ReportGridColumnBuilder(IndicatorsGrid, () => ViewModel, _gridInteraction);
        GridScrollViewer.AddHandler(InputElement.PointerWheelChangedEvent, OnGridPointerWheelChanged, RoutingStrategies.Tunnel);
        GridZoomContainer.LayoutTransform = _gridScale;
    }

    public void FocusCell(IndicatorItem item, string key) => _gridInteraction.FocusCell(item, key);
    public void NavigateCell(IndicatorItem item, string key, int row, int column) => _gridInteraction.NavigateCell(item, key, row, column);
    public void OnCellTextBoxGotFocus(object? sender, RoutedEventArgs e) => _gridInteraction.OnCellTextBoxGotFocus(sender, e);
    private async void OnCopySelectedRowsClick(object? sender, RoutedEventArgs e) => await _gridInteraction.CopySelectedRowsToClipboardAsync();
    private async void OnPasteClipboardClick(object? sender, RoutedEventArgs e) => await _gridInteraction.PasteClipboardAsync();

    public ReportEditWindow(ReportItem report, AuthSession session) : this()
    {
        var vm = new ReportEditViewModel(report, session);
        DataContext = vm;
        vm.HeadersLoaded += OnHeadersLoaded;
        vm.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName == nameof(ReportEditViewModel.IsActionColumnVisible))
            {
                if (IndicatorsGrid.Columns.Count > 0 && IndicatorsGrid.Columns[0] is DataGridColumn colAction)
                {
                    colAction.IsVisible = vm.IsActionColumnVisible;
                }
            }
            else if (e.PropertyName == nameof(ReportEditViewModel.IsSttColumnVisible))
            {
                if (IndicatorsGrid.Columns.Count > 1 && IndicatorsGrid.Columns[1] is DataGridColumn colStt)
                {
                    colStt.IsVisible = vm.IsSttColumnVisible;
                }
            }
            else if (e.PropertyName == nameof(ReportEditViewModel.IsCodeColumnVisible))
            {
                if (IndicatorsGrid.Columns.Count > 2 && IndicatorsGrid.Columns[2] is DataGridColumn colCode)
                {
                    colCode.IsVisible = vm.IsCodeColumnVisible;
                }
            }
            else if (e.PropertyName == nameof(ReportEditViewModel.IsUnitColumnVisible))
            {
                if (IndicatorsGrid.Columns.Count > 4 && IndicatorsGrid.Columns[4] is DataGridColumn colUnit)
                {
                    colUnit.IsVisible = vm.IsUnitColumnVisible;
                }
            }
        };

        Loaded += OnWindowLoaded;
    }

    // ── Zoom Helpers ─────────────────────────────────────────────────────────

    /// <summary>
    /// Áp dụng mức zoom mới vào DataGrid và đồng bộ UI slider / label.
    /// </summary>
    private void ApplyZoom(double level)
    {
        _zoomLevel = Math.Clamp(Math.Round(level, 2), ZoomMin, ZoomMax);
        _gridScale.ScaleX = _zoomLevel;
        _gridScale.ScaleY = _zoomLevel;

        int pct = (int)Math.Round(_zoomLevel * 100);
        ZoomLabel.Text = $"{pct}%";

        _zoomSliderUpdating = true;
        ZoomSlider.Value = pct;
        _zoomSliderUpdating = false;
    }

    private void OnGridPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        // Only intercept when Ctrl is held; otherwise let normal scroll happen
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control)) return;

        e.Handled = true;
        double delta = e.Delta.Y > 0 ? ZoomStep : -ZoomStep;
        ApplyZoom(_zoomLevel + delta);
    }

    private void OnZoomSliderChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (_zoomSliderUpdating) return;
        ApplyZoom(e.NewValue / 100.0);
    }

    private void OnZoomOutClick(object? sender, RoutedEventArgs e)
        => ApplyZoom(_zoomLevel - ZoomStep);

    private void OnZoomInClick(object? sender, RoutedEventArgs e)
        => ApplyZoom(_zoomLevel + ZoomStep);

    private void OnZoomResetClick(object? sender, RoutedEventArgs e)
        => ApplyZoom(1.0);

    private void OnHeadersLoaded()
    {
        Dispatcher.UIThread.Post(_gridColumns.Build);
    }

    private async void OnWindowLoaded(object? sender, RoutedEventArgs e)
    {
        if (ViewModel != null)
        {
            await ViewModel.InitializeAsync();
        }
    }

    /// <summary>
    /// Tạo các cột số liệu động dựa trên cấu trúc API trả về từ FNC003_S315 / S312
    /// </summary>
    private readonly ToastLifetime _toastLifetime = new();

    public void ShowToast(string message, bool isError = false, string icon = "✓")
    {
        TxtToastMessage.Text = message;
        TxtToastIcon.Text = icon;
        ToastNotification.Background = isError
            ? new SolidColorBrush(Color.Parse("#DC2626"))
            : new SolidColorBrush(Color.Parse("#52C41A"));
        ToastNotification.IsVisible = true;
        _ = _toastLifetime.RestartAsync(TimeSpan.FromSeconds(2.8), () => ToastNotification.IsVisible = false);
    }

    protected override void OnClosed(EventArgs e)
    {
        _toastLifetime.Dispose();
        _gridInteraction.Dispose();
        base.OnClosed(e);
    }

    private async void OnGetPrePeriodDataClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel != null)
        {
            await ViewModel.GetPrePeriodDataAsync();
            ShowToast("Đã lấy dữ liệu kỳ trước!", false, "✓");
        }
    }

    private async void OnExportExcelClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;

        try
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel == null) return;

            var cleanName = SanitizeFileName(ViewModel.ObjName);
            var cleanPeriod = SanitizeFileName(ViewModel.TimeName);
            var defaultFileName = $"BaoCao_{cleanName}_{cleanPeriod}.xlsx";

            var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Xuất dữ liệu báo cáo ra file Excel",
                DefaultExtension = "xlsx",
                SuggestedFileName = defaultFileName,
                FileTypeChoices = new List<FilePickerFileType>
                {
                    new("Excel Workbook (*.xlsx)")
                    {
                        Patterns = new[] { "*.xlsx" }
                    }
                }
            });

            if (file != null)
            {
                var filePath = file.Path.LocalPath;
                var (success, msg) = await ViewModel.ExportToExcelAsync(filePath);
                if (success)
                {
                    ShowToast("Xuất Excel thành công!", false, "📤");
                }
                else
                {
                    ShowToast(msg, true, "✕");
                }
            }
        }
        catch (Exception ex)
        {
            ShowToast($"Lỗi xuất Excel: {ex.Message}", true, "✕");
        }
    }

    private async void OnImportExcelClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;

        try
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel == null) return;

            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Chọn file Excel để nhập dữ liệu vào bảng",
                AllowMultiple = false,
                FileTypeFilter = new List<FilePickerFileType>
                {
                    new("Excel Files (*.xlsx, *.xls)")
                    {
                        Patterns = new[] { "*.xlsx", "*.xls" }
                    }
                }
            });

            if (files != null && files.Count > 0)
            {
                var filePath = files[0].Path.LocalPath;
                var (success, msg, matched) = await ViewModel.ImportFromExcelAsync(filePath);
                if (success)
                {
                    ShowToast($"Đã nhập {matched} chỉ tiêu từ Excel!", false, "📂");
                }
                else
                {
                    ShowToast(msg, true, "✕");
                }
            }
        }
        catch (Exception ex)
        {
            ShowToast($"Lỗi nhập Excel: {ex.Message}", true, "✕");
        }
    }

    /// <summary>Chọn Excel để kiểm tra, mở cửa sổ cấu hình ghép cặp cột và đối chiếu theo tiêu chí đã chọn.</summary>
    private async void OnCompareExcelClick(object? sender, RoutedEventArgs e)
    {
        if (_isComparingExcel)
        {
            ExitExcelComparison();
            return;
        }
        if (ViewModel == null) return;

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null) return;
        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Chọn file Excel để so sánh với báo cáo",
            AllowMultiple = false,
            FileTypeFilter = new List<FilePickerFileType> { new("Excel Files (*.xlsx, *.xls)") { Patterns = new[] { "*.xlsx", "*.xls" } } }
        });
        if (files.Count == 0) return;

        var filePath = files[0].Path.LocalPath;

        try
        {
            // 1. Đọc danh sách tên cột từ dòng đầu tiên của file Excel
            var excelColumns = ReportExcelComparer.ReadExcelHeaderColumns(filePath);
            if (excelColumns.Count == 0)
            {
                ShowToast("File Excel rỗng hoặc không có cột dữ liệu.", true, "✕");
                return;
            }

            // 2. Mở cửa sổ cấu hình tiêu chí so sánh và cột so sánh
            var tableColumns = ViewModel.DynamicHeaders.ToList();
            var dialog = new ExcelCompareConfigDialog(filePath, excelColumns, tableColumns);
            await dialog.ShowDialog(this);

            if (!dialog.IsConfirmed) return;

            // 3. Thực hiện so sánh theo cấu hình người dùng đã thiết lập
            var differences = ReportExcelComparer.CompareWithExcelConfig(
                filePath, ViewModel.AllIndicators, ViewModel.DynamicHeaders,
                dialog.MatchStt,
                dialog.MatchCode,
                dialog.MatchName,
                dialog.MatchUnit,
                dialog.CriteriaMappings,
                dialog.DataColumnMappings);

            _excelDifferences.Clear();
            foreach (var difference in differences)
                _excelDifferences[(difference.Item, difference.Field)] = difference.ExcelValue;

            _isComparingExcel = true;
            CompareExcelLabel.Text = "Tắt so sánh";
            CompareExcelIcon.Text = "✕";
            GetPrePeriodButton.IsEnabled = false;
            ImportExcelButton.IsEnabled = false;
            ExportExcelButton.IsEnabled = false;
            SaveButton.IsEnabled = false;
            AggregateApprovedButton.IsEnabled = false;
            AggregateAllButton.IsEnabled = false;
            CheckUnitsButton.IsEnabled = false;
            ApplyExcelComparisonVisuals();

            if (_excelDifferences.Count > 0)
            {
                ShowToast($"Đã so sánh Excel: phát hiện {_excelDifferences.Count} ô sai khác.", false, "🔎");
            }
            else
            {
                ShowToast("Dữ liệu khớp 100% với file Excel!", false, "✓");
            }
        }
        catch (Exception ex)
        {
            ShowToast($"Không thể đọc file Excel: {ex.Message}", true, "✕");
        }
    }

    private void ApplyExcelComparisonVisuals()
    {
        // Chỉ TextBox của các cột số liệu động là ô được điền. Không tô DataGridCell
        // vì các cell đó cũng bao quanh STT, Tên chỉ tiêu và Đơn vị tính (chỉ để xem).
        foreach (var textBox in IndicatorsGrid.GetVisualDescendants().OfType<TextBox>())
        {
            if (textBox.DataContext is not IndicatorItem item || textBox.Tag is not string field) continue;
            if (_excelDifferences.TryGetValue((item, field), out var excelValue))
            {
                textBox.Background = new SolidColorBrush(Color.Parse("#FEE2E2"));
                textBox.BorderBrush = new SolidColorBrush(Color.Parse("#DC2626"));
                var displayVal = VietnameseNumberHelper.FormatVietnameseNumber(excelValue);
                ToolTip.SetTip(textBox, $"Giá trị trong Excel: {displayVal}");
            }
        }
    }

    private void ExitExcelComparison()
    {
        _isComparingExcel = false;
        _excelDifferences.Clear();
        CompareExcelLabel.Text = "So sánh Excel";
        CompareExcelIcon.Text = "🔎";
        GetPrePeriodButton.IsEnabled = true;
        ImportExcelButton.IsEnabled = true;
        ExportExcelButton.IsEnabled = true;
        SaveButton.IsEnabled = true;
        AggregateApprovedButton.IsEnabled = true;
        AggregateAllButton.IsEnabled = true;
        CheckUnitsButton.IsEnabled = true;
        foreach (var textBox in IndicatorsGrid.GetVisualDescendants().OfType<TextBox>())
        {
            textBox.ClearValue(TextBox.BackgroundProperty);
            textBox.ClearValue(TextBox.BorderBrushProperty);
            ToolTip.SetTip(textBox, null);
        }
    }

    private static string SanitizeFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "BaoCao";
        var invalid = System.IO.Path.GetInvalidFileNameChars();
        var clean = string.Concat(name.Select(c => invalid.Contains(c) ? '_' : c)).Trim();
        return clean.Replace(" ", "_");
    }

    private async void OnCheckUnitsClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;

        try
        {
            var units = await ViewModel.GetAssignedUnitsStatusAsync();
            var dialog = new CheckAssignedUnitsDialog(ViewModel.ObjName, ViewModel.TimeName, units);
            await dialog.ShowDialog(this);

            if (dialog.TriggerAggregation)
            {
                if (dialog.TriggerAggregationOnlyApproved)
                {
                    OnAggregateApprovedClick(sender, e);
                }
                else
                {
                    OnAggregateAllClick(sender, e);
                }
            }
        }
        catch (Exception ex)
        {
            ShowToast($"Lỗi kiểm tra đơn vị: {ex.Message}", true, "✕");
        }
    }

    private async void OnAggregateApprovedClick(object? sender, RoutedEventArgs e)
    {
        if (_isComparingExcel) ExitExcelComparison();
        if (ViewModel == null) return;

        var (success, msg) = await ViewModel.AggregateReportAsync(onlyApproved: true);
        if (success)
        {
            ShowToast("Tổng hợp báo cáo đã duyệt thành công!", false, "⚡");
        }
        else
        {
            var cleanMsg = !string.IsNullOrWhiteSpace(msg) ? msg.Replace("❌ ", "").Replace("Lỗi: ", "") : "Tổng hợp dữ liệu thất bại!";
            ShowToast(cleanMsg, true, "✕");
        }
    }

    private async void OnAggregateAllClick(object? sender, RoutedEventArgs e)
    {
        if (_isComparingExcel) ExitExcelComparison();
        if (ViewModel == null) return;

        var (success, msg) = await ViewModel.AggregateReportAsync(onlyApproved: false);
        if (success)
        {
            ShowToast("Tổng hợp tất cả báo cáo thành công!", false, "⚡");
        }
        else
        {
            var cleanMsg = !string.IsNullOrWhiteSpace(msg) ? msg.Replace("❌ ", "").Replace("Lỗi: ", "") : "Tổng hợp dữ liệu thất bại!";
            ShowToast(cleanMsg, true, "✕");
        }
    }

    private async void OnSaveToServerClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel != null)
        {
            var success = await ViewModel.SaveToServerAsync();
            if (success)
            {
                HasSavedOrSubmitted = true;
                ShowToast("Cập nhật thành công!", false, "✓");
            }
            else
            {
                var msg = !string.IsNullOrWhiteSpace(ViewModel.StatusMessage)
                    ? ViewModel.StatusMessage.Replace("❌ ", "").Replace("Lỗi: ", "")
                    : "Lưu dữ liệu thất bại!";
                ShowToast(msg, true, "✕");
            }
        }
    }

    private async void OnSubmitToLeaderClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;

        var (filled, unfilled, total) = ViewModel.GetCellCounts();
        var dialog = new SubmitToLeaderDialog(ViewModel.Report, filled, unfilled);
        await dialog.ShowDialog(this);

        if (dialog.IsConfirmed)
        {
            // 1. Tự động lưu số liệu mới nhất lên máy chủ trước khi trình
            await ViewModel.SaveToServerAsync();

            // 2. Gửi lệnh Trình lãnh đạo lên API IOC (FNC010_P23, State = 2)
            var (success, msg) = await ViewModel.SubmitReportToLeaderAsync(dialog.OpinionText);

            if (success)
            {
                HasSavedOrSubmitted = true;
                ViewModel.Report.SubmitOpinion = dialog.OpinionText;
                ViewModel.Report.Note = dialog.OpinionText;
                ViewModel.Report.StateId = 2;
                ViewModel.Report.Status = "2";
                ViewModel.Report.StatusName = "Đã trình lãnh đạo";
                ViewModel.Report.Category = ReportCategoryType.Submit;
                ViewModel.Report.NotifyStatusChanged();

                ShowToast("Trình lãnh đạo thành công!", false, "🚀");
                await Task.Delay(600);
                Close();
            }
            else
            {
                ShowToast($"Lỗi trình lãnh đạo: {msg}", true, "✕");
            }
        }
    }

    private async void OnRefreshClick(object? sender, RoutedEventArgs e)
    {
        // Tải lại luôn trả bảng về trạng thái dữ liệu gốc, đồng thời thoát so sánh.
        if (_isComparingExcel) ExitExcelComparison();
        if (ViewModel != null)
        {
            await ViewModel.LoadIndicatorsAsync();
        }
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    /// <summary>
    /// Xử lý phím tắt Ctrl+C (Sao chép sang Excel), Ctrl+V (Dán từ Excel), Ctrl+Z (Undo), Ctrl+Y (Redo)
    /// </summary>
    private void OnAddSubIndicatorClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.CommandParameter is IndicatorItem parentItem && ViewModel != null)
        {
            ViewModel.AddSubIndicator(parentItem);
        }
    }

    private void OnDeleteSubIndicatorClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.CommandParameter is IndicatorItem subItem && ViewModel != null)
        {
            ViewModel.DeleteSubIndicator(subItem);
        }
    }
}
