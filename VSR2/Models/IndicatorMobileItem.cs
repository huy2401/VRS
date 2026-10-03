using System;
using System.Collections.Generic;
using System.Linq;
using VSR.ViewModels;

namespace VSR.Models;

public class IndicatorMobileItem : ViewModelBase
{
    public IndicatorItem Item { get; }
    public List<IndicatorColumnCell> Cells { get; }

    public IndicatorMobileItem(IndicatorItem item, IEnumerable<ColumnHeaderInfo> headers, bool canEditReport, Action? onCellChanged)
    {
        Item = item;
        Cells = headers.Select(h => new IndicatorColumnCell(item, h, canEditReport, onCellChanged)).ToList();
    }

    public void RefreshCells()
    {
        foreach (var c in Cells)
        {
            c.NotifyValueChanged();
        }
    }
}
