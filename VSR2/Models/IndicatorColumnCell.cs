using System;
using VSR.ViewModels;

namespace VSR.Models;

public class IndicatorColumnCell : ViewModelBase
{
    private readonly IndicatorItem _item;
    private readonly ColumnHeaderInfo _header;
    private readonly Action? _onValueChanged;
    private readonly bool _canEditReport;

    public IndicatorColumnCell(IndicatorItem item, ColumnHeaderInfo header, bool canEditReport, Action? onValueChanged = null)
    {
        _item = item;
        _header = header;
        _canEditReport = canEditReport;
        _onValueChanged = onValueChanged;
    }

    public IndicatorItem Item => _item;
    public ColumnHeaderInfo Header => _header;
    public string HeaderName => _header.HeaderName;
    public string FldCode => _header.FldCode;
    public bool IsString => _header.IsStringColumn;
    public bool IsEditable => _canEditReport && _item.IsEditable && !_item.IsCalculated;
    public bool IsReadOnly => !IsEditable;
    public string BackgroundHex => IsEditable ? "#FFFFFF" : "#F8FAFC";
    public string ForegroundHex => IsEditable ? "#0F172A" : "#64748B";
    public string BorderBrushHex => IsEditable ? "#CBD5E1" : "#E2E8F0";

    public string Value
    {
        get => _item.GetColumnValue(_header.FldCode);
        set
        {
            if (_item.GetColumnValue(_header.FldCode) != value)
            {
                _item.SetColumnValue(_header.FldCode, value);
                OnPropertyChanged();
                _onValueChanged?.Invoke();
            }
        }
    }

    public void NotifyValueChanged()
    {
        OnPropertyChanged(nameof(Value));
    }
}
