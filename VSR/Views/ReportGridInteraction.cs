using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Presenters;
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

internal sealed class ReportGridInteraction : IDisposable
{
    private readonly Window _owner;
    private readonly DataGrid IndicatorsGrid;
    private readonly ScrollViewer GridScrollViewer;
    private readonly Func<ReportEditViewModel?> _viewModel;
    private readonly Func<IndicatorItem, string, bool> _hasComparisonDifference;
    private readonly Action<string, bool, string> _showToast;
    private ReportEditViewModel? ViewModel => _viewModel();
    private void ShowToast(string message, bool isError = false, string icon = "✓") => _showToast(message, isError, icon);

    public ReportGridInteraction(Window owner, DataGrid grid, ScrollViewer scrollViewer,
        Func<ReportEditViewModel?> viewModel, Func<IndicatorItem, string, bool> hasComparisonDifference,
        Action<string, bool, string> showToast)
    {
        _owner = owner;
        IndicatorsGrid = grid;
        GridScrollViewer = scrollViewer;
        _viewModel = viewModel;
        _hasComparisonDifference = hasComparisonDifference;
        _showToast = showToast;
        _autoScrollTimer.Tick += OnAutoScrollTick;
        owner.AddHandler(InputElement.KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
        owner.AddHandler(InputElement.PointerPressedEvent, OnCellRangePointerPressed, RoutingStrategies.Tunnel);
        owner.AddHandler(InputElement.PointerPressedEvent, OnCellEditPointerPressed, RoutingStrategies.Bubble, handledEventsToo: true);
        owner.AddHandler(InputElement.PointerMovedEvent, OnIndicatorsGridPointerMoved, RoutingStrategies.Tunnel);
        owner.AddHandler(InputElement.PointerReleasedEvent, OnIndicatorsGridPointerReleased, RoutingStrategies.Tunnel);
        scrollViewer.AddHandler(ScrollViewer.ScrollChangedEvent, OnGridScrollChanged, RoutingStrategies.Bubble);
    }

    public void Dispose()
    {
        StopAutoScroll();
        _autoScrollTimer.Tick -= OnAutoScrollTick;
        _owner.RemoveHandler(InputElement.KeyDownEvent, OnWindowKeyDown);
        _owner.RemoveHandler(InputElement.PointerPressedEvent, OnCellRangePointerPressed);
        _owner.RemoveHandler(InputElement.PointerPressedEvent, OnCellEditPointerPressed);
        _owner.RemoveHandler(InputElement.PointerMovedEvent, OnIndicatorsGridPointerMoved);
        _owner.RemoveHandler(InputElement.PointerReleasedEvent, OnIndicatorsGridPointerReleased);
        GridScrollViewer.RemoveHandler(ScrollViewer.ScrollChangedEvent, OnGridScrollChanged);
        ActiveCellBoxes.Clear();
    }

    internal string ActiveField { get; set; } = string.Empty;
    internal Dictionary<(IndicatorItem, string), TextBox> ActiveCellBoxes { get; } = new();
    // Avalonia DataGrid chỉ hỗ trợ chọn theo hàng. Các trường dưới đây bổ sung vùng
    // chọn theo ô, tương tự Excel: điểm bắt đầu + điểm cuối tạo thành hình chữ nhật.
    private (int Row, int Column)? _selectionAnchor;
    private (int Row, int Column)? _selectionEnd;
    private (int Row, int Column)? _pendingSelectionAnchor;
    private Point _pointerPressPosition;
    private bool _isSelectingCells;
    // Excel-mode: ô được chọn bằng click đơn (hiện viền xanh nhưng chưa vào edit mode)
    private (int Row, int Column)? _singleSelectedCell = null;
    // True khi focus vào TextBox do click chuột (double-click) → không SelectAll
    // False khi focus do bàn phím (Tab/Arrow) → SelectAll như Excel
    internal bool FocusedByMouse { get; set; }
    private readonly DispatcherTimer _autoScrollTimer = new() { Interval = TimeSpan.FromMilliseconds(20) };
    private Vector _autoScrollVelocity;
    private Point _currentPointerWindowPosition;

    public void FocusCell(IndicatorItem targetItem, string colKey)
    {
        if (targetItem == null || ViewModel == null) return;
        ActiveField = colKey;
        IndicatorsGrid.SelectedItem = targetItem;
        IndicatorsGrid.ScrollIntoView(targetItem, null);

        Dispatcher.UIThread.Post(() =>
        {
            if (ActiveCellBoxes.TryGetValue((targetItem, colKey), out var tb))
            {
                tb.Focus();
                tb.SelectAll();
            }
            else
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (ActiveCellBoxes.TryGetValue((targetItem, colKey), out var tb2))
                    {
                        tb2.Focus();
                        tb2.SelectAll();
                    }
                    else
                    {
                        var foundTb = IndicatorsGrid.GetVisualDescendants()
                            .OfType<TextBox>()
                            .FirstOrDefault(t => t.DataContext == targetItem
                                && string.Equals(t.Tag?.ToString(), colKey, StringComparison.OrdinalIgnoreCase)
                                && t.IsVisible);
                        if (foundTb != null)
                        {
                            foundTb.Focus();
                            foundTb.SelectAll();
                        }
                    }
                }, DispatcherPriority.Loaded);
            }
        }, DispatcherPriority.Render);
    }

    public void NavigateCell(IndicatorItem currentItem, string currentColKey, int rowDelta, int colDelta)
    {
        if (ViewModel == null) return;
        var list = ViewModel.FilteredIndicators;
        int currentIndex = list.IndexOf(currentItem);
        if (currentIndex < 0) return;

        var headerList = ViewModel.DynamicHeaders;
        int colIndex = 0;
        for (int i = 0; i < headerList.Count; i++)
        {
            if (headerList[i].FldCode == currentColKey)
            {
                colIndex = i;
                break;
            }
        }

        int newColIndex = colIndex + colDelta;
        int targetRowIndex = currentIndex;

        if (rowDelta != 0)
        {
            int step = rowDelta > 0 ? 1 : -1;
            int checkIndex = currentIndex + step;
            while (checkIndex >= 0 && checkIndex < list.Count)
            {
                if (list[checkIndex].IsEditable)
                {
                    targetRowIndex = checkIndex;
                    break;
                }
                checkIndex += step;
            }
        }
        else if (colDelta != 0)
        {
            if (newColIndex >= 0 && newColIndex < headerList.Count)
            {
                // Di chuyển trong cùng một hàng
            }
            else if (newColIndex >= headerList.Count)
            {
                // Xuống hàng kế tiếp, cột đầu tiên
                newColIndex = 0;
                int checkIndex = currentIndex + 1;
                while (checkIndex >= 0 && checkIndex < list.Count)
                {
                    if (list[checkIndex].IsEditable)
                    {
                        targetRowIndex = checkIndex;
                        break;
                    }
                    checkIndex++;
                }
            }
            else if (newColIndex < 0)
            {
                // Lên hàng trước, cột cuối cùng
                newColIndex = Math.Max(0, headerList.Count - 1);
                int checkIndex = currentIndex - 1;
                while (checkIndex >= 0 && checkIndex < list.Count)
                {
                    if (list[checkIndex].IsEditable)
                    {
                        targetRowIndex = checkIndex;
                        break;
                    }
                    checkIndex--;
                }
            }
        }

        newColIndex = Math.Clamp(newColIndex, 0, Math.Max(0, headerList.Count - 1));
        var targetColKey = headerList.Count > newColIndex ? headerList[newColIndex].FldCode : currentColKey;
        var targetItem = list[targetRowIndex];

        FocusCell(targetItem, targetColKey);
    }


    private void OnGridScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (_isSelectingCells || (_selectionAnchor != null && _selectionEnd != null))
        {
            ApplyCellRangeVisuals();
        }
    }

    private void OnCellRangePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        StopAutoScroll();

        if (!e.GetCurrentPoint(_owner).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var hit = _owner.InputHitTest(e.GetPosition(_owner)) as Visual;
        if (!TryGetCellCoordinates(hit, out var coordinates)) return;

        bool isDoubleClick = e.ClickCount >= 2;

        _pendingSelectionAnchor = coordinates;
        _pointerPressPosition = e.GetPosition(_owner);
        _selectionAnchor = null;
        _selectionEnd = null;
        _isSelectingCells = false;

        var textBox = hit as TextBox ?? hit?.FindAncestorOfType<TextBox>();

        // Cập nhật ActiveField và trạng thái chọn theo loại click
        if (ViewModel != null && coordinates.Row >= 0 && coordinates.Row < ViewModel.FilteredIndicators.Count)
        {
            var cols = GetSelectableColumnKeys();
            if (coordinates.Column >= 0 && coordinates.Column < cols.Count)
                ActiveField = cols[coordinates.Column];

            if (isDoubleClick)
            {
                // Click đúp: xóa single-cell selection, cho phép TextBox vào chế độ chỉnh sửa
                _singleSelectedCell = null;
                // Đánh dấu focus từ chuột → GotFocus sẽ không SelectAll, cursor đặt tại vị trí click
                FocusedByMouse = true;
                _pendingSelectionAnchor = null; // Không kích hoạt drag selection nhiều ô khi đúp click
            }
            else
            {
                // Nếu click vào một ô ĐANG ĐƯỢC FOCUS (đang có dấu nháy chỉnh sửa):
                // Cho phép bôi đen text bình thường trong ô đó, KHÔNG kích hoạt drag selection nhiều ô
                if (textBox != null && textBox.IsFocused)
                {
                    _singleSelectedCell = null;
                    _pendingSelectionAnchor = null; // Cho phép bôi đen nội dung trong ô
                }
                else
                {
                    // Click đơn vào ô chưa focus: chỉ hiển thị viền xanh trên ô, KHÔNG vào chế độ chỉnh sửa
                    _singleSelectedCell = coordinates;
                    _pendingSelectionAnchor = coordinates;
                }
            }
        }

        ApplyCellRangeVisuals();

        if (isDoubleClick)
        {
            // Click đúp: cho TextBox nhận event tự nhiên → GotFocus → hiện dấu nháy (caret)
            if (textBox != null)
            {
                textBox.Focus();
                // Không handle event để TextBox nhận PointerPressed và tự đặt vị trí con trỏ
            }
            else
            {
                e.Handled = true;
            }
        }
        else
        {
            if (textBox != null && textBox.IsFocused)
            {
                // Đang focus trong ô: cho phép bôi đen text tự nhiên bên trong ô
            }
            else
            {
                // Click đơn từ ngoài: chuyển focus sang DataGrid (chỉ khoanh viền ô, không hiện dấu nháy)
                IndicatorsGrid.Focus();
                e.Handled = true;
            }
        }
    }

    private void OnCellEditPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount < 2 || !e.GetCurrentPoint(_owner).Properties.IsLeftButtonPressed) return;
        var textBox = e.Source as TextBox ?? (e.Source as Visual)?.FindAncestorOfType<TextBox>();
        if (textBox == null || !textBox.IsFocused || !TryGetCellCoordinates(textBox, out _)) return;
        if (textBox.DataContext is IndicatorItem item && textBox.Tag is string field
            && (!item.IsCellEditable(field) || item.HasConflict(field))) return;

        // TextBox's double-click selects a word and can leave CaretIndex at its start.
        // Hit-test the click after that handler, using the layout of the unformatted
        // edit text, instead of collapsing the word selection at the wrong end.
        textBox.UpdateLayout();
        var presenter = textBox.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault();
        if (presenter == null) return;
        int caret = Math.Clamp(presenter.TextLayout.HitTestPoint(e.GetPosition(presenter)).TextPosition,
            0, textBox.Text?.Length ?? 0);
        textBox.CaretIndex = caret;
        textBox.SelectionStart = caret;
        textBox.SelectionEnd = caret;
    }

    private void OnIndicatorsGridPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_pendingSelectionAnchor is not { } pending || !e.GetCurrentPoint(_owner).Properties.IsLeftButtonPressed)
        {
            StopAutoScroll();
            return;
        }

        var position = e.GetPosition(_owner);
        _currentPointerWindowPosition = position;

        if (!_isSelectingCells && Math.Abs(position.X - _pointerPressPosition.X) < 4 && Math.Abs(position.Y - _pointerPressPosition.Y) < 4)
            return;

        UpdateAutoScrollVelocity(position);
        UpdateSelectionFromPosition(position);

        if (_isSelectingCells)
        {
            // Khi đã kéo chọn vùng, không để TextBox chuyển thao tác này thành bôi chữ.
            e.Handled = true;
        }
    }

    private void OnIndicatorsGridPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton == MouseButton.Left)
        {
            StopAutoScroll();
            _isSelectingCells = false;
            _pendingSelectionAnchor = null;
        }
    }

    private void UpdateAutoScrollVelocity(Point windowPosition)
    {
        if (GridScrollViewer == null) return;

        var origin = GridScrollViewer.TranslatePoint(new Point(0, 0), _owner);
        if (origin is not { } org) return;

        var posInViewer = new Point(windowPosition.X - org.X, windowPosition.Y - org.Y);
        double viewerWidth = GridScrollViewer.Bounds.Width;
        double viewerHeight = GridScrollViewer.Bounds.Height;

        if (viewerWidth <= 0 || viewerHeight <= 0) return;

        double vx = 0, vy = 0;
        const double edgeMargin = 45;
        const double maxSpeed = 35;

        // Trục Y (cuộn lên / xuống)
        if (posInViewer.Y < edgeMargin)
        {
            double dist = edgeMargin - posInViewer.Y;
            vy = -Math.Min(maxSpeed, Math.Max(4, dist * 0.6));
        }
        else if (posInViewer.Y > viewerHeight - edgeMargin)
        {
            double dist = posInViewer.Y - (viewerHeight - edgeMargin);
            vy = Math.Min(maxSpeed, Math.Max(4, dist * 0.6));
        }

        // Trục X (cuộn trái / phải)
        if (posInViewer.X < edgeMargin)
        {
            double dist = edgeMargin - posInViewer.X;
            vx = -Math.Min(maxSpeed, Math.Max(4, dist * 0.6));
        }
        else if (posInViewer.X > viewerWidth - edgeMargin)
        {
            double dist = posInViewer.X - (viewerWidth - edgeMargin);
            vx = Math.Min(maxSpeed, Math.Max(4, dist * 0.6));
        }

        _autoScrollVelocity = new Vector(vx, vy);

        if (Math.Abs(vx) > 0.01 || Math.Abs(vy) > 0.01)
        {
            if (!_autoScrollTimer.IsEnabled)
            {
                _autoScrollTimer.Start();
            }
        }
        else
        {
            if (_autoScrollTimer.IsEnabled)
            {
                _autoScrollTimer.Stop();
            }
        }
    }

    private void OnAutoScrollTick(object? sender, EventArgs e)
    {
        if ((!_isSelectingCells && _pendingSelectionAnchor == null) || GridScrollViewer == null)
        {
            StopAutoScroll();
            return;
        }

        var curOffset = GridScrollViewer.Offset;
        double newX = Math.Max(0, curOffset.X + _autoScrollVelocity.X);
        double newY = Math.Max(0, curOffset.Y + _autoScrollVelocity.Y);

        if (GridScrollViewer.Extent.Width > GridScrollViewer.Viewport.Width)
        {
            double maxX = GridScrollViewer.Extent.Width - GridScrollViewer.Viewport.Width;
            newX = Math.Min(newX, maxX);
        }
        else
        {
            newX = 0;
        }

        if (GridScrollViewer.Extent.Height > GridScrollViewer.Viewport.Height)
        {
            double maxY = GridScrollViewer.Extent.Height - GridScrollViewer.Viewport.Height;
            newY = Math.Min(newY, maxY);
        }
        else
        {
            newY = 0;
        }

        if (Math.Abs(newX - curOffset.X) > 0.01 || Math.Abs(newY - curOffset.Y) > 0.01)
        {
            GridScrollViewer.Offset = new Vector(newX, newY);
        }

        // Cập nhật lại selection theo vị trí hiện tại sau khi đã cuộn
        UpdateSelectionFromPosition(_currentPointerWindowPosition);
    }

    private void StopAutoScroll()
    {
        if (_autoScrollTimer.IsEnabled)
        {
            _autoScrollTimer.Stop();
        }
        _autoScrollVelocity = default;
    }

    private void UpdateSelectionFromPosition(Point windowPosition)
    {
        if (_pendingSelectionAnchor is not { } pending || ViewModel == null) return;

        var hit = _owner.InputHitTest(windowPosition) as Visual;
        bool gotCoordinates = TryGetCellCoordinates(hit, out var coordinates);

        // Nếu chuột nằm ngoài khung nhìn của GridScrollViewer hoặc hit không trúng cell (ví dụ trúng tiêu đề hoặc thanh cuộn)
        if (!gotCoordinates && GridScrollViewer != null && GridScrollViewer.TranslatePoint(new Point(0, 0), _owner) is { } org)
        {
            var posInViewer = new Point(windowPosition.X - org.X, windowPosition.Y - org.Y);
            var clampedPosInViewer = new Point(
                Math.Clamp(posInViewer.X, 20, Math.Max(20, GridScrollViewer.Bounds.Width - 20)),
                Math.Clamp(posInViewer.Y, 20, Math.Max(20, GridScrollViewer.Bounds.Height - 20))
            );
            var clampedWindowPos = new Point(org.X + clampedPosInViewer.X, org.Y + clampedPosInViewer.Y);
            hit = _owner.InputHitTest(clampedWindowPos) as Visual;
            gotCoordinates = TryGetCellCoordinates(hit, out coordinates);
        }

        if (!gotCoordinates) return;

        if (!_isSelectingCells)
        {
            _selectionAnchor = pending;
            _isSelectingCells = true;
        }

        if (coordinates == _selectionEnd) return;

        _selectionEnd = coordinates;
        ApplyCellRangeVisuals();
    }

    private bool TryGetCellCoordinates(Visual? source, out (int Row, int Column) coordinates)
    {
        coordinates = default;
        if (ViewModel == null || source == null) return false;

        // 1. Tìm bất kỳ phần tử nào (hoặc tổ tiên) có Tag xác định tên cột và DataContext là IndicatorItem
        var tagged = ((source as Control)?.Tag is string && (source as Control)?.DataContext is IndicatorItem)
            ? (source as Control)
            : source.GetVisualAncestors().OfType<Control>().FirstOrDefault(c => c.Tag is string t && !string.IsNullOrEmpty(t) && c.DataContext is IndicatorItem);

        if (tagged != null && tagged.DataContext is IndicatorItem taggedItem && tagged.Tag is string colKey && !string.IsNullOrEmpty(colKey))
        {
            var columns = GetSelectableColumnKeys();
            var row = ViewModel.FilteredIndicators.IndexOf(taggedItem);
            var column = columns.IndexOf(colKey);
            if (row >= 0 && column >= 0)
            {
                coordinates = (row, column);
                return true;
            }
        }

        // 2. Fallback tìm DataGridCell
        var cell = source as DataGridCell ?? source.FindAncestorOfType<DataGridCell>();
        if (cell == null || cell.DataContext is not IndicatorItem item)
        {
            return false;
        }

        return TryGetCellCoordinates(item, GetColumnFromCell(cell), out coordinates);
    }

    private bool TryGetCellCoordinates(IndicatorItem item, DataGridColumn? dataGridColumn, out (int Row, int Column) coordinates)
    {
        coordinates = default;
        if (ViewModel == null) return false;

        var columnKey = GetColumnKeyFromColumn(dataGridColumn);
        var columns = GetSelectableColumnKeys();
        var row = ViewModel.FilteredIndicators.IndexOf(item);
        var column = columns.IndexOf(columnKey);
        if (row < 0 || column < 0)
        {
            return false; // Không chọn cột thao tác hoặc ô không phải dữ liệu.
        }

        coordinates = (row, column);
        return true;
    }

    private List<string> GetSelectableColumnKeys() => IndicatorsGrid.Columns
        .Where(column => column.IsVisible)
        .OrderBy(column => column.DisplayIndex)
        .Select(GetColumnKeyFromColumn)
        .Where(key => !string.IsNullOrEmpty(key))
        .ToList();

    /// <summary>
    /// DataGridCell của Avalonia 12 không công khai thuộc tính Column. Các cell trong
    /// DataGridCellsPresenter luôn được sắp theo DisplayIndex, nên ánh xạ bằng vị trí
    /// hiển thị để vẫn đúng cả khi người dùng đổi thứ tự cột.
    /// </summary>
    private DataGridColumn? GetColumnFromCell(DataGridCell cell)
    {
        // Thứ tự VisualChildren của Avalonia không ổn định khi hàng có TextBox và khi
        // DataGrid virtualize. Xác định theo vị trí màn hình thực tế của cell trước.
        var pointInGrid = cell.TranslatePoint(new Point(cell.Bounds.Width / 2, cell.Bounds.Height / 2), IndicatorsGrid);
        if (pointInGrid is { } point)
        {
            double rightEdge = 0;
            foreach (var column in IndicatorsGrid.Columns.Where(column => column.IsVisible).OrderBy(column => column.DisplayIndex))
            {
                rightEdge += column.ActualWidth;
                if (point.X <= rightEdge)
                    return column;
            }
        }

        // Fallback cho cell chưa được bố trí xong trong lượt render đầu tiên.
        var presenter = cell.FindAncestorOfType<DataGridCellsPresenter>();
        if (presenter == null) return null;

        var cellIndex = presenter.GetVisualChildren().OfType<DataGridCell>().ToList().IndexOf(cell);
        if (cellIndex < 0) return null;

        return IndicatorsGrid.Columns
            .Where(column => column.IsVisible)
            .OrderBy(column => column.DisplayIndex)
            .ElementAtOrDefault(cellIndex);
    }

    private void ApplyCellRangeVisuals()
    {
        // 1. Áp dụng viền/nền vùng chọn cho tất cả TextBox (các ô có thể chỉnh sửa)
        foreach (var textBox in IndicatorsGrid.GetVisualDescendants().OfType<TextBox>())
        {
            if (textBox.DataContext is not IndicatorItem item || textBox.Tag is not string field) continue;
            
            // Bỏ qua nếu đang ở chế độ so sánh Excel
            if (_hasComparisonDifference(item, field)) continue;

            bool isSelected = IsInSelectedCellRange(item, field) || IsSingleSelectedCell(item, field);
            if (isSelected && !item.HasConflict(field))
            {
                // Viền xanh dương đậm 1.5px và nền xanh nhạt vẽ bên trong TextBox (chuẩn Excel, không làm phồng hay dịch chuyển ô)
                textBox.BorderBrush = new SolidColorBrush(Color.Parse("#2563EB"));
                textBox.Background = new SolidColorBrush(Color.Parse("#DBEAFE"));
                textBox.BorderThickness = new Thickness(1.5);
            }
            else
            {
                bool hasConflict = item.HasConflict(field);
                bool isExtUpdated = item.IsExternallyUpdated(field);
                textBox.BorderBrush = new SolidColorBrush(Color.Parse(hasConflict ? "#DC2626" : (isExtUpdated ? "#16A34A" : (textBox.IsFocused ? "#2563EB" : "#CBD5E1"))));
                textBox.Background = new SolidColorBrush(Color.Parse(hasConflict ? "#FEF2F2" : (isExtUpdated ? "#F0FDF4" : "#FFFFFF")));
                textBox.BorderThickness = new Thickness(isExtUpdated ? 1.5 : 1);
            }
        }

        // 2. Áp dụng viền/nền vùng chọn cho tất cả Border bọc ngoài (bao gồm cả các ô không cho phép điền / header / readonly / static)
        foreach (var border in IndicatorsGrid.GetVisualDescendants().OfType<Border>())
        {
            if (border.DataContext is not IndicatorItem item || border.Tag is not string field || string.IsNullOrEmpty(field)) continue;

            bool isEditableCell = (field.Equals("STT", StringComparison.OrdinalIgnoreCase) || 
                                   field.Equals("IndCode", StringComparison.OrdinalIgnoreCase) || 
                                   field.Equals("IndName", StringComparison.OrdinalIgnoreCase) || 
                                   field.Equals("IndUnit", StringComparison.OrdinalIgnoreCase))
                ? item.IsSubInd
                : item.IsCellEditable(field);

            if (isEditableCell)
            {
                // Ô có thể chỉnh sửa thì TextBox đã tự hiển thị viền/nền
                border.Background = Brushes.Transparent;
                border.BorderBrush = Brushes.Transparent;
                border.BorderThickness = new Thickness(0);
            }
            else
            {
                bool isSelected = IsInSelectedCellRange(item, field) || IsSingleSelectedCell(item, field);
                if (isSelected)
                {
                    border.Background = new SolidColorBrush(Color.Parse("#DBEAFE"));
                    border.BorderBrush = new SolidColorBrush(Color.Parse("#2563EB"));
                    border.BorderThickness = new Thickness(1.5);
                }
                else
                {
                    border.Background = Brushes.Transparent;
                    border.BorderBrush = Brushes.Transparent;
                    border.BorderThickness = new Thickness(0);
                }
            }
        }
    }

    internal bool IsInSelectedCellRange(IndicatorItem item, string fieldCode)
    {
        if (ViewModel == null || _selectionAnchor is not { } anchor || _selectionEnd is not { } end)
        {
            return false;
        }

        var row = ViewModel.FilteredIndicators.IndexOf(item);
        var col = GetSelectableColumnKeys().IndexOf(fieldCode);
        return row >= Math.Min(anchor.Row, end.Row) && row <= Math.Max(anchor.Row, end.Row) &&
               col >= Math.Min(anchor.Column, end.Column) && col <= Math.Max(anchor.Column, end.Column);
    }

    /// <summary>
    /// Kiểm tra ô có phải là ô đang được chọn bằng click đơn (Excel single-click selection).
    /// Ô này hiển thị viền xanh nhưng KHÔNG ở chế độ chỉnh sửa (chưa có dấu nháy).
    /// </summary>
    internal bool IsSingleSelectedCell(IndicatorItem item, string fieldCode)
    {
        if (ViewModel == null || _singleSelectedCell is not { } single) return false;
        var row = ViewModel.FilteredIndicators.IndexOf(item);
        var col = GetSelectableColumnKeys().IndexOf(fieldCode);
        return row == single.Row && col == single.Column;
    }


    private async void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Z && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            {
                if (ViewModel != null && ViewModel.Redo(out var affItem, out var affCol))
                {
                    e.Handled = true;
                    if (affItem != null && !string.IsNullOrEmpty(affCol))
                    {
                        FocusCell(affItem, affCol);
                    }
                    return;
                }
            }
            else
            {
                if (ViewModel != null && ViewModel.Undo(out var affItem, out var affCol))
                {
                    e.Handled = true;
                    if (affItem != null && !string.IsNullOrEmpty(affCol))
                    {
                        FocusCell(affItem, affCol);
                    }
                    return;
                }
            }
        }
        else if (e.Key == Key.Y && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            if (ViewModel != null && ViewModel.Redo(out var affItem, out var affCol))
            {
                e.Handled = true;
                if (affItem != null && !string.IsNullOrEmpty(affCol))
                {
                    FocusCell(affItem, affCol);
                }
                return;
            }
        }
        else if ((e.Key is Key.Delete or Key.Back) &&
                 !e.KeyModifiers.HasFlag(KeyModifiers.Control) &&
                 !e.KeyModifiers.HasFlag(KeyModifiers.Alt) &&
                 TryClearSelectedCells(out var clearedCount))
        {
            e.Handled = true;
            ApplyCellRangeVisuals();
            if (clearedCount > 0)
            {
                ShowToast($"Đã xóa dữ liệu trong {clearedCount} ô.");
            }
            return;
        }
        else if (e.Key is Key.Up or Key.Down or Key.Left or Key.Right or Key.Tab or Key.Enter)
        {
            var topLevel = TopLevel.GetTopLevel(_owner);
            var focused = topLevel?.FocusManager?.GetFocusedElement();

            // Nếu người dùng KHÔNG đang nhập trong TextBox (chỉ đang click chọn ô có viền xanh):
            if (focused is not TextBox && _singleSelectedCell is { } singleCell && ViewModel != null)
            {
                int rDelta = 0;
                int cDelta = 0;
                if (e.Key == Key.Up) rDelta = -1;
                else if (e.Key == Key.Down || e.Key == Key.Enter) rDelta = (e.KeyModifiers & KeyModifiers.Shift) != 0 ? -1 : 1;
                else if (e.Key == Key.Left) cDelta = -1;
                else if (e.Key == Key.Right || e.Key == Key.Tab) cDelta = (e.KeyModifiers & KeyModifiers.Shift) != 0 ? -1 : 1;

                var list = ViewModel.FilteredIndicators;
                var cols = GetSelectableColumnKeys();

                int curRow = singleCell.Row;
                int curCol = singleCell.Column;

                int targetRow = curRow;
                int targetCol = curCol + cDelta;

                if (rDelta != 0)
                {
                    int step = rDelta > 0 ? 1 : -1;
                    int checkIndex = curRow + step;
                    while (checkIndex >= 0 && checkIndex < list.Count)
                    {
                        if (list[checkIndex].IsEditable)
                        {
                            targetRow = checkIndex;
                            break;
                        }
                        checkIndex += step;
                    }
                }
                else if (cDelta != 0)
                {
                    if (targetCol < 0)
                    {
                        targetCol = Math.Max(0, cols.Count - 1);
                        int checkIndex = curRow - 1;
                        while (checkIndex >= 0 && checkIndex < list.Count)
                        {
                            if (list[checkIndex].IsEditable)
                            {
                                targetRow = checkIndex;
                                break;
                            }
                            checkIndex--;
                        }
                    }
                    else if (targetCol >= cols.Count)
                    {
                        targetCol = 0;
                        int checkIndex = curRow + 1;
                        while (checkIndex >= 0 && checkIndex < list.Count)
                        {
                            if (list[checkIndex].IsEditable)
                            {
                                targetRow = checkIndex;
                                break;
                            }
                            checkIndex++;
                        }
                    }
                }

                targetCol = Math.Clamp(targetCol, 0, Math.Max(0, cols.Count - 1));
                if (targetRow >= 0 && targetRow < list.Count)
                {
                    e.Handled = true;
                    _singleSelectedCell = (targetRow, targetCol);
                    if (targetCol >= 0 && targetCol < cols.Count)
                    {
                        ActiveField = cols[targetCol];
                    }
                    IndicatorsGrid.ScrollIntoView(list[targetRow], null);
                    ApplyCellRangeVisuals();
                    return;
                }
            }
        }
        else if (e.Key == Key.C && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            var topLevel = TopLevel.GetTopLevel(_owner);
            var focused = topLevel?.FocusManager?.GetFocusedElement();

            // Text selection takes priority, including the entire cell text and
            // any row selection left over from earlier grid navigation.
            if (focused is TextBox tb && !string.IsNullOrEmpty(tb.SelectedText))
            {
                return;
            }

            // Không có vùng chọn văn bản: sao chép vùng ô hoặc dòng được chọn.
            e.Handled = true;
            await CopySelectedRowsToClipboardAsync();
        }
        else if (e.Key == Key.V && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            e.Handled = true;
            await PasteClipboardAsync();
        }
    }

    private bool TryClearSelectedCells(out int clearedCount)
    {
        clearedCount = 0;
        if (ViewModel == null) return false;

        var anchor = _selectionAnchor ?? _singleSelectedCell;
        var end = _selectionEnd ?? _singleSelectedCell;
        if (anchor is not { } start || end is not { } finish) return false;

        var columns = GetSelectableColumnKeys();
        int firstRow = Math.Min(start.Row, finish.Row);
        int lastRow = Math.Max(start.Row, finish.Row);
        int firstColumn = Math.Min(start.Column, finish.Column);
        int lastColumn = Math.Max(start.Column, finish.Column);
        if (firstRow < 0 || lastRow >= ViewModel.FilteredIndicators.Count ||
            firstColumn < 0 || lastColumn >= columns.Count)
        {
            return false;
        }

        var rows = ViewModel.FilteredIndicators
            .Skip(firstRow)
            .Take(lastRow - firstRow + 1)
            .ToList();
        var selectedColumns = columns
            .Skip(firstColumn)
            .Take(lastColumn - firstColumn + 1)
            .ToList();
        clearedCount = ViewModel.ClearCells(rows, selectedColumns);
        return true;
    }

    public void OnCellTextBoxGotFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox tb)
        {
            if (tb.Tag is string tag && !string.IsNullOrEmpty(tag))
            {
                ActiveField = tag;
            }
            if (tb.DataContext is IndicatorItem item)
            {
                IndicatorsGrid.SelectedItem = item;
            }
            // SelectAll chỉ khi focus từ bàn phím; không SelectAll khi focus từ double-click chuột
            if (!FocusedByMouse)
            {
                Dispatcher.UIThread.Post(() => tb.SelectAll());
            }
            FocusedByMouse = false;
        }
    }

    private string GetColumnKeyFromColumn(DataGridColumn? col)
    {
        if (col == null || ViewModel == null) return string.Empty;
        int idx = IndicatorsGrid.Columns.IndexOf(col);
        if (idx == 1) return "STT";
        if (idx == 2) return "IndCode";
        if (idx == 3) return "IndName";
        if (idx == 4) return "IndUnit";
        if (idx >= 5)
        {
            int dynIdx = idx - 5;
            if (dynIdx >= 0 && dynIdx < ViewModel.DynamicHeaders.Count)
            {
                return ViewModel.DynamicHeaders[dynIdx].FldCode;
            }
        }
        return string.Empty;
    }



    public async Task PasteClipboardAsync()
    {
        try
        {
            var text = await TextCopy.ClipboardService.GetTextAsync();
            if (string.IsNullOrWhiteSpace(text)) return;

            IndicatorItem? targetItem = null;
            var topLevel = TopLevel.GetTopLevel(_owner);
            var focused = topLevel?.FocusManager?.GetFocusedElement();

            if (focused is TextBox tb && tb.DataContext is IndicatorItem indFromTb)
            {
                targetItem = indFromTb;
                if (tb.Tag is string tag && !string.IsNullOrEmpty(tag))
                {
                    ActiveField = tag;
                }
            }
            else if (IndicatorsGrid.SelectedItem is IndicatorItem selItem)
            {
                targetItem = selItem;
            }

            if (string.IsNullOrEmpty(ActiveField) && IndicatorsGrid.CurrentColumn != null)
            {
                ActiveField = GetColumnKeyFromColumn(IndicatorsGrid.CurrentColumn);
            }

            if (ViewModel != null)
            {
                ViewModel.PasteFromClipboard(text, targetItem, ActiveField);
                ShowToast("Đã dán dữ liệu từ Clipboard vào bảng!", icon: "📥");
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Lỗi dán clipboard: {ex.Message}");
        }
    }

    /// <summary>
    /// Sao chép toàn bộ dữ liệu các dòng được chọn ra Clipboard theo chuẩn TSV (Tab-separated) để dán trực tiếp vào Excel
    /// </summary>
    public async Task CopySelectedRowsToClipboardAsync()
    {
        if (ViewModel == null) return;

        // Ưu tiên vùng ô được kéo chọn. Giữ đúng hình chữ nhật để khi dán vào Excel
        // số hàng/cột và vị trí các ô trống không bị thay đổi.
        var targetAnchor = _selectionAnchor ?? _singleSelectedCell ?? _pendingSelectionAnchor;
        var targetEnd = _selectionEnd ?? _singleSelectedCell ?? _pendingSelectionAnchor;

        if (targetAnchor is { } anchor && targetEnd is { } end)
        {
            var columns = GetSelectableColumnKeys();
            var firstRow = Math.Min(anchor.Row, end.Row);
            var lastRow = Math.Max(anchor.Row, end.Row);
            var firstColumn = Math.Min(anchor.Column, end.Column);
            var lastColumn = Math.Max(anchor.Column, end.Column);

            if (firstRow >= 0 && lastRow < ViewModel.FilteredIndicators.Count &&
                firstColumn >= 0 && lastColumn < columns.Count)
            {
                var selectedText = ReportClipboard.ToTsv(
                    ViewModel.FilteredIndicators.Skip(firstRow).Take(lastRow - firstRow + 1),
                    columns.Skip(firstColumn).Take(lastColumn - firstColumn + 1).ToList());
                await TextCopy.ClipboardService.SetTextAsync(selectedText);
                var cellCount = (lastRow - firstRow + 1) * (lastColumn - firstColumn + 1);
                ViewModel.StatusMessage = $"Đã sao chép {cellCount} ô dữ liệu vào Clipboard.";
                ShowToast($"Đã sao chép {cellCount} ô vào Clipboard!");
                return;
            }
        }

        var selectedRows = new List<IndicatorItem>();
        if (IndicatorsGrid.SelectedItems.Count > 0)
        {
            selectedRows = ViewModel.FilteredIndicators
                .Where(i => IndicatorsGrid.SelectedItems.Contains(i))
                .ToList();
        }

        if (selectedRows.Count == 0)
        {
            if (IndicatorsGrid.SelectedItem is IndicatorItem sel)
            {
                selectedRows.Add(sel);
            }
            else
            {
                var topLevel = TopLevel.GetTopLevel(_owner);
                var focused = topLevel?.FocusManager?.GetFocusedElement();
                if (focused is TextBox tb && tb.DataContext is IndicatorItem tbItem)
                {
                    selectedRows.Add(tbItem);
                }
            }
        }

        if (selectedRows.Count == 0) return;

        var visibleKeys = ViewModel.GetVisibleColumnKeys();
        var tsv = ReportClipboard.ToTsv(selectedRows, visibleKeys);
        if (!string.IsNullOrEmpty(tsv))
        {
            await TextCopy.ClipboardService.SetTextAsync(tsv);
            ViewModel.StatusMessage = $"Đã sao chép {selectedRows.Count} dòng dữ liệu vào Clipboard (sẵn sàng dán vào Excel).";
            ShowToast($"Đã sao chép {selectedRows.Count} dòng vào Clipboard!");
        }
    }

}
