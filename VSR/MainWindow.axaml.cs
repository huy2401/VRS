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

namespace VSR;

public partial class MainWindow : Window
{
    private MainViewModel? ViewModel => DataContext as MainViewModel;
    private readonly Services.UpdateService _updateService = new();
    private readonly Services.VersionIntroductionService _versionIntroductionService = new();
    private readonly BatchReportActions _batchReportActions;
    private readonly SingleReportActions _singleReportActions;
    private bool _isExportingReports;

    private void ShowBatchNotification(string title, string subTitle, string content = "")
    {
        ShowMainToast(title + "\n" + (string.IsNullOrWhiteSpace(content) ? subTitle : content));
    }

    private void ShowMainToast(string message)
    {
        if (ViewModel != null) ViewModel.StatusMessage = message;
        var translation = new Avalonia.Media.TranslateTransform(560, 0);
        translation.Transitions = new Avalonia.Animation.Transitions
        {
            new Avalonia.Animation.DoubleTransition
            {
                Property = Avalonia.Media.TranslateTransform.XProperty,
                Duration = TimeSpan.FromMilliseconds(300)
            }
        };
        var toast = new Border
        {
            Background = Avalonia.Media.Brush.Parse("#52C41A"),
            CornerRadius = new CornerRadius(6), Padding = new Thickness(20, 12),
            MaxWidth = 520, RenderTransform = translation,
            Transitions = new Avalonia.Animation.Transitions
            {
                new Avalonia.Animation.DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(600) }
            },
            Child = new TextBlock
            {
                Text = message, Foreground = Avalonia.Media.Brushes.White,
                FontSize = 14, FontWeight = Avalonia.Media.FontWeight.SemiBold,
                TextWrapping = Avalonia.Media.TextWrapping.Wrap, MaxHeight = 240
            }
        };
        ToolTip.SetTip(toast, message);
        var host = this.FindControl<StackPanel>("MainToastHost")!;
        while (host.Children.Count >= 3) host.Children.RemoveAt(0);
        host.Children.Add(toast);
        _ = AnimateToastAsync();
        async Task AnimateToastAsync()
        {
            await Task.Delay(30);
            translation.X = 0;
            await Task.Delay(6500);
            toast.Opacity = 0;
            await Task.Delay(650);
            host.Children.Remove(toast);
        }
    }

    private async void OnExportSelectedReportsClick(object? sender, RoutedEventArgs e)
    {
        if (_isExportingReports || ViewModel?.Session is not { IsAuthenticated: true } session) return;
        var vm = ViewModel;
        var reports = vm.ReportList.GetAllSelectedReports().Where(r => !r.IsGroupHeader).ToList();
        void ShowExportMessage(string title, string message)
        {
            ShowMainToast(title + "\n" + message);
        }
        async Task<string?> ChooseZipPath()
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Lưu file ZIP báo cáo", SuggestedFileName = "Báo cáo.zip",
                DefaultExtension = "zip", ShowOverwritePrompt = false,
                FileTypeChoices = new[] { new FilePickerFileType("File ZIP (*.zip)") { Patterns = new[] { "*.zip" } } }
            });
            if (file == null) return null;
            var path = file.TryGetLocalPath();
            if (string.IsNullOrEmpty(path)) throw new IOException("Vui lòng chọn vị trí trên máy tính.");
            return Path.ChangeExtension(path, ".zip");
        }
        async Task<bool> ConfirmOverwrite(string path)
        {
            var dialog = new Window { Title = "Xác nhận ghi đè", Width = 480, SizeToContent = SizeToContent.Height,
                CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            var yes = new Button { Content = "Ghi đè" };
            var no = new Button { Content = "Chọn tên khác" };
            yes.Click += (_, _) => dialog.Close(true);
            no.Click += (_, _) => dialog.Close(false);
            dialog.Content = new StackPanel { Margin = new Thickness(20), Spacing = 16, Children =
            {
                new TextBlock { Text = $"File đã tồn tại:\n{path}\n\nBạn có muốn ghi đè không?", TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 12, Children = { yes, no } }
            } };
            return await dialog.ShowDialog<bool>(this);
        }
        if (reports.Count == 0)
        {
            ShowExportMessage("Chưa chọn báo cáo", "Vui lòng tích chọn ít nhất một báo cáo cần xuất Excel.");
            return;
        }

        _isExportingReports = true;
        var button = sender as Button;
        if (button != null) button.IsEnabled = false;
        try
        {
            var destination = await ChooseZipPath();
            if (destination == null) return;
            var exportedReports = new List<ReportItem>();
            using var archive = await Services.ReportArchiveExporter.CreateAsync(reports, async (report, excelPath) =>
            {
                var editor = new ReportEditViewModel(report, session);
                await editor.InitializeAsync();
                if (editor.HasError) throw new InvalidOperationException(editor.StatusMessage);
                var (success, message) = await editor.ExportToExcelAsync(excelPath);
                if (!success) throw new InvalidOperationException(message);
                exportedReports.Add(report);
            }, (index, report) => vm.StatusMessage = $"Đang xuất Excel {index}/{reports.Count}: {report.ObjName} - {report.TimeName}");
            int exported = archive.ExportedCount;
            var errors = archive.Errors;
            if (exported == 0)
            {
                vm.StatusMessage = "Không xuất được báo cáo nào.";
                ShowExportMessage("Xuất Excel không thành công", string.Join(Environment.NewLine, errors));
                return;
            }
            string savedPath;
            while (true)
            {
                savedPath = destination;
                bool overwrite = File.Exists(savedPath);
                if (overwrite && !await ConfirmOverwrite(savedPath))
                {
                    destination = await ChooseZipPath();
                    if (destination == null) { vm.StatusMessage = "Đã hủy lưu file ZIP."; return; }
                    continue;
                }
                try
                {
                    await archive.SaveAsync(savedPath, overwrite);
                    break;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    var locked = ex is IOException && ((ex.HResult & 0xffff) is 32 or 33);
                    ShowExportMessage("Không thể lưu file ZIP", locked
                        ? "File đang được mở hoặc bị chương trình khác khóa. Vui lòng đóng file rồi chọn lưu lại, hoặc chọn tên khác."
                        : $"Không thể ghi file. Vui lòng kiểm tra quyền ghi, dung lượng ổ đĩa hoặc chọn vị trí khác.\n{ex.Message}");
                }
                destination = await ChooseZipPath();
                if (destination == null) { vm.StatusMessage = "Đã hủy lưu file ZIP."; return; }
            }
            _ = vm.NotificationCenter.MarkNotificationsAsReadForReportsAsync(exportedReports);
            vm.StatusMessage = $"Đã xuất {exported}/{reports.Count} báo cáo: {savedPath}";
            ShowExportMessage(errors.Count == 0 ? "Xuất Excel thành công" : "Xuất Excel có báo cáo bị lỗi",
                savedPath + (errors.Count == 0 ? "" : "\n\nCác báo cáo chưa xuất được:\n" + string.Join("\n", errors)));
        }
        catch (Exception ex)
        {
            vm.StatusMessage = $"Lỗi xuất Excel: {ex.Message}";
            ShowExportMessage("Xuất Excel không thành công", vm.StatusMessage);
        }
        finally
        {
            _isExportingReports = false;
            if (button != null) button.IsEnabled = true;
        }
    }

    static MainWindow()
    {
        Control.LoadedEvent.AddClassHandler<DataGridColumnHeader>((header, e) =>
        {
            var text = header.Content?.ToString() ?? "";
            if (text == "Tên biểu mẫu báo cáo")
            {
                header.Classes.Add("sortable");
                header.Classes.Remove("no-sort");
                header.Classes.Remove("centered-header");
            }
            else
            {
                header.Classes.Add("no-sort");
                header.Classes.Remove("sortable");
                if (text == "STT" || text == "Thao tác" || text == "Trạng thái" || header.Content is CheckBox || header.Content is Panel || header.Content is Border || header.Content == null || string.IsNullOrWhiteSpace(text))
                {
                    header.Classes.Add("centered-header");
                }
            }
        });

        Control.DataContextProperty.Changed.AddClassHandler<DataGridRow>((row, e) =>
        {
            UpdateRowClasses(row);
        });

        Control.LoadedEvent.AddClassHandler<DataGridRow>((row, e) =>
        {
            UpdateRowClasses(row);
        });
    }

    private static void UpdateRowClasses(DataGridRow row)
    {
        if (row.DataContext is ReportItem item)
        {
            row.Classes.Set("group-header-row", item.IsGroupHeader);
            row.Classes.Set("child-row", item.IsChildRow);
            row.Classes.Set("standalone-row", item.IsStandaloneRow);
        }
        else
        {
            row.Classes.Set("group-header-row", false);
            row.Classes.Set("child-row", false);
            row.Classes.Set("standalone-row", false);
        }
    }

    private readonly Dictionary<int, Vector> _tabScrollOffsets = new();
    private Vector? _savedScrollOffset;
    private bool _isRestoringScrollOffset;

    public MainWindow()
    {
        InitializeComponent();
        _singleReportActions = new SingleReportActions(this, () => ViewModel, MarkNotificationReadIfApplicable, ShowBatchNotification);
        _batchReportActions = new BatchReportActions(this, () => ViewModel, ShowBatchNotification);
        var vm = new MainViewModel();
        DataContext = vm;

        vm.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName is nameof(MainViewModel.IsSelectionColumnVisible)
                or nameof(MainViewModel.IsApprovalTabSelected)
                or nameof(MainViewModel.SelectedNavIndex))
            {
                UpdateColumnVisibility();
            }
        };

        // Bấm ra ngoài khoảng trống bất kỳ sẽ tự động tắt dấu nháy / hủy focus trong TextBox
        AddHandler(InputElement.PointerPressedEvent, OnWindowPointerPressed, RoutingStrategies.Tunnel);

        // Tunnel PointerPressed trên bảng danh sách báo cáo — đảm bảo khi click vào bất kỳ icon nào
        // (như icon cây bút ✏️ ở cột thao tác) thì dòng đó lập tức được highlight (chọn)
        var reportsGrid = this.FindControl<DataGrid>("ReportsDataGrid");
        if (reportsGrid != null)
        {
            reportsGrid.AddHandler(InputElement.PointerPressedEvent, OnReportsGridPointerPressed, RoutingStrategies.Tunnel);
            reportsGrid.LoadingRow += (s, e) => UpdateRowClasses(e.Row);
            reportsGrid.UnloadingRow += (s, e) => UpdateRowClasses(e.Row);
            reportsGrid.LayoutUpdated += (s, e) =>
            {
                if (reportsGrid.Columns.Count > 0 && ViewModel != null)
                {
                    double w = reportsGrid.Columns[0].ActualWidth;
                    if (w > 0 && Math.Abs(ViewModel.FirstColumnWidth - w) > 0.1)
                    {
                        ViewModel.FirstColumnWidth = w;
                    }
                }

                // Tự động khôi phục vị trí ScrollViewer sau khi bảng render lại
                if (_savedScrollOffset.HasValue && !_isRestoringScrollOffset)
                {
                    var scrollViewer = reportsGrid.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
                    if (scrollViewer != null)
                    {
                        _isRestoringScrollOffset = true;
                        var targetOffset = _savedScrollOffset.Value;
                        Dispatcher.UIThread.Post(() =>
                        {
                            try
                            {
                                scrollViewer.Offset = targetOffset;
                            }
                            catch { }
                            finally
                            {
                                _savedScrollOffset = null;
                                _isRestoringScrollOffset = false;
                            }
                        }, DispatcherPriority.Render);
                    }
                }
            };

            // Lắng nghe thay đổi dữ liệu bảng (khi reload danh sách) để lưu lại vị trí cuộn hiện tại
            vm.ReportList.FilteredReports.CollectionChanged += (s, e) =>
            {
                if (!_isRestoringScrollOffset)
                {
                    var scrollViewer = reportsGrid.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
                    if (scrollViewer != null && (scrollViewer.Offset.X > 0 || scrollViewer.Offset.Y > 0))
                    {
                        _savedScrollOffset = scrollViewer.Offset;
                        if (ViewModel != null)
                        {
                            _tabScrollOffsets[ViewModel.SelectedNavIndex] = scrollViewer.Offset;
                        }
                    }
                }
            };
        }

        Loaded += OnWindowLoaded;
    }

    private DataGridColumn? _colSelection;
    private DataGridColumn? _colName;
    private DataGridColumn? _colOrg;
    private DataGridColumn? _colStatus;
    private DataGridColumn? _colEndDate;
    private DataGridColumn? _colActions;
    private bool _columnsInitialized;

    private void InitializeColumns()
    {
        if (_columnsInitialized) return;
        var grid = this.FindControl<DataGrid>("ReportsDataGrid");
        if (grid == null || grid.Columns.Count < 6) return;

        _colSelection = grid.Columns.FirstOrDefault(c => c is DataGridTemplateColumn tc && tc.Header is CheckBox || c.Header == null || string.IsNullOrEmpty(c.Header?.ToString())) ?? grid.Columns[0];
        _colName = grid.Columns.FirstOrDefault(c => c.Header?.ToString() == "Tên biểu mẫu báo cáo") ?? grid.Columns[1];
        _colStatus = grid.Columns.FirstOrDefault(c => c.Header?.ToString() == "Trạng thái") ?? grid.Columns[2];
        _colEndDate = grid.Columns.FirstOrDefault(c => c.Header?.ToString() == "Ngày kết thúc" || c.Header?.ToString() == "Ngày duyệt") ?? grid.Columns[3];
        _colOrg = grid.Columns.FirstOrDefault(c => c.Header?.ToString() == "Đơn vị báo cáo") ?? grid.Columns[4];
        _colActions = grid.Columns.FirstOrDefault(c => c.Header?.ToString() == "Thao tác") ?? grid.Columns[5];

        _columnsInitialized = true;
    }

    private void UpdateColumnVisibility()
    {
        if (ViewModel == null) return;
        var grid = this.FindControl<DataGrid>("ReportsDataGrid");
        if (grid == null) return;

        InitializeColumns();
        if (!_columnsInitialized) return;

        grid.Columns.Clear();

        if (ViewModel.IsSelectionColumnVisible && _colSelection != null)
        {
            _colSelection.IsVisible = true;
            grid.Columns.Add(_colSelection);
        }

        if (_colName != null)
        {
            _colName.IsVisible = true;
            grid.Columns.Add(_colName);
        }

        if (_colStatus != null)
        {
            _colStatus.IsVisible = true;
            grid.Columns.Add(_colStatus);
        }

        if (_colEndDate != null)
        {
            // Theo dõi trạng thái báo cáo (Tab 2) và Duyệt báo cáo (Tab 3): hiển thị "Ngày duyệt"
            // Các phân hệ khác (Nhập báo cáo, Gửi báo cáo, Tổng hợp báo cáo): hiển thị "Ngày kết thúc"
            _colEndDate.Header = (ViewModel.IsTrackingTabSelected || ViewModel.IsApprovalTabSelected) ? "Ngày duyệt" : "Ngày kết thúc";
            _colEndDate.IsVisible = true;
            grid.Columns.Add(_colEndDate);
        }

        if (ViewModel.IsApprovalTabSelected && _colOrg != null)
        {
            _colOrg.IsVisible = true;
            grid.Columns.Add(_colOrg);
        }

        // Cột Thao tác LUÔN LUÔN ở cuối cùng bên phải
        if (_colActions != null)
        {
            _colActions.IsVisible = true;
            grid.Columns.Add(_colActions);
        }

        // Đồng bộ lại DisplayIndex theo đúng thứ tự mảng đã Add
        // Tránh tình trạng Avalonia DataGrid giữ lại DisplayIndex cũ khiến cột Thao tác bị nhảy lên trước
        for (int i = 0; i < grid.Columns.Count; i++)
        {
            grid.Columns[i].DisplayIndex = i;
        }

        // Cập nhật độ rộng cột đầu tiên
        if (grid.Columns.Count > 0)
        {
            double w = grid.Columns[0].ActualWidth;
            ViewModel.FirstColumnWidth = w > 0 ? w : 50;
        }

        // Đảm bảo star column được tính toán lại kích thước chuẩn xác
        if (_colName != null)
        {
            _colName.Width = new DataGridLength(0);
            grid.UpdateLayout();
            _colName.Width = new DataGridLength(1, DataGridLengthUnitType.Star);
        }

        grid.InvalidateMeasure();
        grid.InvalidateArrange();
        grid.UpdateLayout();
    }

    private void OnWindowPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var visual = e.Source as Visual;
        bool isInsideInputOrInteractive = false;

        while (visual != null)
        {
            if (visual is TextBox || visual is Button || visual is Popup || (visual is Control c && (c.Name == "AccountSuggestionPopup" || c.Name == "EyeBorder" || c.Name == "TxtEyeIcon")))
            {
                isInsideInputOrInteractive = true;
                break;
            }
            visual = visual.GetVisualParent();
        }

        if (!isInsideInputOrInteractive)
        {
            FocusManager?.Focus(null);
            if (ViewModel != null)
            {
                ViewModel.LoginVM.IsAccountDropdownOpen = false;
            }
        }
    }

    private async void OnWindowLoaded(object? sender, RoutedEventArgs e)
    {
        UpdateColumnVisibility();

        var dropDown = this.FindControl<DropDownButton>("ReportDropDownButton");
        if (dropDown != null)
        {
            dropDown.SizeChanged += (s, ev) =>
            {
                if (dropDown.Flyout is Flyout flyout && flyout.Content is Border border && ev.NewSize.Width > 0)
                {
                    border.Width = ev.NewSize.Width;
                    border.MinWidth = ev.NewSize.Width;
                }
            };
        }

        if (ViewModel != null)
        {
            await ViewModel.InitializeAsync();
            UpdateColumnVisibility();

            if (ViewModel.HasUpdate)
            {
                await ShowUpdateDialogAsync();
            }

            if (_versionIntroductionService.ShouldShowOnStartup())
            {
                await ShowVersionIntroductionAsync(markCurrentBuildShown: true);
            }
        }
    }

    private async void OnVersionIntroductionClick(object? sender, RoutedEventArgs e)
    {
        await ShowVersionIntroductionAsync(markCurrentBuildShown: false);
    }

    private async Task ShowVersionIntroductionAsync(bool markCurrentBuildShown)
    {
        var introduction = _versionIntroductionService.LoadCurrentIntroduction();
        var dialog = new VersionIntroductionDialog(introduction);
        await dialog.ShowDialog(this);

        if (markCurrentBuildShown)
        {
            _versionIntroductionService.MarkCurrentBuildShown();
        }
    }

    private async void OnUpdateBannerPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        await ShowUpdateDialogAsync();
    }

    private async Task ShowUpdateDialogAsync()
    {
        if (ViewModel == null || !ViewModel.HasUpdate) return;
        var updateDialog = new Views.RequiredUpdateDialog(ViewModel.UpdateMessage, ViewModel.UpdateDownloadUrl, _updateService);
        await updateDialog.ShowDialog(this);
    }

    private async void OnLoginButtonClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel != null)
        {
            ViewModel.LoginVM.IsAccountDropdownOpen = false;
            await ViewModel.LoginVM.ExecuteLoginAsync();
        }
    }

    private void OnUsernamePointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
    {
        if (ViewModel != null && ViewModel.LoginVM.SavedAccounts.Count > 0)
        {
            ViewModel.LoginVM.ShowAllSavedAccounts();
        }
    }

    private void OnUsernameGotFocus(object? sender, RoutedEventArgs e)
    {
        if (ViewModel != null && ViewModel.LoginVM.SavedAccounts.Count > 0)
        {
            ViewModel.LoginVM.ShowAllSavedAccounts();
        }
    }

    private void OnUsernameLostFocus(object? sender, RoutedEventArgs e)
    {
        // Khi mất focus khỏi ô tài khoản (chuyển sang ô khác)
        // Popup sẽ tự đóng nhờ IsLightDismissEnabled
    }

    private void OnUsernameTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (ViewModel != null && sender is TextBox tb)
        {
            // So sánh và lọc danh sách gợi ý khi người dùng gõ
            if (tb.IsFocused)
            {
                ViewModel.LoginVM.FilterSavedAccounts(tb.Text ?? "");
            }
        }
    }

    private void OnSelectSavedAccountPointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
    {
        if (sender is Control control && control.DataContext is AccountCredential acc && ViewModel != null)
        {
            ViewModel.LoginVM.SelectAccount(acc);
        }
    }

    private async void OnDeleteSavedAccountClick(object? sender, RoutedEventArgs e)
    {
        var btn = sender as Button;
        var acc = btn?.CommandParameter as AccountCredential ?? btn?.DataContext as AccountCredential;
        if (acc != null && ViewModel != null)
        {
            ViewModel.LoginVM.IsAccountDropdownOpen = false;
            var dialog = new Views.ConfirmDeleteAccountDialog(acc);
            await dialog.ShowDialog(this);
            if (dialog.IsConfirmed)
            {
                await ViewModel.LoginVM.DeleteSavedAccountAsync(acc);
            }
        }
    }

    private void OnShowPasswordPointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
    {
        if (sender is Control control)
        {
            e.Pointer.Capture(control);
        }
        var txtPassword = this.FindControl<TextBox>("TxtPassword");
        var txtEyeIcon = this.FindControl<TextBlock>("TxtEyeIcon");
        if (txtPassword != null)
        {
            txtPassword.PasswordChar = '\0'; // Hiện mật khẩu
        }
        if (txtEyeIcon != null)
        {
            txtEyeIcon.Opacity = 1.0;
        }
        if (ViewModel != null)
        {
            ViewModel.LoginVM.RevealPassword = true;
        }
    }

    private void OnShowPasswordPointerReleased(object? sender, Avalonia.Input.PointerReleasedEventArgs e)
    {
        if (sender is Control control)
        {
            e.Pointer.Capture(null);
        }
        HidePasswordText();
    }

    private void OnShowPasswordPointerCaptureLost(object? sender, Avalonia.Input.PointerCaptureLostEventArgs e)
    {
        HidePasswordText();
    }

    private void HidePasswordText()
    {
        var txtPassword = this.FindControl<TextBox>("TxtPassword");
        var txtEyeIcon = this.FindControl<TextBlock>("TxtEyeIcon");
        if (txtPassword != null)
        {
            txtPassword.PasswordChar = '●'; // Ẩn lại mật khẩu
        }
        if (txtEyeIcon != null)
        {
            txtEyeIcon.Opacity = 0.6;
        }
        if (ViewModel != null)
        {
            ViewModel.LoginVM.RevealPassword = false;
        }
    }

    #region Notifications Event Handlers

    private async void OnNotificationFlyoutOpened(object? sender, EventArgs e)
    {
        if (ViewModel != null)
        {
            await ViewModel.NotificationCenter.LoadNotificationsListAsync();
        }
    }

    private async void OnSyncNotificationsClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel != null)
        {
            await ViewModel.NotificationCenter.SyncNotificationsAsync();
        }
    }

    private async void OnMarkAllNotificationsReadClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel != null)
        {
            await ViewModel.NotificationCenter.MarkAllNotificationsAsReadAsync();
        }
    }

    private async void OnDeleteNotificationItemClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.CommandParameter is NotificationItem item && ViewModel != null)
        {
            await ViewModel.NotificationCenter.MarkNotificationAsReadAsync(item);
        }
    }

    private void OnNotificationFilterUnreadClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel != null)
        {
            ViewModel.NotificationCenter.SelectedNotificationFilterIndex = 0;
        }
    }

    private void OnNotificationFilterReadClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel != null)
        {
            ViewModel.NotificationCenter.SelectedNotificationFilterIndex = 1;
        }
    }

    #endregion

    private async void OnRefreshReportsClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel != null)
        {
            var grid = this.FindControl<DataGrid>("ReportsDataGrid");
            var scrollViewer = grid?.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
            var previousOffset = scrollViewer?.Offset;
            await ViewModel.RefreshCurrentTabAsync();

            // DataGrid được bind lại sau refresh; khôi phục offset ở lượt render kế tiếp.
            if (scrollViewer != null && previousOffset.HasValue)
            {
                Dispatcher.UIThread.Post(() => scrollViewer.Offset = previousOffset.Value, DispatcherPriority.Render);
            }
        }
    }

    private void OnSelectInputTabClick(object? sender, RoutedEventArgs e)
    {
        ViewModel?.SelectInputTab();
    }

    private void OnSelectSubmitTabClick(object? sender, RoutedEventArgs e)
    {
        ViewModel?.SelectSubmitTab();
    }

    private void OnSelectExpiredTabClick(object? sender, RoutedEventArgs e) => ViewModel?.SelectExpiredTab();
    private void OnSelectTrackingTabClick(object? sender, RoutedEventArgs e)
    {
        ViewModel?.SelectTrackingTab();
    }

    private void OnSelectApprovalTabClick(object? sender, RoutedEventArgs e)
    {
        ViewModel?.SelectApprovalTab();
    }

    private void OnSelectAggregateTabClick(object? sender, RoutedEventArgs e)
    {
        ViewModel?.SelectAggregateTab();
    }

    private void OnResetFiltersClick(object? sender, RoutedEventArgs e)
    {
        ViewModel?.ResetFilters();
    }

    private void OnReportDropDownFlyoutOpened(object? sender, EventArgs e)
    {
        var dropDown = this.FindControl<DropDownButton>("ReportDropDownButton");
        var border = (sender as Flyout)?.Content as Border;
        if (dropDown != null && border != null && dropDown.Bounds.Width > 0)
        {
            border.Width = dropDown.Bounds.Width;
            border.MinWidth = dropDown.Bounds.Width;
            if (border.Parent is Control parentControl)
            {
                parentControl.Width = dropDown.Bounds.Width;
                parentControl.MaxWidth = 2500;
            }
        }
        var searchBox = border?.FindControl<TextBox>("ReportFilterSearchBox");
        searchBox?.Focus();
    }

    private void OnReportNameSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is ListBox listBox && listBox.SelectedItem != null)
        {
            var dropDown = this.FindControl<DropDownButton>("ReportDropDownButton");
            dropDown?.Flyout?.Hide();
        }
    }

    private void OnLogoutClick(object? sender, RoutedEventArgs e)
    {
        ViewModel?.Logout();
    }

    private void OnToggleGroupExpandClick(object? sender, RoutedEventArgs e)
    {
        var groupHeader = (sender as Button)?.CommandParameter as ReportItem ??
                          (sender as Button)?.DataContext as ReportItem;
        if (groupHeader != null)
        {
            ViewModel?.ReportList.ToggleGroupExpand(groupHeader);
        }
    }

    private void OnToggleExpandAllClick(object? sender, RoutedEventArgs e)
    {
        ViewModel?.ReportList.ToggleExpandAll();
    }

    private void OnReportsGridDoubleTapped(object? sender, RoutedEventArgs e)
    {
        var grid = sender as DataGrid ?? this.FindControl<DataGrid>("ReportsDataGrid");
        if (grid?.SelectedItem is ReportItem item && item.IsGroupHeader)
        {
            ViewModel?.ReportList.ToggleGroupExpand(item);
        }
    }

    /// <summary>
    /// Bắt sự kiện nhấn chuột (Tunnel) trên DataGrid danh sách báo cáo — chọn dòng ngay khi click vào bất kỳ nút nào trong dòng
    /// </summary>
    private void OnReportsGridPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var source = e.Source as Visual;
        var row = source?.FindAncestorOfType<DataGridRow>();
        if (row?.DataContext is ReportItem report)
        {
            var grid = sender as DataGrid ?? this.FindControl<DataGrid>("ReportsDataGrid");
            if (grid != null)
            {
                grid.SelectedItem = report;
            }
        }
    }

    private void MarkNotificationReadIfApplicable(ReportItem? report)
    {
        if (report != null && ViewModel != null && ViewModel.SelectedNavIndex != 2 && report.IsChildNew)
        {
            _ = ViewModel.NotificationCenter.MarkNotificationsAsReadForReportAsync(report);
        }
    }

    private void OnReportActionPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        // Nút trong DataGridTemplateColumn không tự chọn dòng như khi bấm trực tiếp lên ô.
        // Chọn dòng ngay khi nhấn nút thao tác để giữ trạng thái highlight nhất quán.
        if (sender is not Control { DataContext: ReportItem report }) return;

        var grid = this.FindControl<DataGrid>("ReportsDataGrid");
        if (grid != null)
        {
            grid.SelectedItem = report;
            grid.Focus();
        }

        MarkNotificationReadIfApplicable(report);
    }

    private async void OnEditReportClick(object? sender, RoutedEventArgs e)
    {
        var report = (sender as Button)?.CommandParameter as ReportItem ??
                     (sender as Button)?.DataContext as ReportItem;

        if (report != null)
        {
            var grid = this.FindControl<DataGrid>("ReportsDataGrid");
            if (grid != null) grid.SelectedItem = report;
            MarkNotificationReadIfApplicable(report);
        }

        if (report != null && ViewModel?.Session != null)
        {
            var editWindow = new Views.ReportEditWindow(report, ViewModel.Session);
            await editWindow.ShowDialog(this);

            // Chỉ tải lại danh sách từ API nếu người dùng đã thực sự lưu dữ liệu hoặc trình lãnh đạo
            if (editWindow.HasSavedOrSubmitted)
            {
                await ViewModel.RefreshCurrentTabAsync();
            }
        }
    }

    /// <summary>
    /// Mục 2 & 3: 👁️ Xem thông tin báo cáo
    /// </summary>
    private async void OnViewReportClick(object? sender, RoutedEventArgs e)
    {
        var report = (sender as Button)?.CommandParameter as ReportItem ??
                     (sender as Button)?.DataContext as ReportItem;

        if (report != null)
        {
            var grid = this.FindControl<DataGrid>("ReportsDataGrid");
            if (grid != null) grid.SelectedItem = report;
            MarkNotificationReadIfApplicable(report);
        }

        if (report != null && ViewModel?.Session != null)
        {
            var editWindow = new Views.ReportEditWindow(report, ViewModel.Session);
            await editWindow.ShowDialog(this);

            if (editWindow.HasSavedOrSubmitted)
            {
                await ViewModel.RefreshCurrentTabAsync();
            }
        }
    }

    /// <summary>
    /// Mục 2: ✈️ Gửi báo cáo lên cấp trên / Tỉnh
    /// </summary>
    private void OnSendReportClick(object? sender, RoutedEventArgs e) => _singleReportActions.OnSendReportClick(sender, e);

    private void OnBatchAggregateApprovedClick(object? sender, RoutedEventArgs e) => _batchReportActions.OnBatchAggregateApprovedClick(sender, e);

    private void OnBatchAggregateAllClick(object? sender, RoutedEventArgs e) => _batchReportActions.OnBatchAggregateAllClick(sender, e);

    /// <summary>
    /// Mục 5: 👔 Trình báo cáo (Hàng loạt) cho các biểu mẫu tổng hợp được chọn (hoặc tất cả đang hiển thị)
    /// </summary>
    private void OnSubmitMultipleAggregateReportsToLeaderClick(object? sender, RoutedEventArgs e) => _batchReportActions.OnSubmitMultipleAggregateReportsToLeaderClick(sender, e);

    /// <summary>
    /// Mục 1: 🚀 Trình lãnh đạo nhiều báo cáo bằng một lệnh IOC duy nhất.
    /// </summary>
    private void OnSubmitMultipleReportsToLeaderClick(object? sender, RoutedEventArgs e) => _batchReportActions.OnSubmitMultipleReportsToLeaderClick(sender, e);

    /// <summary>
    /// Mục 2: 🚫 Từ chối nhiều báo cáo đã trình lãnh đạo, gọi một API FNC010_P19.
    /// </summary>
    private void OnRejectMultipleSubmitReportsClick(object? sender, RoutedEventArgs e) => _batchReportActions.OnRejectMultipleSubmitReportsClick(sender, e);

    /// <summary>
    /// Mục 2: ✈️ Gửi nhiều báo cáo đã được chọn cùng lúc
    /// </summary>
    private void OnSendMultipleReportsClick(object? sender, RoutedEventArgs e) => _batchReportActions.OnSendMultipleReportsClick(sender, e);

    /// <summary>
    /// Mục 3: 🔄 Gửi yêu cầu đính chính cho nhiều báo cáo đã chọn.
    /// </summary>
    private void OnRequestMultipleCorrectionsClick(object? sender, RoutedEventArgs e) => _batchReportActions.OnRequestMultipleCorrectionsClick(sender, e);

    /// <summary>
    /// Mục 4: ✅ Phê duyệt nhiều báo cáo cùng lúc
    /// </summary>
    private void OnApproveMultipleReportsClick(object? sender, RoutedEventArgs e) => _batchReportActions.OnApproveMultipleReportsClick(sender, e);

    /// <summary>
    /// Mục 4: 📝 Xử lý nhiều yêu cầu đính chính cùng lúc
    /// </summary>
    private void OnBatchCorrectionClick(object? sender, RoutedEventArgs e) => _batchReportActions.OnBatchCorrectionClick(sender, e);

    /// <summary>
    /// Mục 4: 🚫 Từ chối nhiều báo cáo cùng lúc (khi chọn "Báo cáo đã được duyệt")
    /// Gọi API FNC010_P19 đúng 1 lần duy nhất
    /// </summary>
    private void OnRejectMultipleReportsClick(object? sender, RoutedEventArgs e) => _batchReportActions.OnRejectMultipleReportsClick(sender, e);

    /// <summary>
    /// Mục 2: 🚫 Từ chối báo cáo kèm lý do (chuyển về mục Nhập báo cáo số liệu)
    /// </summary>
    private void OnRejectReportClick(object? sender, RoutedEventArgs e) => _singleReportActions.OnRejectReportClick(sender, e);

    /// <summary>
    /// Mục 1: 💬 Xem chi tiết lý do báo cáo bị từ chối
    /// </summary>
    private void OnShowRejectionReasonClick(object? sender, RoutedEventArgs e) => _singleReportActions.OnShowRejectionReasonClick(sender, e);

    /// <summary>
    /// Mục 2: 💬 Xem ý kiến trình lãnh đạo đã nhập ở mục 1
    /// </summary>
    private void OnShowOpinionClick(object? sender, RoutedEventArgs e) => _singleReportActions.OnShowOpinionClick(sender, e);

    /// <summary>
    /// Mục 3: 🔄 Yêu cầu đính chính
    /// </summary>
    private void OnRequestCorrectionClick(object? sender, RoutedEventArgs e) => _singleReportActions.OnRequestCorrectionClick(sender, e);

    private async void OnEditSingleReportClick(object? sender, RoutedEventArgs e)
    {
        OnEditReportClick(sender, e);
    }

    /// <summary>
    /// Mục 4: ✅ Phê duyệt báo cáo (chuyển sang Báo cáo đã được duyệt, State = 4)
    /// </summary>
    private void OnApproveReportClick(object? sender, RoutedEventArgs e) => _singleReportActions.OnApproveReportClick(sender, e);

    /// <summary>
    /// Mục 4: 📝 Duyệt yêu cầu đính chính
    /// Mở hộp thoại với 2 phương án:
    /// 1. Đồng ý: Trả lại cho đơn vị giao (State = 6), báo cáo biến mất khỏi danh sách ngay lập tức.
    /// 2. Không đồng ý: Giữ nguyên trạng thái (State = 4), xóa cờ yêu cầu đính chính, nút yêu cầu đính chính không còn nữa.
    /// </summary>
    private void OnApproveCorrectionClick(object? sender, RoutedEventArgs e) => _singleReportActions.OnApproveCorrectionClick(sender, e);

    /// <summary>
    /// Mục 4: 🚫 Từ chối báo cáo trong màn hình Duyệt báo cáo
    /// </summary>
    private void OnApprovalRejectClick(object? sender, RoutedEventArgs e) => _singleReportActions.OnApprovalRejectClick(sender, e);

    /// <summary>
    /// Bấm vào tên biểu mẫu trên dòng cha để mở rộng hoặc thu gọn nhóm kỳ báo cáo
    /// </summary>
    private void OnGroupHeaderNamePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { DataContext: ReportItem report } && report.IsGroupHeader && ViewModel != null)
        {
            ViewModel.ReportList.ToggleGroupExpand(report);
            e.Handled = true;
        }
    }
}

