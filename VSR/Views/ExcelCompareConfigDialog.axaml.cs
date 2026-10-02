using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Interactivity;
using VSR.Helpers;
using VSR.Models;

namespace VSR.Views;

public class ExcelComparePairItem : INotifyPropertyChanged
{
    public string Key { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;

    private string? _selectedExcelColumn;
    public string? SelectedExcelColumn
    {
        get => _selectedExcelColumn;
        set
        {
            if (_selectedExcelColumn != value)
            {
                _selectedExcelColumn = value;
                OnPropertyChanged();
            }
        }
    }

    public ObservableCollection<string> AvailableExcelColumns { get; } = new();

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? propName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
}

public class ExcelDataColumnPairItem : INotifyPropertyChanged
{
    private ColumnHeaderInfo? _selectedTableColumn;
    public ColumnHeaderInfo? SelectedTableColumn
    {
        get => _selectedTableColumn;
        set
        {
            if (_selectedTableColumn != value)
            {
                _selectedTableColumn = value;
                OnPropertyChanged();
            }
        }
    }

    private string? _selectedExcelColumn;
    public string? SelectedExcelColumn
    {
        get => _selectedExcelColumn;
        set
        {
            if (_selectedExcelColumn != value)
            {
                _selectedExcelColumn = value;
                OnPropertyChanged();
            }
        }
    }

    public ObservableCollection<ColumnHeaderInfo> AvailableTableColumns { get; } = new();
    public ObservableCollection<string> AvailableExcelColumns { get; } = new();

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? propName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
}

public partial class ExcelCompareConfigDialog : Window
{
    private readonly List<string> _excelColumns = new();
    private readonly List<ColumnHeaderInfo> _tableColumns = new();
    private bool _isInitializing = true;

    public ObservableCollection<ExcelComparePairItem> ComparePairs { get; } = new();
    public ObservableCollection<ExcelDataColumnPairItem> DataColumnPairs { get; } = new();

    public bool IsConfirmed { get; private set; }

    public bool MatchStt => ChkStt.IsChecked == true;
    public bool MatchCode => ChkCode.IsChecked == true;
    public bool MatchName => ChkName.IsChecked == true;
    public bool MatchUnit => ChkUnit.IsChecked == true;

    /// <summary>
    /// Ánh xạ từ cột chuẩn của Bảng dữ liệu ("STT", "IndCode", "IndName", "IndUnit") -> Tên cột tương ứng trong Excel.
    /// </summary>
    public Dictionary<string, string> CriteriaMappings
    {
        get
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in ComparePairs)
            {
                if (!string.IsNullOrWhiteSpace(pair.Key) && !string.IsNullOrWhiteSpace(pair.SelectedExcelColumn))
                {
                    map[pair.Key] = pair.SelectedExcelColumn;
                }
            }
            return map;
        }
    }

    /// <summary>
    /// Ánh xạ từ FldCode của cột Bảng dữ liệu (ví dụ "FN01", "FN02") -> Tên cột tương ứng trong Excel.
    /// </summary>
    public Dictionary<string, string> DataColumnMappings
    {
        get
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in DataColumnPairs)
            {
                if (pair.SelectedTableColumn != null &&
                    !string.IsNullOrWhiteSpace(pair.SelectedTableColumn.FldCode) &&
                    !string.IsNullOrWhiteSpace(pair.SelectedExcelColumn))
                {
                    map[pair.SelectedTableColumn.FldCode] = pair.SelectedExcelColumn;
                }
            }
            return map;
        }
    }

    public ExcelCompareConfigDialog()
    {
        InitializeComponent();
    }

    public ExcelCompareConfigDialog(string filePath, List<string> excelColumns, List<ColumnHeaderInfo>? tableColumns = null) : this()
    {
        _excelColumns.AddRange(excelColumns);
        if (tableColumns != null && tableColumns.Count > 0)
        {
            _tableColumns.AddRange(tableColumns);
        }
        else
        {
            // Fallback nếu không có cấu hình cột động
            _tableColumns.Add(new ColumnHeaderInfo { FldCode = "FN01", HeaderName = "Số liệu thực hiện" });
        }

        TxtInfo.Text = $"Tệp Excel: {Path.GetFileName(filePath)} ({excelColumns.Count} cột)";
        ItemsComparePairs.ItemsSource = ComparePairs;
        ItemsDataColumnPairs.ItemsSource = DataColumnPairs;

        // Tự động tích tiêu chí ban đầu phù hợp với các cột có trong Excel
        bool hasCodeInExcel = excelColumns.Any(c =>
        {
            var clean = VietnameseNumberHelper.CleanSearchKey(c);
            return clean.Contains("machitieu") || clean == "ma" || clean == "code" || clean == "indcode";
        });
        bool hasSttInExcel = excelColumns.Any(c =>
        {
            var clean = VietnameseNumberHelper.CleanSearchKey(c);
            return clean == "stt" || clean == "tt" || clean == "sothutu";
        });
        bool hasNameInExcel = excelColumns.Any(c =>
        {
            var clean = VietnameseNumberHelper.CleanSearchKey(c);
            return clean.Contains("tenchitieu") || clean == "chitieu" || clean == "ten" || clean == "name";
        });
        bool hasUnitInExcel = excelColumns.Any(c =>
        {
            var clean = VietnameseNumberHelper.CleanSearchKey(c);
            return clean.Contains("donvitinh") || clean == "dvt" || clean == "donvi" || clean == "unit";
        });

        if (hasCodeInExcel)
        {
            ChkCode.IsChecked = true;
            ChkName.IsChecked = true;
            ChkUnit.IsChecked = hasUnitInExcel;
        }
        else
        {
            ChkStt.IsChecked = hasSttInExcel || true;
            ChkName.IsChecked = hasNameInExcel || true;
            ChkUnit.IsChecked = hasUnitInExcel || true;
        }

        // Khởi tạo các cặp cột so sánh số liệu ban đầu
        InitDataColumnPairs();

        _isInitializing = false;
        UpdateComparePairs();
    }

    private void InitDataColumnPairs()
    {
        DataColumnPairs.Clear();

        var usedExcelCols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var colHeader in _tableColumns)
        {
            var pair = CreateDataColumnPairItem(colHeader);
            
            // Tìm cột excel phù hợp nhất theo tên
            var colClean = VietnameseNumberHelper.CleanSearchKey(colHeader.HeaderName);
            var bestExcel = _excelColumns.FirstOrDefault(c =>
                !usedExcelCols.Contains(c) && (
                VietnameseNumberHelper.CleanSearchKey(c) == colClean ||
                VietnameseNumberHelper.CleanSearchKey(c) == VietnameseNumberHelper.CleanSearchKey(colHeader.FldCode)));

            if (string.IsNullOrEmpty(bestExcel))
            {
                // Chọn cột excel đầu tiên chưa bị dùng bởi tiêu chuẩn hay cột khác
                bestExcel = _excelColumns.FirstOrDefault(c =>
                {
                    var clean = VietnameseNumberHelper.CleanSearchKey(c);
                    bool isStandard = clean.Contains("machitieu") || clean == "ma" || clean == "stt" || clean == "tt" || clean.Contains("tenchitieu") || clean.Contains("donvitinh");
                    return !isStandard && !usedExcelCols.Contains(c);
                });
            }

            pair.SelectedExcelColumn = bestExcel ?? _excelColumns.LastOrDefault() ?? string.Empty;
            if (!string.IsNullOrEmpty(pair.SelectedExcelColumn))
            {
                usedExcelCols.Add(pair.SelectedExcelColumn);
            }

            DataColumnPairs.Add(pair);
        }

        UpdateDataColumnsNotice();
    }

    private ExcelDataColumnPairItem CreateDataColumnPairItem(ColumnHeaderInfo? defaultTableCol = null)
    {
        var item = new ExcelDataColumnPairItem();

        foreach (var tc in _tableColumns)
        {
            item.AvailableTableColumns.Add(tc);
        }
        foreach (var ec in _excelColumns)
        {
            item.AvailableExcelColumns.Add(ec);
        }

        item.SelectedTableColumn = defaultTableCol ?? _tableColumns.FirstOrDefault();
        item.SelectedExcelColumn = _excelColumns.FirstOrDefault() ?? string.Empty;

        return item;
    }

    private void OnAddDataColumnPairClick(object? sender, RoutedEventArgs e)
    {
        var unusedTableCol = _tableColumns.FirstOrDefault(tc => !DataColumnPairs.Any(p => p.SelectedTableColumn?.FldCode == tc.FldCode))
            ?? _tableColumns.FirstOrDefault();

        var newItem = CreateDataColumnPairItem(unusedTableCol);
        
        // Chọn cột Excel chưa dùng nếu có
        var usedExcel = DataColumnPairs.Select(p => p.SelectedExcelColumn).Where(s => !string.IsNullOrEmpty(s)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var freeExcel = _excelColumns.FirstOrDefault(c => !usedExcel.Contains(c));
        if (!string.IsNullOrEmpty(freeExcel))
        {
            newItem.SelectedExcelColumn = freeExcel;
        }

        DataColumnPairs.Add(newItem);
        UpdateDataColumnsNotice();
    }

    private void OnDeleteDataColumnPairClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ExcelDataColumnPairItem pair)
        {
            DataColumnPairs.Remove(pair);
            UpdateDataColumnsNotice();
        }
    }

    private void UpdateDataColumnsNotice()
    {
        if (PanelNoDataColumnsNotice != null)
        {
            PanelNoDataColumnsNotice.IsVisible = DataColumnPairs.Count == 0;
        }
    }

    private void OnCriterionCheckChanged(object? sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        UpdateComparePairs();
    }

    private void UpdateComparePairs()
    {
        // 1. Xác định các tiêu chí được chọn
        var activeCriteria = new List<(string Key, string DisplayName)>();
        if (ChkStt.IsChecked == true) activeCriteria.Add(("STT", "STT"));
        if (ChkCode.IsChecked == true) activeCriteria.Add(("IndCode", "Mã chỉ tiêu"));
        if (ChkName.IsChecked == true) activeCriteria.Add(("IndName", "Tên chỉ tiêu"));
        if (ChkUnit.IsChecked == true) activeCriteria.Add(("IndUnit", "Đơn vị tính"));

        if (activeCriteria.Count == 0)
        {
            ComparePairs.Clear();
            ItemsComparePairs.IsVisible = false;
            PanelFreeCompareNotice.IsVisible = true;
            return;
        }

        ItemsComparePairs.IsVisible = true;
        PanelFreeCompareNotice.IsVisible = false;

        // 2. Đồng bộ danh sách ComparePairs với activeCriteria
        var existingMap = ComparePairs.ToDictionary(p => p.Key, p => p);
        ComparePairs.Clear();

        foreach (var (key, displayName) in activeCriteria)
        {
            if (existingMap.TryGetValue(key, out var existingPair))
            {
                ComparePairs.Add(existingPair);
            }
            else
            {
                var newPair = new ExcelComparePairItem
                {
                    Key = key,
                    DisplayName = displayName
                };

                foreach (var col in _excelColumns)
                {
                    newPair.AvailableExcelColumns.Add(col);
                }

                // Tự động chọn cột Excel khớp nhất theo tên
                newPair.SelectedExcelColumn = FindBestMatchingExcelColumn(key, displayName);
                ComparePairs.Add(newPair);
            }
        }
    }

    private string FindBestMatchingExcelColumn(string key, string displayName)
    {
        var targetClean = VietnameseNumberHelper.CleanSearchKey(displayName);

        // 1. Khớp chính xác hoặc gần đúng theo tên
        var match = _excelColumns.FirstOrDefault(c => VietnameseNumberHelper.CleanSearchKey(c) == targetClean);
        if (!string.IsNullOrEmpty(match)) return match;

        // 2. Khớp theo từ khóa đặc thù
        if (key == "STT")
        {
            match = _excelColumns.FirstOrDefault(c =>
            {
                var k = VietnameseNumberHelper.CleanSearchKey(c);
                return k == "stt" || k == "tt" || k == "sothutu";
            });
        }
        else if (key == "IndCode")
        {
            match = _excelColumns.FirstOrDefault(c =>
            {
                var k = VietnameseNumberHelper.CleanSearchKey(c);
                return k.Contains("machitieu") || k == "ma" || k == "code" || k == "indcode";
            });
        }
        else if (key == "IndName")
        {
            match = _excelColumns.FirstOrDefault(c =>
            {
                var k = VietnameseNumberHelper.CleanSearchKey(c);
                return k.Contains("tenchitieu") || k == "chitieu" || k == "ten" || k == "name";
            });
        }
        else if (key == "IndUnit")
        {
            match = _excelColumns.FirstOrDefault(c =>
            {
                var k = VietnameseNumberHelper.CleanSearchKey(c);
                return k.Contains("donvitinh") || k == "dvt" || k == "donvi" || k == "unit";
            });
        }

        return match ?? _excelColumns.FirstOrDefault() ?? string.Empty;
    }

    private void OnCompareClick(object? sender, RoutedEventArgs e)
    {
        IsConfirmed = true;
        Close();
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e)
    {
        IsConfirmed = false;
        Close();
    }
}
