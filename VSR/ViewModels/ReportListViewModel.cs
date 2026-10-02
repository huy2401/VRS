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

public sealed class ReportListViewModel : ViewModelBase
{
    private readonly Action _rebuild;
    public ObservableCollection<ReportItem> FilteredReports { get; } = new();
    public ReportListViewModel(Action rebuild) => _rebuild = rebuild;

    private IEnumerable<ReportItem> AllRows() => FilteredReports
        .Concat(FilteredReports.Where(r => r.IsGroupHeader).SelectMany(r => r.GroupChildren)).Distinct();

    public void Clear()
    {
        foreach (var row in AllRows()) row.PropertyChanged -= OnReportItemPropertyChanged;
        FilteredReports.Clear();
        NotifySelectionChanged();
        UpdateExpandAllButtonState();
    }

    public void ReplaceRows(IEnumerable<ReportItem> rows)
    {
        foreach (var row in AllRows()) row.PropertyChanged -= OnReportItemPropertyChanged;
        FilteredReports.Clear();
        foreach (var row in rows) FilteredReports.Add(row);
        foreach (var row in AllRows()) row.PropertyChanged += OnReportItemPropertyChanged;
        NotifySelectionChanged();
        UpdateExpandAllButtonState();
    }

    internal readonly HashSet<string> CollapsedGroups = new(StringComparer.OrdinalIgnoreCase);
    internal readonly HashSet<string> ExpandedGroups = new(StringComparer.OrdinalIgnoreCase);
    public bool HasGroupHeaders => FilteredReports.Any(r => r.IsGroupHeader);
    public bool IsAllExpanded => HasGroupHeaders && FilteredReports.Where(r => r.IsGroupHeader).All(r => r.IsExpanded);
    public string ExpandAllButtonIcon => IsAllExpanded ? "🔼" : "🔽";
    public string ExpandAllButtonText => IsAllExpanded ? "Thu gọn tất cả" : "Mở rộng tất cả";

    public void ToggleGroupExpand(ReportItem groupHeader)
    {
        if (!groupHeader.IsGroupHeader) return;

        groupHeader.IsExpanded = !groupHeader.IsExpanded;

        if (groupHeader.IsExpanded)
        {
            if (!string.IsNullOrEmpty(groupHeader.ObjName))
            {
                ExpandedGroups.Add(groupHeader.ObjName);
                CollapsedGroups.Remove(groupHeader.ObjName);
            }
            var idx = FilteredReports.IndexOf(groupHeader);
            if (idx >= 0 && groupHeader.GroupChildren != null)
            {
                for (int i = 0; i < groupHeader.GroupChildren.Count; i++)
                {
                    FilteredReports.Insert(idx + 1 + i, groupHeader.GroupChildren[i]);
                }
            }
        }
        else
        {
            if (!string.IsNullOrEmpty(groupHeader.ObjName))
            {
                CollapsedGroups.Add(groupHeader.ObjName);
                ExpandedGroups.Remove(groupHeader.ObjName);
            }
            if (groupHeader.GroupChildren != null)
            {
                foreach (var child in groupHeader.GroupChildren)
                {
                    FilteredReports.Remove(child);
                }
            }
        }

        UpdateExpandAllButtonState();
    }

    public void ToggleExpandAll()
    {
        if (IsAllExpanded)
        {
            CollapseAllGroups();
        }
        else
        {
            ExpandAllGroups();
        }
    }

    public void ExpandAllGroups()
    {
        var groupHeaders = FilteredReports.Where(r => r.IsGroupHeader).ToList();
        CollapsedGroups.Clear();
        foreach (var gh in groupHeaders)
        {
            if (!string.IsNullOrEmpty(gh.ObjName))
            {
                ExpandedGroups.Add(gh.ObjName);
            }
        }
        _rebuild();
    }

    public void CollapseAllGroups()
    {
        var groupHeaders = FilteredReports.Where(r => r.IsGroupHeader).ToList();
        ExpandedGroups.Clear();
        foreach (var gh in groupHeaders)
        {
            if (!string.IsNullOrEmpty(gh.ObjName))
            {
                CollapsedGroups.Add(gh.ObjName);
            }
        }
        _rebuild();
    }

    public void UpdateExpandAllButtonState()
    {
        OnPropertyChanged(nameof(HasGroupHeaders));
        OnPropertyChanged(nameof(IsAllExpanded));
        OnPropertyChanged(nameof(ExpandAllButtonIcon));
        OnPropertyChanged(nameof(ExpandAllButtonText));
    }

    /// <summary>
    /// Lấy toàn bộ danh sách báo cáo (lá / dòng dữ liệu thực) đang được tích chọn,
    /// bao gồm cả các dòng con nằm trong nhóm đang bị thu gọn.
    /// </summary>
    public List<ReportItem> GetAllSelectedReports()
    {
        var list = new List<ReportItem>();
        var groupHeaders = FilteredReports.Where(r => r.IsGroupHeader).ToList();
        if (groupHeaders.Count > 0)
        {
            foreach (var gh in groupHeaders)
            {
                if (gh.GroupChildren != null)
                {
                    list.AddRange(gh.GroupChildren.Where(c => c.IsSelected));
                }
            }
        }
        else
        {
            list.AddRange(FilteredReports.Where(r => !r.IsGroupHeader && r.IsSelected));
        }
        return list;
    }

    /// <summary>
    /// Lấy toàn bộ danh sách báo cáo thực tế (không tính dòng tiêu đề nhóm cha).
    /// </summary>
    public List<ReportItem> GetAllActualFilteredReports()
    {
        var list = new List<ReportItem>();
        var groupHeaders = FilteredReports.Where(r => r.IsGroupHeader).ToList();
        if (groupHeaders.Count > 0)
        {
            foreach (var gh in groupHeaders)
            {
                if (gh.GroupChildren != null)
                {
                    list.AddRange(gh.GroupChildren);
                }
            }
        }
        else
        {
            list.AddRange(FilteredReports.Where(r => !r.IsGroupHeader));
        }
        return list;
    }

    private int _selectedInputCount, _selectedAggregateCount, _selectedSubmitCount, _selectedApprovalCount, _selectedCorrectionCount, _selectedTrackingCorrectionCount;
    private bool? _allSelected = false;
    public int SelectedInputReportsCount => _selectedInputCount;
    public bool HasSelectedInputReports => SelectedInputReportsCount > 0;

    public int SelectedAggregateReportsCount => _selectedAggregateCount;
    public bool HasSelectedAggregateReports => SelectedAggregateReportsCount > 0;

    public int SelectedSubmitReportsCount => _selectedSubmitCount;
    public bool HasSelectedSubmitReports => SelectedSubmitReportsCount > 0;

    public int SelectedApprovalReportsCount => _selectedApprovalCount;
    public bool HasSelectedApprovalReports => SelectedApprovalReportsCount > 0;

    public int SelectedCorrectionReportsCount => _selectedCorrectionCount;
    public bool HasSelectedCorrectionReports => SelectedCorrectionReportsCount > 0;

    public int SelectedTrackingCorrectionReportsCount => _selectedTrackingCorrectionCount;
    public bool HasSelectedTrackingCorrectionReports => SelectedTrackingCorrectionReportsCount > 0;

    private bool _isUpdatingAllSelected = false;
    public bool? IsAllSelected
    {
        get => _allSelected;
        set
        {
            if (_isUpdatingAllSelected) return;
            _isUpdatingAllSelected = true;
            try
            {
                foreach (var row in GetAllActualFilteredReports()) row.IsSelected = value == true;
                foreach (var group in FilteredReports.Where(r => r.IsGroupHeader)) group.IsSelected = value == true;
            }
            finally { _isUpdatingAllSelected = false; }
            NotifySelectionChanged();
        }
    }
    public void NotifySelectionChanged()
    {
        _selectedInputCount = _selectedAggregateCount = _selectedSubmitCount = _selectedApprovalCount = _selectedCorrectionCount = _selectedTrackingCorrectionCount = 0;
        var actual = GetAllActualFilteredReports();
        int selected = 0;
        foreach (var r in actual.Where(r => r.IsSelected))
        {
            selected++;
            if (r.IsInputCategory) _selectedInputCount++;
            if (r.IsAggregateCategory) _selectedAggregateCount++;
            if (r.IsSubmitCategory && (r.StateId == 2 || r.Status == "2" || r.Status == "2.0" || r.DisplayStatusName.Contains("trình"))) _selectedSubmitCount++;
            if (r.CanApprovalApprove) _selectedApprovalCount++;
            if (r.IsApprovalCategory && r.CorrectionReq > 0) _selectedCorrectionCount++;
            if (r.CanRequestCorrection) _selectedTrackingCorrectionCount++;
        }
        _allSelected = selected == 0 ? false : selected == actual.Count ? true : null;
        OnPropertyChanged(nameof(SelectedInputReportsCount));
        OnPropertyChanged(nameof(HasSelectedInputReports));
        OnPropertyChanged(nameof(SelectedAggregateReportsCount));
        OnPropertyChanged(nameof(HasSelectedAggregateReports));
        OnPropertyChanged(nameof(SelectedSubmitReportsCount));
        OnPropertyChanged(nameof(HasSelectedSubmitReports));
        OnPropertyChanged(nameof(SelectedApprovalReportsCount));
        OnPropertyChanged(nameof(HasSelectedApprovalReports));
        OnPropertyChanged(nameof(SelectedCorrectionReportsCount));
        OnPropertyChanged(nameof(HasSelectedCorrectionReports));
        OnPropertyChanged(nameof(SelectedTrackingCorrectionReportsCount));
        OnPropertyChanged(nameof(HasSelectedTrackingCorrectionReports));
        OnPropertyChanged(nameof(IsAllSelected));
    }

    private void OnReportItemPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (_isUpdatingAllSelected) return;
        if (e.PropertyName == nameof(ReportItem.IsSelected))
        {
            if (sender is ReportItem changedItem)
            {
                if (changedItem.IsGroupHeader && changedItem.GroupChildren != null)
                {
                    // Khi dòng cha được tích chọn hoặc bỏ tích -> đồng bộ cho toàn bộ dòng con
                    foreach (var child in changedItem.GroupChildren)
                    {
                        child.PropertyChanged -= OnReportItemPropertyChanged;
                        child.IsSelected = changedItem.IsSelected;
                        child.PropertyChanged += OnReportItemPropertyChanged;
                    }
                }
                else if (changedItem.ParentGroup != null)
                {
                    // Khi dòng con thay đổi -> cập nhật trạng thái của dòng cha
                    var parent = changedItem.ParentGroup;
                    parent.PropertyChanged -= OnReportItemPropertyChanged;
                    parent.IsSelected = parent.GroupChildren.All(c => c.IsSelected);
                    parent.PropertyChanged += OnReportItemPropertyChanged;
                }
            }

            NotifySelectionChanged();
        }
    }

}
