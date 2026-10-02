using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using VSR.Helpers;
using VSR.Models;

namespace VSR.Services;

internal static class ReportExcelExporter
{
    public static async Task<(bool Success, string Message)> ExportAsync(string filePath, List<IndicatorItem> indicators, List<ColumnHeaderInfo> headers)
    {
        return await Task.Run(() =>
        {
            try
            {
                if (indicators.Count == 0)
                    return (false, "Không có dữ liệu để xuất Excel.");

                using var workbook = new XLWorkbook();
                var worksheet = workbook.Worksheets.Add("Báo cáo");

                // Cấu hình trang in & lưới
                worksheet.ShowGridLines = true;
                worksheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;
                worksheet.PageSetup.PaperSize = XLPaperSize.A4Paper;

                // Xác định các cột dữ liệu
                var dataCols = headers.Count > 0
                    ? headers.Select(h => (
                        HeaderName: !string.IsNullOrWhiteSpace(h.HeaderName) ? h.HeaderName : h.FldCode,
                        FldCode: h.FldCode,
                        IsString: h.IsStringColumn
                    )).ToList()
                    : new List<(string HeaderName, string FldCode, bool IsString)> { ("Giá trị", "FN01", false) };

                // Match reports with dynamic child-row controls, not ordinary fixed hierarchies.
                bool includeParentCode = indicators.Any(i => i.AllowAddRow || i.IsSubInd);
                int parentCodeCol = 5 + dataCols.Count;
                int totalCols = 4 + dataCols.Count + (includeParentCode ? 1 : 0);

                // Chỉ xuất bảng dữ liệu; không thêm tiêu đề cơ quan, quốc hiệu hoặc khối ký tên.
                int headerRow = 1;
                worksheet.Row(headerRow).Height = 28;

                worksheet.Cell(headerRow, 1).Value = "STT";
                worksheet.Cell(headerRow, 2).Value = "Mã chỉ tiêu";
                worksheet.Cell(headerRow, 3).Value = "Tên chỉ tiêu";
                worksheet.Cell(headerRow, 4).Value = "Đơn vị tính";

                for (int i = 0; i < dataCols.Count; i++)
                {
                    worksheet.Cell(headerRow, 5 + i).Value = dataCols[i].HeaderName;
                }

                if (includeParentCode)
                    worksheet.Cell(headerRow, parentCodeCol).Value = "Mã chỉ tiêu cha";

                var headerRange = worksheet.Range(headerRow, 1, headerRow, totalCols);
                headerRange.Style.Font.Bold = true;
                headerRange.Style.Font.FontSize = 11;
                headerRange.Style.Font.FontName = "Times New Roman";
                headerRange.Style.Font.FontColor = XLColor.White;
                headerRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#1E40AF");
                headerRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                headerRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                headerRange.Style.Alignment.WrapText = true;

                // Dữ liệu chỉ tiêu
                int currentRow = headerRow + 1;
                foreach (var ind in indicators)
                {
                    // Col 1: STT (Chuỗi / Ký hiệu) -> Wrap text
                    var sttCell = worksheet.Cell(currentRow, 1);
                    sttCell.Value = ind.SttDisplay;
                    sttCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    sttCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                    sttCell.Style.Alignment.WrapText = true;

                    // Col 2: Mã chỉ tiêu (Chuỗi) -> Wrap text
                    var codeCell = worksheet.Cell(currentRow, 2);
                    codeCell.Value = ind.IndCode;
                    codeCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    codeCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                    codeCell.Style.Alignment.WrapText = true;

                    // Col 3: Tên chỉ tiêu (Chuỗi) -> Wrap text
                    var nameCell = worksheet.Cell(currentRow, 3);
                    nameCell.Value = ind.IndName;
                    nameCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
                    nameCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                    nameCell.Style.Alignment.WrapText = true;
                    if (ind.Level > 0)
                    {
                        nameCell.Style.Alignment.Indent = Math.Min(ind.Level, 5);
                    }

                    // Col 4: Đơn vị tính (Chuỗi) -> Wrap text
                    var unitCell = worksheet.Cell(currentRow, 4);
                    unitCell.Value = ind.IndUnit;
                    unitCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    unitCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                    unitCell.Style.Alignment.WrapText = true;

                    // Các cột dữ liệu
                    for (int i = 0; i < dataCols.Count; i++)
                    {
                        var cell = worksheet.Cell(currentRow, 5 + i);
                        cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                        var colMeta = dataCols[i];
                        var fld = colMeta.FldCode;
                        var rawVal = ind.GetColumnValue(fld);
                        if (string.IsNullOrWhiteSpace(rawVal) && dataCols.Count == 1)
                        {
                            rawVal = ind.Value;
                        }

                        if (ind.IsHeader)
                        {
                            cell.Value = "";
                        }
                        else if (!string.IsNullOrWhiteSpace(rawVal) && rawVal != "-")
                        {
                            if (colMeta.IsString)
                            {
                                cell.Value = rawVal;
                                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
                                cell.Style.Alignment.WrapText = true;
                            }
                            else
                            {
                                var stdNumStr = VietnameseNumberHelper.ToStandardDecimalString(rawVal);
                                if (double.TryParse(stdNumStr, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var dblVal))
                                {
                                    cell.Value = dblVal;
                                    // Với số nguyên, không dùng định dạng có phần thập phân tùy chọn
                                    cell.Style.NumberFormat.Format = dblVal == Math.Truncate(dblVal)
                                        ? "#,##0"
                                        : "#,##0.###";
                                    cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                                }
                                else
                                {
                                    cell.Value = rawVal;
                                    cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
                                    cell.Style.Alignment.WrapText = true;
                                }
                            }
                        }
                        else
                        {
                            cell.Value = ind.IsEditable ? "" : "-";
                            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                        }
                    }

                    // Col 5+dataCols.Count (parentCodeCol): Mã chỉ tiêu cha (Chuỗi) -> Wrap text
                    string parentCode = string.Empty;
                    if (!string.IsNullOrWhiteSpace(ind.ParentId))
                    {
                        var parentItem = indicators.FirstOrDefault(p => p.IndId == ind.ParentId);
                        if (parentItem != null && !string.IsNullOrWhiteSpace(parentItem.IndCode))
                        {
                            parentCode = parentItem.IndCode;
                        }
                    }

                    if (string.IsNullOrWhiteSpace(parentCode) && ind.IsSubInd)
                    {
                        int indIndex = indicators.IndexOf(ind);
                        if (indIndex > 0)
                        {
                            var fallbackParent = indicators.Take(indIndex).LastOrDefault(p => !p.IsSubInd && (p.AllowAddRow || p.IsHeader || p.Level < ind.Level));
                            if (fallbackParent != null && !string.IsNullOrWhiteSpace(fallbackParent.IndCode))
                            {
                                parentCode = fallbackParent.IndCode;
                            }
                        }
                    }

                    if (includeParentCode)
                    {
                        var parentCodeCell = worksheet.Cell(currentRow, parentCodeCol);
                        parentCodeCell.Value = parentCode;
                        parentCodeCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                        parentCodeCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                        parentCodeCell.Style.Alignment.WrapText = true;
                    }

                    var rowRange = worksheet.Range(currentRow, 1, currentRow, totalCols);
                    rowRange.Style.Font.FontName = "Times New Roman";
                    rowRange.Style.Font.FontSize = 11;
                    rowRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

                    if (ind.IsHeader)
                    {
                        rowRange.Style.Font.Bold = true;
                        rowRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#EEF2FF"); // Soft Indigo
                        rowRange.Style.Font.FontColor = XLColor.FromHtml("#1E3A8A");
                    }
                    else if (!ind.IsEditable)
                    {
                        rowRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#F8FAFC"); // Light Gray
                        rowRange.Style.Font.FontColor = XLColor.FromHtml("#334155");
                    }

                    currentRow++;
                }

                // Thêm Border rõ nét cho từng ô trong toàn bộ bảng
                var entireTableRange = worksheet.Range(headerRow, 1, currentRow - 1, totalCols);
                entireTableRange.Style.Border.TopBorder = XLBorderStyleValues.Thin;
                entireTableRange.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
                entireTableRange.Style.Border.LeftBorder = XLBorderStyleValues.Thin;
                entireTableRange.Style.Border.RightBorder = XLBorderStyleValues.Thin;
                entireTableRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
                entireTableRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                entireTableRange.Style.Border.TopBorderColor = XLColor.Black;
                entireTableRange.Style.Border.BottomBorderColor = XLColor.Black;
                entireTableRange.Style.Border.LeftBorderColor = XLColor.Black;
                entireTableRange.Style.Border.RightBorderColor = XLColor.Black;
                entireTableRange.Style.Border.InsideBorderColor = XLColor.Black;
                entireTableRange.Style.Border.OutsideBorderColor = XLColor.Black;

                // Riêng đường phân cách giữa các cột trong dòng Header giữ viền sáng để dễ nhìn
                headerRange.Style.Border.InsideBorderColor = XLColor.FromHtml("#93C5FD");

                // Đặt chiều rộng cột tối ưu
                worksheet.Column(1).Width = 8;  // STT
                worksheet.Column(2).Width = 16; // Mã chỉ tiêu
                worksheet.Column(3).Width = 46; // Tên chỉ tiêu
                worksheet.Column(4).Width = 15; // Đơn vị tính
                for (int i = 0; i < dataCols.Count; i++)
                {
                    worksheet.Column(5 + i).Width = 20; // Cột số liệu
                }
                if (includeParentCode)
                    worksheet.Column(parentCodeCol).Width = 18; // Mã chỉ tiêu cha

                workbook.SaveAs(filePath);
                return (true, $"Đã xuất {indicators.Count} chỉ tiêu ra file Excel thành công!");
            }
            catch (IOException)
            {
                return (false, "Không thể ghi đè file vì file đang được mở trong Excel. Vui lòng đóng file Excel hoặc lưu với tên khác!");
            }
            catch (Exception ex)
            {
                return (false, $"Lỗi khi xuất file Excel: {ex.Message}");
            }
        });
    }
}
