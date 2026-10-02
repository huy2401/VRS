using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using System;

namespace VSR.Views;

internal static class ReportGridCursors
{
    internal static readonly Lazy<Cursor> ExcelCellCursor = new(() =>
    {
        using var bitmap = new RenderTargetBitmap(new PixelSize(26, 26), new Vector(96, 96));
        using (var drawing = bitmap.CreateDrawingContext())
        {
            var cross = Geometry.Parse("M 9,2 L 17,2 L 17,9 L 24,9 L 24,17 L 17,17 L 17,24 L 9,24 L 9,17 L 2,17 L 2,9 L 9,9 Z");
            drawing.DrawGeometry(Brushes.White, new Pen(Brushes.Black, 2), cross);
        }
        return new Cursor(bitmap, new PixelPoint(13, 13));
    });
    internal static readonly Lazy<Cursor> CellTextCursor = new(() => new Cursor(StandardCursorType.Ibeam));
}
