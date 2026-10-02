using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using VSR.Helpers;
using VSR.Models;

namespace VSR.Services;

internal sealed record ExcelDifference(IndicatorItem Item, string Field, string ExcelValue);

internal static class ReportExcelComparer
{
    public static List<string> ReadExcelHeaderColumns(string filePath)
    {
        if (!System.IO.File.Exists(filePath))
            throw new InvalidOperationException("File Excel không tồn tại.");

        using var fileStream = new System.IO.FileStream(filePath, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.ReadWrite);
        using var memoryStream = new System.IO.MemoryStream();
        fileStream.CopyTo(memoryStream);
        memoryStream.Position = 0;
        using var workbook = new XLWorkbook(memoryStream);
        var sheet = workbook.Worksheets.FirstOrDefault() ?? throw new InvalidOperationException("File Excel rỗng.");
        var lastRow = sheet.LastRowUsed()?.RowNumber() ?? 0;
        var lastColumn = sheet.LastColumnUsed()?.ColumnNumber() ?? 0;
        if (lastRow == 0 || lastColumn == 0) throw new InvalidOperationException("File Excel rỗng.");

        int headerRow = 1;
        for (int r = 1; r <= Math.Min(20, lastRow); r++)
        {
            bool hasText = false;
            for (int c = 1; c <= lastColumn; c++)
            {
                if (!string.IsNullOrWhiteSpace(sheet.Cell(r, c).GetString()))
                {
                    hasText = true;
                    break;
                }
            }
            if (hasText)
            {
                headerRow = r;
                break;
            }
        }

        var columns = new List<string>();
        for (int col = 1; col <= lastColumn; col++)
        {
            var headerName = sheet.Cell(headerRow, col).GetString().Trim();
            if (string.IsNullOrWhiteSpace(headerName))
            {
                headerName = $"Cột {col}";
            }
            columns.Add(headerName);
        }
        return columns;
    }

    public static List<ExcelDifference> CompareWithExcelConfig(
        string filePath, IReadOnlyList<IndicatorItem> indicators, IReadOnlyList<ColumnHeaderInfo> headers,
        bool matchStt,
        bool matchCode,
        bool matchName,
        bool matchUnit,
        Dictionary<string, string> criteriaMappings,
        Dictionary<string, string> dataColumnMappings)
    {
        if (!System.IO.File.Exists(filePath))
            throw new InvalidOperationException("File Excel không tồn tại.");

        using var fileStream = new System.IO.FileStream(filePath, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.ReadWrite);
        using var memoryStream = new System.IO.MemoryStream();
        fileStream.CopyTo(memoryStream);
        memoryStream.Position = 0;
        using var workbook = new XLWorkbook(memoryStream);
        var sheet = workbook.Worksheets.FirstOrDefault() ?? throw new InvalidOperationException("File Excel rỗng.");
        var lastRow = sheet.LastRowUsed()?.RowNumber() ?? 0;
        var lastColumn = sheet.LastColumnUsed()?.ColumnNumber() ?? 0;
        if (lastRow == 0 || lastColumn == 0) throw new InvalidOperationException("File Excel rỗng.");

        // 1. Tìm dòng header
        int headerRow = 1;
        for (int r = 1; r <= Math.Min(20, lastRow); r++)
        {
            bool hasText = false;
            for (int c = 1; c <= lastColumn; c++)
            {
                if (!string.IsNullOrWhiteSpace(sheet.Cell(r, c).GetString()))
                {
                    hasText = true;
                    break;
                }
            }
            if (hasText)
            {
                headerRow = r;
                break;
            }
        }

        // 2. Định vị các cột trong Excel
        var excelColNameToIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int col = 1; col <= lastColumn; col++)
        {
            var headerName = sheet.Cell(headerRow, col).GetString().Trim();
            if (string.IsNullOrWhiteSpace(headerName))
            {
                headerName = $"Cột {col}";
            }
            if (!excelColNameToIndex.ContainsKey(headerName))
            {
                excelColNameToIndex[headerName] = col;
            }
        }

        // 3. Đọc dữ liệu các dòng Excel
        var excelDataRows = new List<Dictionary<string, string>>();

        for (int row = headerRow + 1; row <= lastRow; row++)
        {
            var rowValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            bool hasAnyVal = false;

            for (int col = 1; col <= lastColumn; col++)
            {
                var cellVal = ExcelCellValue(sheet.Cell(row, col));
                var headerName = sheet.Cell(headerRow, col).GetString().Trim();
                if (string.IsNullOrWhiteSpace(headerName)) headerName = $"Cột {col}";

                rowValues[headerName] = cellVal;
                if (!string.IsNullOrWhiteSpace(cellVal)) hasAnyVal = true;
            }

            if (!hasAnyVal) continue;
            excelDataRows.Add(rowValues);
        }

        // 4. Ánh xạ các cột số liệu của Bảng dữ liệu -> Cột trong Excel theo cấu hình người dùng
        var dynamicFldToExcelCol = new Dictionary<string, string>(dataColumnMappings, StringComparer.OrdinalIgnoreCase);

        // Nếu người dùng chưa cấu hình cột nào thì tự động tìm kiếm cột phù hợp
        if (dynamicFldToExcelCol.Count == 0)
        {
            var usedExcelCols = new HashSet<string>(criteriaMappings.Values, StringComparer.OrdinalIgnoreCase);

            foreach (var dyn in headers)
            {
                var dynClean = VietnameseNumberHelper.CleanSearchKey(dyn.HeaderName);
                var matchedExcelCol = excelColNameToIndex.Keys.FirstOrDefault(k =>
                    VietnameseNumberHelper.CleanSearchKey(k) == dynClean ||
                    VietnameseNumberHelper.CleanSearchKey(k) == VietnameseNumberHelper.CleanSearchKey(dyn.FldCode));

                if (string.IsNullOrEmpty(matchedExcelCol))
                {
                    matchedExcelCol = excelColNameToIndex.Keys.FirstOrDefault(k => !usedExcelCols.Contains(k));
                }

                if (!string.IsNullOrEmpty(matchedExcelCol))
                {
                    dynamicFldToExcelCol[dyn.FldCode] = matchedExcelCol;
                    usedExcelCols.Add(matchedExcelCol);
                }
            }

            if (dynamicFldToExcelCol.Count == 0)
            {
                var freeCol = excelColNameToIndex.Keys.FirstOrDefault(k => !usedExcelCols.Contains(k)) ?? excelColNameToIndex.Keys.LastOrDefault();
                if (!string.IsNullOrEmpty(freeCol))
                {
                    dynamicFldToExcelCol["FN01"] = freeCol;
                }
            }
        }

        // 5. Đối chiếu từng dòng chỉ tiêu trong bảng
        var differences = new List<ExcelDifference>();
        bool hasAnyCriteria = matchStt || matchCode || matchName || matchUnit;
        var allReportRows = indicators.ToList();

        // Lấy tên cột Excel tương ứng cho từng tiêu chí
        criteriaMappings.TryGetValue("STT", out var excelSttColName);
        criteriaMappings.TryGetValue("IndCode", out var excelCodeColName);
        criteriaMappings.TryGetValue("IndName", out var excelNameColName);
        criteriaMappings.TryGetValue("IndUnit", out var excelUnitColName);

        for (int indIdx = 0; indIdx < allReportRows.Count; indIdx++)
        {
            var indicator = allReportRows[indIdx];
            Dictionary<string, string>? matchedExcelRow = null;

            if (hasAnyCriteria)
            {
                foreach (var excelRow in excelDataRows)
                {
                    bool isMatch = true;

                    if (matchCode && !string.IsNullOrEmpty(excelCodeColName))
                    {
                        excelRow.TryGetValue(excelCodeColName, out var excelCode);
                        if (string.IsNullOrWhiteSpace(indicator.IndCode) ||
                            string.IsNullOrWhiteSpace(excelCode) ||
                            VietnameseNumberHelper.CleanCode(excelCode) != VietnameseNumberHelper.CleanCode(indicator.IndCode))
                        {
                            isMatch = false;
                        }
                    }

                    if (isMatch && matchName && !string.IsNullOrEmpty(excelNameColName))
                    {
                        excelRow.TryGetValue(excelNameColName, out var excelName);
                        if (string.IsNullOrWhiteSpace(indicator.IndName) ||
                            string.IsNullOrWhiteSpace(excelName) ||
                            VietnameseNumberHelper.CleanSearchKey(excelName) != VietnameseNumberHelper.CleanSearchKey(indicator.IndName))
                        {
                            isMatch = false;
                        }
                    }

                    if (isMatch && matchStt && !string.IsNullOrEmpty(excelSttColName))
                    {
                        excelRow.TryGetValue(excelSttColName, out var excelStt);
                        if (string.IsNullOrWhiteSpace(indicator.SttDisplay) ||
                            string.IsNullOrWhiteSpace(excelStt) ||
                            VietnameseNumberHelper.CleanCode(excelStt) != VietnameseNumberHelper.CleanCode(indicator.SttDisplay))
                        {
                            isMatch = false;
                        }
                    }

                    if (isMatch && matchUnit && !string.IsNullOrEmpty(excelUnitColName))
                    {
                        excelRow.TryGetValue(excelUnitColName, out var excelUnit);
                        if (VietnameseNumberHelper.CleanSearchKey(excelUnit ?? string.Empty) != VietnameseNumberHelper.CleanSearchKey(indicator.IndUnit))
                        {
                            isMatch = false;
                        }
                    }

                    if (isMatch)
                    {
                        matchedExcelRow = excelRow;
                        break;
                    }
                }
            }
            else
            {
                // Chế độ so sánh tự do: Đối chiếu tuần tự từ trên xuống dưới
                if (indIdx < excelDataRows.Count)
                {
                    matchedExcelRow = excelDataRows[indIdx];
                }
            }

            if (matchedExcelRow == null) continue;

            // 6. So sánh các cột số liệu động
            foreach (var (fldCode, excelColName) in dynamicFldToExcelCol)
            {
                string tableVal = indicator.GetColumnValue(fldCode) ?? string.Empty;
                matchedExcelRow.TryGetValue(excelColName, out var excelVal);
                excelVal ??= string.Empty;

                if (!AreExcelValuesEqual(tableVal, excelVal))
                {
                    differences.Add(new ExcelDifference(indicator, fldCode, excelVal));
                }
            }
        }

        return differences;
    }

    private static string ExcelCellValue(IXLCell cell)
    {
        if (cell.IsEmpty()) return string.Empty;
        if (cell.DataType == XLDataType.Number)
        {
            try
            {
                var formatted = cell.GetFormattedString()?.Trim();
                if (!string.IsNullOrEmpty(formatted) && VietnameseNumberHelper.IsNumericValue(formatted))
                {
                    return formatted;
                }
            }
            catch { }
            return cell.GetDouble().ToString("0.###############", System.Globalization.CultureInfo.InvariantCulture);
        }
        return cell.GetString().Trim();
    }

    private static bool AreExcelValuesEqual(string? current, string? excel)
    {
        var curStr = (current ?? string.Empty).Trim();
        var excStr = (excel ?? string.Empty).Trim();

        bool curEmpty = string.IsNullOrWhiteSpace(curStr) || curStr == "-";
        bool excEmpty = string.IsNullOrWhiteSpace(excStr) || excStr == "-";
        if (curEmpty && excEmpty) return true;
        if (curEmpty != excEmpty) return false;

        // Chuẩn hóa về chuỗi số thập phân chuẩn để so sánh số học
        var left = VietnameseNumberHelper.ToStandardDecimalString(curStr);
        var right = VietnameseNumberHelper.ToStandardDecimalString(excStr);

        if (decimal.TryParse(left, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var leftNum) &&
            decimal.TryParse(right, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var rightNum))
        {
            if (leftNum == rightNum) return true;

            int leftDec = GetDecimalPlaces(left);
            int rightDec = GetDecimalPlaces(right);
            int compareDec = Math.Min(leftDec, rightDec);

            if (Math.Round(leftNum, compareDec, MidpointRounding.AwayFromZero) ==
                Math.Round(rightNum, compareDec, MidpointRounding.AwayFromZero))
            {
                return true;
            }

            if (Math.Abs(leftNum - rightNum) < 0.005m)
            {
                return true;
            }

            return false;
        }

        return string.Equals(curStr, excStr, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(VietnameseNumberHelper.CleanSearchKey(curStr), VietnameseNumberHelper.CleanSearchKey(excStr), StringComparison.OrdinalIgnoreCase);
    }

    private static int GetDecimalPlaces(string numStr)
    {
        int dotIndex = numStr.IndexOf('.');
        if (dotIndex < 0) return 0;
        return numStr.Length - dotIndex - 1;
    }
}
