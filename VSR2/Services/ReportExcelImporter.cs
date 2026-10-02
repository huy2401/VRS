using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using VSR.Helpers;
using VSR.Models;

namespace VSR.Services;

internal static class ReportExcelImporter
{
    public static async Task<(bool Success, string Message, int MatchedCount)> ImportAsync(string filePath, IList<IndicatorItem> indicators, IReadOnlyList<ColumnHeaderInfo> headers, ReportItem report, AuthSession session)
    {
        if (!File.Exists(filePath))
            return (false, "File Excel không tồn tại.", 0);

        if (indicators.Count == 0)
            return (false, "Chưa nạp danh sách chỉ tiêu của biểu mẫu.", 0);

        try
        {
            var (parsedExcelRows, error) = await Task.Run(() =>
            {
                var rows = new List<(string Stt, string Code, string Name, string Unit, string ParentCode, Dictionary<string, string> Values)>();

                using var fileStream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var memoryStream = new MemoryStream();
                fileStream.CopyTo(memoryStream);
                memoryStream.Position = 0;

                using var workbook = new XLWorkbook(memoryStream);
                var worksheet = workbook.Worksheets.FirstOrDefault();
                if (worksheet == null)
                    return (rows, "File Excel rỗng.");

                var lastRowUsed = worksheet.LastRowUsed();
                var lastColUsed = worksheet.LastColumnUsed();
                if (lastRowUsed == null || lastColUsed == null)
                    return (rows, "File Excel rỗng.");

                int lastRowNum = lastRowUsed.RowNumber();
                int lastColNum = lastColUsed.ColumnNumber();

                // 1. Quét tìm dòng tiêu đề bảng (trong tối đa 25 dòng đầu)
                int headerRowNum = -1;
                int sttCol = -1;
                int codeCol = -1;
                int nameCol = -1;
                int unitCol = -1;
                int parentCodeCol = -1;
                var valColMappings = new List<(int ColIndex, string FldCode, string HeaderText)>();

                for (int r = 1; r <= Math.Min(25, lastRowNum); r++)
                {
                    int tempStt = -1, tempCode = -1, tempName = -1, tempUnit = -1, tempParentCode = -1;

                    for (int c = 1; c <= lastColNum; c++)
                    {
                        var cellText = worksheet.Cell(r, c).GetString().Trim();
                        if (string.IsNullOrWhiteSpace(cellText)) continue;

                        var clean = VietnameseNumberHelper.CleanSearchKey(cellText);

                        if (clean.Contains("machitieucha") || clean.Contains("machitieu_cha") || clean.Contains("macha") || clean.Contains("parentcode") || clean.Contains("parentindcode") || clean.Contains("parent_code") || clean.Contains("chitieucha") || clean.Contains("machitieuphu"))
                        {
                            tempParentCode = c;
                        }
                        else if (clean.Contains("machitieu") || clean == "ma" || clean == "mact" || clean == "maso" || clean == "code" || clean == "indcode" || clean == "machitieubaocao")
                        {
                            tempCode = c;
                        }
                        else if (clean.Contains("tenchitieu") || clean.Contains("tenchitieubaocao") || clean.Contains("tendanhmuc") || clean == "chitieu" || clean == "ten" || clean == "noidung" || clean == "name")
                        {
                            tempName = c;
                        }
                        else if (clean.Contains("donvitinh") || clean == "dvt" || clean == "donvi" || clean == "unit")
                        {
                            tempUnit = c;
                        }
                        else if (clean == "stt" || clean == "tt" || clean == "sott" || clean == "sothutu" || clean == "no" || clean.Contains("chimuc"))
                        {
                            tempStt = c;
                        }
                    }

                    if (tempName != -1 || tempCode != -1)
                    {
                        headerRowNum = r;
                        sttCol = tempStt;
                        codeCol = tempCode;
                        nameCol = tempName;
                        unitCol = tempUnit;
                        parentCodeCol = tempParentCode;
                        break;
                    }
                }

                // Nếu không tìm thấy dòng tiêu đề, fallback mặc định dòng 1
                if (headerRowNum == -1)
                {
                    headerRowNum = 1;
                    sttCol = 1;
                    codeCol = 2;
                    nameCol = 3;
                    unitCol = 4;
                }

                // 2. Khớp các cột giá trị với headers
                for (int c = 1; c <= lastColNum; c++)
                {
                    if (c == sttCol || c == codeCol || c == nameCol || c == unitCol || c == parentCodeCol)
                        continue;

                    var headerText = worksheet.Cell(headerRowNum, c).GetString().Trim();
                    var cleanHead = VietnameseNumberHelper.CleanSearchKey(headerText);

                    // Bỏ qua cột ghi chú nếu có
                    if (cleanHead.Contains("ghichu") || cleanHead.Contains("note"))
                        continue;

                    // Tìm cột khớp trong headers
                    var matchedHeader = headers.FirstOrDefault(h =>
                        VietnameseNumberHelper.CleanSearchKey(h.HeaderName) == cleanHead ||
                        VietnameseNumberHelper.CleanSearchKey(h.FldCode) == cleanHead ||
                        (cleanHead.Length >= 3 && VietnameseNumberHelper.CleanSearchKey(h.HeaderName).Contains(cleanHead)) ||
                        (cleanHead.Length >= 3 && cleanHead.Contains(VietnameseNumberHelper.CleanSearchKey(h.HeaderName))));

                    if (matchedHeader != null)
                    {
                        valColMappings.Add((c, matchedHeader.FldCode, headerText));
                    }
                    else
                    {
                        valColMappings.Add((c, string.Empty, headerText));
                    }
                }

                // Nếu có cột chưa khớp FldCode, gán tuần tự cho các headers còn lại
                if (headers.Count > 0)
                {
                    var assignedFlds = valColMappings.Where(m => !string.IsNullOrWhiteSpace(m.FldCode)).Select(m => m.FldCode).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    var unassignedFlds = headers.Where(h => !assignedFlds.Contains(h.FldCode)).Select(h => h.FldCode).ToList();

                    int unassignedIdx = 0;
                    for (int i = 0; i < valColMappings.Count; i++)
                    {
                        if (string.IsNullOrWhiteSpace(valColMappings[i].FldCode) && unassignedIdx < unassignedFlds.Count)
                        {
                            valColMappings[i] = (valColMappings[i].ColIndex, unassignedFlds[unassignedIdx], valColMappings[i].HeaderText);
                            unassignedIdx++;
                        }
                    }
                }

                // Fallback nếu không có cột nào khớp và file có cột thứ 5 trở đi
                if (valColMappings.Count == 0 && lastColNum >= 5)
                {
                    valColMappings.Add((5, headers.FirstOrDefault()?.FldCode ?? "FN01", "Giá trị"));
                }
                else if (valColMappings.Count > 0 && valColMappings.All(m => string.IsNullOrWhiteSpace(m.FldCode)))
                {
                    for (int i = 0; i < valColMappings.Count; i++)
                    {
                        valColMappings[i] = (valColMappings[i].ColIndex, headers.Count > i ? headers[i].FldCode : $"FN0{i + 1}", valColMappings[i].HeaderText);
                    }
                }

                // 3. Đọc dữ liệu từng dòng
                for (int r = headerRowNum + 1; r <= lastRowNum; r++)
                {
                    var stt = sttCol > 0 ? worksheet.Cell(r, sttCol).GetString().Trim() : "";
                    var code = codeCol > 0 ? worksheet.Cell(r, codeCol).GetString().Trim() : "";
                    var name = nameCol > 0 ? worksheet.Cell(r, nameCol).GetString().Trim() : "";
                    var unit = unitCol > 0 ? worksheet.Cell(r, unitCol).GetString().Trim() : "";
                    var parentCode = parentCodeCol > 0 ? worksheet.Cell(r, parentCodeCol).GetString().Trim() : "";

                    // Bỏ qua các dòng chú thích hoặc chữ ký ở cuối file
                    if (string.IsNullOrWhiteSpace(code) && string.IsNullOrWhiteSpace(name))
                    {
                        var cleanStt = VietnameseNumberHelper.CleanSearchKey(stt);
                        if (cleanStt.Contains("ngayxuat") || cleanStt.Contains("nguoilap") || cleanStt.Contains("kyten") || cleanStt.Contains("thoigian"))
                            continue;
                    }

                    var colVals = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var (colIdx, fld, _) in valColMappings)
                    {
                        if (colIdx <= lastColNum)
                        {
                            var cell = worksheet.Cell(r, colIdx);
                            string rawVal;

                            if (cell.DataType == XLDataType.Number)
                            {
                                rawVal = cell.GetDouble().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
                            }
                            else
                            {
                                rawVal = cell.GetString().Trim();
                            }

                            if (!string.IsNullOrWhiteSpace(rawVal) && rawVal != "-")
                            {
                                var formatted = VietnameseNumberHelper.FormatVietnameseNumber(rawVal);
                                if (!string.IsNullOrWhiteSpace(formatted))
                                {
                                    colVals[fld] = formatted;
                                }
                            }
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(code) || !string.IsNullOrWhiteSpace(name) || colVals.Count > 0 || !string.IsNullOrWhiteSpace(parentCode))
                    {
                        rows.Add((stt, code, name, unit, parentCode, colVals));
                    }
                }

                return (rows, string.Empty);
            });

            if (!string.IsNullOrEmpty(error))
                return (false, error, 0);

            if (parsedExcelRows.Count == 0)
                return (false, "Không tìm thấy dữ liệu nào trong file Excel.", 0);

            int matchedCount = 0;
            var usedExcelIndices = new HashSet<int>();
            var editableIndicators = indicators.Where(i => i.IsEditable).ToList();
            var dynamicFlds = headers.Select(h => h.FldCode).ToList();

            // 1. Tự động xóa sạch giá trị của các chỉ tiêu KHÔNG ĐƯỢC PHÉP GHI (không dùng kết quả ghi trong Excel)
            foreach (var ind in indicators.Where(i => !i.IsEditable))
            {
                ind.ClearValues(dynamicFlds);
            }

            // 2. Xóa sạch giá trị của các chỉ tiêu được ghi trước khi nạp để cập nhật chuẩn xác theo file Excel
            foreach (var ind in editableIndicators)
            {
                ind.ClearValues(dynamicFlds);
            }

            // Pass 1: Khớp theo Mã chỉ tiêu (IndCode) - Ưu tiên số 1, chính xác 100%
            foreach (var ind in editableIndicators)
            {
                if (string.IsNullOrWhiteSpace(ind.IndCode)) continue;
                var cleanCode = VietnameseNumberHelper.CleanCode(ind.IndCode);

                for (int i = 0; i < parsedExcelRows.Count; i++)
                {
                    if (usedExcelIndices.Contains(i)) continue;
                    if (!string.IsNullOrWhiteSpace(parsedExcelRows[i].Code) && VietnameseNumberHelper.CleanCode(parsedExcelRows[i].Code) == cleanCode)
                    {
                        usedExcelIndices.Add(i);
                        ApplyExcelValues(ind, parsedExcelRows[i].Values, headers);
                        matchedCount++;
                        break;
                    }
                }
            }

            // Pass 2: Khớp theo Tên chỉ tiêu + Đơn vị tính
            foreach (var ind in editableIndicators)
            {
                if (ind.IsModified) continue;
                var cleanName = VietnameseNumberHelper.CleanSearchKey(ind.IndName);
                var cleanUnit = VietnameseNumberHelper.CleanSearchKey(ind.IndUnit);

                for (int i = 0; i < parsedExcelRows.Count; i++)
                {
                    if (usedExcelIndices.Contains(i)) continue;
                    if (VietnameseNumberHelper.CleanSearchKey(parsedExcelRows[i].Name) == cleanName &&
                        VietnameseNumberHelper.CleanSearchKey(parsedExcelRows[i].Unit) == cleanUnit)
                    {
                        usedExcelIndices.Add(i);
                        ApplyExcelValues(ind, parsedExcelRows[i].Values, headers);
                        matchedCount++;
                        break;
                    }
                }
            }

            // Pass 3: Khớp theo Tên chỉ tiêu
            foreach (var ind in editableIndicators)
            {
                if (ind.IsModified) continue;
                var cleanName = VietnameseNumberHelper.CleanSearchKey(ind.IndName);

                for (int i = 0; i < parsedExcelRows.Count; i++)
                {
                    if (usedExcelIndices.Contains(i)) continue;
                    if (VietnameseNumberHelper.CleanSearchKey(parsedExcelRows[i].Name) == cleanName)
                    {
                        usedExcelIndices.Add(i);
                        ApplyExcelValues(ind, parsedExcelRows[i].Values, headers);
                        matchedCount++;
                        break;
                    }
                }
            }

            // Pass 4: Khớp theo STT Display
            foreach (var ind in editableIndicators)
            {
                if (ind.IsModified) continue;
                if (string.IsNullOrWhiteSpace(ind.SttDisplay)) continue;
                var cleanStt = VietnameseNumberHelper.CleanCode(ind.SttDisplay);

                for (int i = 0; i < parsedExcelRows.Count; i++)
                {
                    if (usedExcelIndices.Contains(i)) continue;
                    if (!string.IsNullOrWhiteSpace(parsedExcelRows[i].Stt) && VietnameseNumberHelper.CleanCode(parsedExcelRows[i].Stt) == cleanStt)
                    {
                        usedExcelIndices.Add(i);
                        ApplyExcelValues(ind, parsedExcelRows[i].Values, headers);
                        matchedCount++;
                        break;
                    }
                }
            }

            // Pass 5: Tự động thêm các chỉ tiêu con động chưa tồn tại dựa theo Mã chỉ tiêu cha (ParentCode)
            for (int i = 0; i < parsedExcelRows.Count; i++)
            {
                if (usedExcelIndices.Contains(i)) continue;
                var row = parsedExcelRows[i];

                if (string.IsNullOrWhiteSpace(row.Name) && string.IsNullOrWhiteSpace(row.Code) && row.Values.Count == 0)
                    continue;

                if (!string.IsNullOrWhiteSpace(row.ParentCode))
                {
                    var cleanParentCode = VietnameseNumberHelper.CleanCode(row.ParentCode);
                    var cleanParentName = VietnameseNumberHelper.CleanSearchKey(row.ParentCode);

                    // Tìm chỉ tiêu cha trong indicators theo Code, Id hoặc Name
                    var parentInd = indicators.FirstOrDefault(p =>
                        (!string.IsNullOrWhiteSpace(p.IndCode) && VietnameseNumberHelper.CleanCode(p.IndCode) == cleanParentCode) ||
                        (!string.IsNullOrWhiteSpace(p.IndId) && p.IndId == row.ParentCode) ||
                        (VietnameseNumberHelper.CleanSearchKey(p.IndName) == cleanParentName));

                    if (parentInd != null)
                    {
                        // Kiểm tra xem chỉ tiêu con này đã tồn tại dưới cha này chưa (theo tên hoặc mã)
                        var cleanRowCode = VietnameseNumberHelper.CleanCode(row.Code);
                        var cleanRowName = VietnameseNumberHelper.CleanSearchKey(row.Name);

                        var existingSub = indicators.FirstOrDefault(s =>
                            s.IsSubInd && (s.ParentId == parentInd.IndId || s.ParentId == parentInd.IndCode) &&
                            ((!string.IsNullOrWhiteSpace(cleanRowCode) && !string.IsNullOrWhiteSpace(s.IndCode) && VietnameseNumberHelper.CleanCode(s.IndCode) == cleanRowCode) ||
                             (!string.IsNullOrWhiteSpace(cleanRowName) && VietnameseNumberHelper.CleanSearchKey(s.IndName) == cleanRowName)));

                        if (existingSub != null)
                        {
                            ApplyExcelValues(existingSub, row.Values, headers);
                            usedExcelIndices.Add(i);
                            matchedCount++;
                            continue;
                        }

                        // Tạo mới chỉ tiêu con
                        string parentId = parentInd.IndId;
                        string rootId = !string.IsNullOrWhiteSpace(parentInd.RootId)
                            ? parentInd.RootId
                            : (!string.IsNullOrWhiteSpace(parentId) ? parentId : parentInd.IndCode);
                        int level = parentInd.Level + 1;
                        string unit = !string.IsNullOrWhiteSpace(row.Unit)
                            ? row.Unit
                            : (!string.IsNullOrWhiteSpace(parentInd.IndUnit) ? parentInd.IndUnit : string.Empty);

                        var siblings = indicators.Where(s => (s.ParentId == parentId || s.ParentId == parentInd.IndCode) && s.IsSubInd).ToList();
                        int nextIndex = !string.IsNullOrWhiteSpace(row.Stt) && int.TryParse(row.Stt, out var parsedStt)
                            ? parsedStt
                            : siblings.Select(s => int.TryParse(s.SttDisplay, out var idx) ? idx : 0).DefaultIfEmpty(0).Max() + 1;

                        int nextCodeIndex = indicators
                            .Select(s => s.IndCode.Split('_', 2)[0])
                            .Select(code => int.TryParse(code, out var idx) ? idx : 0)
                            .DefaultIfEmpty(0)
                            .Max() + 1;

                        var orgId = !string.IsNullOrWhiteSpace(report.TargetOrgId) ? report.TargetOrgId : session.OrgId;
                        var generatedCode = !string.IsNullOrWhiteSpace(row.Code) && !row.Code.StartsWith("TEMP_")
                            ? row.Code
                            : $"{nextCodeIndex}_{report.ObjId}_{orgId}{DateTimeOffset.Now.ToUnixTimeMilliseconds() + i}";

                        var newSub = new IndicatorItem
                        {
                            Stt = indicators.Count + 1,
                            SttDisplay = !string.IsNullOrWhiteSpace(row.Stt) ? row.Stt : nextIndex.ToString(),
                            IndId = "-1",
                            IndCode = generatedCode,
                            IndName = row.Name,
                            IndUnit = unit,
                            IndType = "1",
                            GroupId = "1",
                            ParentId = parentId,
                            RootId = rootId,
                            OrgId = orgId,
                            Level = level,
                            AllowAddRow = false,
                            IsSubInd = true,
                            IsNewSubIndicator = true,
                            IsModified = true
                        };

                        ApplyExcelValues(newSub, row.Values, headers);

                        // Tìm vị trí chèn (sau dòng con cuối cùng của cha, hoặc ngay sau cha)
                        int lastChildIdx = -1;
                        for (int k = indicators.Count - 1; k >= 0; k--)
                        {
                            if (indicators[k] == parentInd || (indicators[k].ParentId == parentId && indicators[k].IsSubInd))
                            {
                                lastChildIdx = k;
                                break;
                            }
                        }

                        int insertPos = lastChildIdx >= 0 ? lastChildIdx + 1 : indicators.Count;
                        indicators.Insert(insertPos, newSub);

                        usedExcelIndices.Add(i);
                        matchedCount++;
                    }
                }
            }

            // Pass 6: Khớp tuần tự nếu chưa có chỉ tiêu nào khớp và số dòng khớp
            if (matchedCount == 0 && parsedExcelRows.Count >= editableIndicators.Count)
            {
                for (int i = 0; i < editableIndicators.Count; i++)
                {
                    ApplyExcelValues(editableIndicators[i], parsedExcelRows[i].Values, headers);
                    matchedCount++;
                }
            }


            if (matchedCount > 0)
            {
                return (true, $"Đã nhập thành công {matchedCount} chỉ tiêu từ file Excel!", matchedCount);
            }
            else
            {
                return (false, "Không tìm thấy chỉ tiêu nào khớp giữa file Excel và biểu mẫu báo cáo.", 0);
            }
        }
        catch (Exception ex)
        {
            return (false, $"Lỗi nhập dữ liệu từ Excel: {ex.Message}", 0);
        }
    }

    private static void ApplyExcelValues(IndicatorItem ind, Dictionary<string, string> values, IReadOnlyList<ColumnHeaderInfo> headers)
    {
        if (!ind.IsEditable) return;

        foreach (var (fld, val) in values)
        {
            if (!string.IsNullOrWhiteSpace(fld))
            {
                ind.SetColumnValue(fld, val);
            }
        }

        if (headers.Count <= 1 && values.Count > 0)
        {
            var firstVal = values.Values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? "";
            var targetFld = headers.FirstOrDefault()?.FldCode ?? "FN01";
            ind.SetColumnValue(targetFld, firstVal);
            ind.Value = firstVal;
        }
        else if (headers.Count == 0 && values.Count > 0)
        {
            ind.Value = values.Values.First();
        }

        ind.IsModified = true;
    }

}
