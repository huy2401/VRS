using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using VSR.Models;

namespace VSR.ViewModels;

public class MobileReportDetailViewModel : ViewModelBase
{
    private readonly ReportEditViewModel _editVm;

    public MobileReportDetailViewModel(ReportItem report, AuthSession session)
    {
        _editVm = new ReportEditViewModel(report, session);
        _editVm.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName is nameof(ReportEditViewModel.IsLoading)
                or nameof(ReportEditViewModel.IsSaving)
                or nameof(ReportEditViewModel.StatusMessage)
                or nameof(ReportEditViewModel.HasError)
                or nameof(ReportEditViewModel.FilledCount)
                or nameof(ReportEditViewModel.TotalCount))
            {
                OnPropertyChanged(e.PropertyName);
            }
        };
    }

    public ReportEditViewModel EditVM => _editVm;
    public ReportItem Report => _editVm.Report;
    public AuthSession Session => _editVm.Session;

    public string Title => Report.ObjName;
    public string Subtitle => $"{Report.TimeName} • {Report.ReportOrgName} • {StatusName}";
    public string StatusName => Report.DisplayStatusName;

    public bool IsLoading => _editVm.IsLoading;
    public bool IsSaving => _editVm.IsSaving;
    public string StatusMessage => _editVm.StatusMessage;
    public bool HasError => _editVm.HasError;

    public int FilledCount => _editVm.FilledCount;
    public int TotalCount => _editVm.TotalCount;
    public string ProgressText => $"Đã điền: {FilledCount}/{TotalCount} chỉ tiêu";

    public bool IsInputCategory => Report.IsInputCategory;
    public bool IsAggregateCategory => Report.IsAggregateCategory;
    public bool CanEdit => Report.CanEdit &&
        ((Report.IsInputCategory && Session.IsInputTabAllowed) ||
         (Report.IsAggregateCategory && Session.IsAggregateTabAllowed));
    public bool CanUseInputActions => Report.IsInputCategory && Session.IsInputTabAllowed;
    public bool CanUseAggregateActions => Report.IsAggregateCategory && Session.IsAggregateTabAllowed;

    public string StatusBackgroundHex => HasError ? "#FEF2F2" : "#EEF2FF";
    public string StatusForegroundHex => HasError ? "#DC2626" : "#1E40AF";

    public ObservableCollection<IndicatorMobileItem> Indicators { get; } = new();

    public async Task InitializeAsync()
    {
        await _editVm.InitializeAsync();
        RebuildMobileIndicators();
    }

    private void RebuildMobileIndicators()
    {
        Indicators.Clear();
        var headers = _editVm.DynamicHeaders.Where(h => !h.IsHidden && h.IsVisible).ToList();

        foreach (var ind in _editVm.AllIndicators)
        {
            var mobileItem = new IndicatorMobileItem(ind, headers, CanEdit, () =>
            {
                _editVm.RecalculateFormulas();
                RefreshCalculatedCells();
            });
            Indicators.Add(mobileItem);
        }
    }

    private void RefreshCalculatedCells()
    {
        foreach (var mi in Indicators.Where(m => m.Item.IsCalculated))
        {
            mi.RefreshCells();
        }
        OnPropertyChanged(nameof(FilledCount));
        OnPropertyChanged(nameof(ProgressText));
    }

    public async Task<bool> SaveAsync()
    {
        if (!CanEdit) return false;
        bool success = await _editVm.SaveToServerAsync();
        if (success)
        {
            RefreshCalculatedCells();
        }
        return success;
    }

    public async Task GetPrePeriodDataAsync()
    {
        if (!CanUseInputActions) return;
        await _editVm.GetPrePeriodDataAsync();
        foreach (var mi in Indicators)
        {
            mi.RefreshCells();
        }
        OnPropertyChanged(nameof(FilledCount));
        OnPropertyChanged(nameof(ProgressText));
    }

    public bool Undo()
    {
        bool success = _editVm.Undo();
        if (success)
        {
            foreach (var mi in Indicators)
            {
                mi.RefreshCells();
            }
            OnPropertyChanged(nameof(FilledCount));
            OnPropertyChanged(nameof(ProgressText));
        }
        return success;
    }

    public async Task<(bool Success, string Message)> AggregateAsync(bool onlyApproved = false)
    {
        if (!CanUseAggregateActions) return (false, "Tài khoản không có quyền tổng hợp báo cáo.");
        var result = await _editVm.AggregateReportAsync(onlyApproved);
        if (result.Success)
        {
            RebuildMobileIndicators();
        }
        return result;
    }

    public async Task<List<AssignedUnitStatus>> GetAssignedUnitsStatusAsync()
    {
        return await _editVm.GetAssignedUnitsStatusAsync();
    }

    public async Task<(bool Success, string Message)> SubmitToLeaderAsync(string opinion)
    {
        if (!CanUseInputActions) return (false, "Tài khoản không có quyền trình báo cáo.");
        return await _editVm.SubmitReportToLeaderAsync(opinion);
    }
}
