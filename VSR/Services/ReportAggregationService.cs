using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using VSR.Helpers;
using VSR.Models;

namespace VSR.Services;

public sealed class ReportAggregationService
{
    private readonly IndicatorReadService _indicatorReadService = new();
    private readonly IndicatorWriteService _indicatorWriteService = new();
    private readonly ReportOrganizationService _reportOrganizationService = new();

    /// <summary>
    /// Tổng hợp số liệu báo cáo trực tiếp từ hệ thống IOC qua FNC006_S200 + FNC003_P03 + FNC003_P105.
    /// - onlyApproved = true: Chỉ lấy các đơn vị có trạng thái ĐÃ DUYỆT (StatusCode == 4 / Báo cáo đã được duyệt)
    /// - onlyApproved = false: Lấy tất cả đơn vị ngoại trừ trạng thái 'Đã giao' (StatusCode != 1)
    /// - Không sử dụng cơ chế có sẵn của Frontend (getReport) vì làm null thành 0.
    /// - Giữ nguyên null (rỗng) nếu không có đơn vị nào nhập số liệu cho chỉ tiêu đó.
    /// - Tính đúng các hàm tổng hợp (Sum, Avg, Max, Min) theo IND_TYPE và các công thức FORMULA.
    /// - Sau khi tổng hợp, tự động tính tổng phân cấp cha con và lưu vào IOC (FNC003_P220).
    /// </summary>
    public async Task<(bool Success, string Message, List<IndicatorItem> Indicators, List<ColumnHeaderInfo> Headers, string TopIndId)> AggregateReportAsync(
        AuthSession session,
        ReportItem report,
        List<IndicatorItem>? existingIndicators = null,
        List<ColumnHeaderInfo>? existingHeaders = null,
        string? existingTopIndId = null,
        bool onlyApproved = false)
    {
        if (!session.IsAuthenticated)
            return (false, "Chưa xác thực phiên đăng nhập", existingIndicators ?? new(), existingHeaders ?? new(), existingTopIndId ?? "");

        try
        {
            var indicators = existingIndicators;
            var headers = existingHeaders;
            var topIndId = existingTopIndId;
            string attrId = "";
            string submitType = "";

            if (indicators == null || indicators.Count == 0 || headers == null || headers.Count == 0 || string.IsNullOrWhiteSpace(topIndId))
            {
                var (loadedInds, loadedHeaders, loadedAttr, loadedTop, loadedSubmit, _, _, _, _, _, _, _, err) = await _indicatorReadService.GetReportIndicatorsAsync(session, report);
                if (!string.IsNullOrWhiteSpace(err) && loadedInds.Count == 0)
                {
                    return (false, $"Lỗi tải chỉ tiêu báo cáo: {err}", loadedInds, loadedHeaders, loadedTop);
                }
                indicators = loadedInds;
                headers = loadedHeaders;
                attrId = loadedAttr;
                topIndId = loadedTop;
                submitType = loadedSubmit;
            }

            // 1. Lấy thông tin cấu trúc biểu mẫu (FNC003_P03) nếu chưa có attrId hoặc topIndId hoặc submitType
            if (string.IsNullOrWhiteSpace(attrId) || string.IsNullOrWhiteSpace(topIndId) || string.IsNullOrWhiteSpace(submitType))
            {
                var p03Payload = new RestServicePayload
                {
                    Func = "ajaxCALL_SP_O",
                    Params = new List<object?> { "FNC003_P03", report.ObjId, 0 },
                    Fcode = "FNC003",
                    Uuid = session.Uuid
                };
                var p03Rows = await IocResponse.ExecuteRestServiceQueryAsync(session, p03Payload);
                if (p03Rows.Count > 0)
                {
                    var r0 = p03Rows[0];
                    if (string.IsNullOrWhiteSpace(attrId)) attrId = IocResponse.GetString(r0, "ATTR_ID");
                    if (string.IsNullOrWhiteSpace(topIndId)) topIndId = IocResponse.GetString(r0, "IND_ID");
                    if (string.IsNullOrWhiteSpace(submitType)) submitType = IocResponse.GetString(r0, "SUBMIT_TYPE", "2");
                }
            }

            if (string.IsNullOrWhiteSpace(submitType))
            {
                submitType = ReportMetadata.ResolveSubmitType(report.PeriodTypeName, report.TimeName);
            }
            var preTimeId = ReportMetadata.CalculatePreTimeId(report.TimeId, submitType);

            // 2. Lấy danh sách đơn vị được giao và trạng thái của từng đơn vị (FNC006_S200)
            var assignedUnits = await _reportOrganizationService.GetAssignedUnitsStatusAsync(session, report);

            // Tập hợp ID của đơn vị chủ trì / tổng hợp cần loại trừ khỏi danh sách nộp số liệu
            var masterOrgIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                IocResponse.NormalizeIdString(session.OrgId),
                IocResponse.NormalizeIdString(report.TargetOrgId),
                "3105323" // UBND Tỉnh Hà Tĩnh
            };

            // 3. Lọc đơn vị theo chế độ:
            // - Loại trừ chính đơn vị tổng hợp / đơn vị giao (master org)
            // - onlyApproved: chỉ lấy StatusCode == 4 (Đã duyệt)
            // - all: lấy tất cả ngoại trừ StatusCode == 1 (Đã giao)
            var targetUnits = assignedUnits
                .Where(u => !masterOrgIds.Contains(IocResponse.NormalizeIdString(u.OrgId)) &&
                            !masterOrgIds.Contains(IocResponse.NormalizeIdString(u.OrgCode)))
                .Where(u => onlyApproved ? u.IsApproved : u.IsEligible)
                .ToList();

            var skippedUnits = assignedUnits.Where(u => !targetUnits.Contains(u)).ToList();

            if (targetUnits.Count == 0)
            {
                var reason = onlyApproved
                    ? "Không có đơn vị nào có báo cáo ở trạng thái 'Đã duyệt' để tổng hợp."
                    : "Không có đơn vị nào có số liệu mới (tất cả đơn vị đều ở trạng thái 'Đã giao').";
                return (false, reason, indicators, headers, topIndId);
            }

            // 4. Lấy danh sách công thức FNC003_S202
            var formulaMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var s202Payload = new RestServicePayload
                {
                    Func = "ajaxExecuteQueryO",
                    Params = new List<object?> { "", "FNC003_S202", null },
                    Fcode = "FNC003",
                    Uuid = session.Uuid,
                    Options = new List<QueryOption>
                    {
                        new() { Name = "[0]", Value = report.ObjId },
                        new() { Name = "[1]", Value = session.TenantId }
                    }
                };
                var s202Rows = await IocResponse.ExecuteRestServiceQueryAsync(session, s202Payload);
                foreach (var s202 in s202Rows)
                {
                    var fIndId = IocResponse.NormalizeIdString(IocResponse.GetString(s202, "IND_ID"));
                    var fIndCode = IocResponse.GetString(s202, "IND_CODE");
                    var formula = IocResponse.GetString(s202, "FORMULA");
                    if (!string.IsNullOrWhiteSpace(formula))
                    {
                        if (!string.IsNullOrWhiteSpace(fIndId)) formulaMap[fIndId] = formula;
                        if (!string.IsNullOrWhiteSpace(fIndCode)) formulaMap[fIndCode] = formula;
                    }
                }
            }
            catch { }

            // 5. Lần lượt gọi FNC003_P105 cho từng đơn vị hợp lệ để lấy dữ liệu thực tế
            // Map: indKey (IndCode / IndId / CleanName) -> Dictionary<colFldCode, List<string>>
            var collectedValuesByInd = new Dictionary<string, Dictionary<string, List<string>>>(StringComparer.OrdinalIgnoreCase);

            var successfulUnits = new List<string>();
            var failedUnits = new List<string>();

            foreach (var unit in targetUnits)
            {
                var unitOrgId = !string.IsNullOrWhiteSpace(unit.OrgId) ? unit.OrgId : unit.OrgCode;
                var paramStr = $"{session.TenantId}${report.ObjId}${attrId}${topIndId}${unitOrgId}${report.TimeId}${submitType}${preTimeId}";

                var p105Payload = new RestServicePayload
                {
                    Func = "ajaxCALL_SP_O",
                    Params = new List<object?> { "FNC003_P105", paramStr, 0 },
                    Fcode = "FNC003",
                    Uuid = session.Uuid
                };

                try
                {
                    var p105Rows = await IocResponse.ExecuteRestServiceQueryAsync(session, p105Payload);
                    if (p105Rows.Count == 0)
                    {
                        continue;
                    }

                    int unitDataCount = 0;
                    foreach (var row in p105Rows)
                    {
                        var uIndId = IocResponse.NormalizeIdString(IocResponse.GetString(row, "IND_ID"));
                        var uIndCode = IocResponse.GetString(row, "IND_CODE")?.Trim();

                        var keysToRegister = new List<string>();
                        if (!string.IsNullOrWhiteSpace(uIndId)) keysToRegister.Add(uIndId);
                        if (!string.IsNullOrWhiteSpace(uIndCode)) keysToRegister.Add(uIndCode);

                        foreach (var col in headers)
                        {
                            var colKey = col.FldCode;
                            string colVal = "";

                            var candidates = new List<string>();
                            if (!string.IsNullOrWhiteSpace(col.Field)) candidates.Add(col.Field);
                            if (!string.IsNullOrWhiteSpace(col.AttrId)) candidates.Add($"C{col.AttrId}");
                            if (!string.IsNullOrWhiteSpace(col.FldCode)) candidates.Add(col.FldCode);
                            if (!string.IsNullOrWhiteSpace(col.AttrCode)) candidates.Add(col.AttrCode);

                            foreach (var cand in candidates)
                            {
                                var candVal = ReportValueCodec.Read(row, cand, col);
                                if (ReportValueCodec.HasValue(col, candVal))
                                {
                                    colVal = candVal;
                                    break;
                                }
                            }

                            if (string.IsNullOrEmpty(colVal) && row.TryGetProperty("ATTR_INFO", out var attrInfoProp) && attrInfoProp.ValueKind == JsonValueKind.Array)
                            {
                                foreach (var item in attrInfoProp.EnumerateArray())
                                {
                                    var fld = IocResponse.GetString(item, "FIELD");
                                    var aid = IocResponse.GetString(item, "ATTR_ID");
                                    if ((!string.IsNullOrWhiteSpace(col.Field) && fld.Equals(col.Field, StringComparison.OrdinalIgnoreCase)) ||
                                        (!string.IsNullOrWhiteSpace(col.AttrId) && aid.Equals(col.AttrId, StringComparison.OrdinalIgnoreCase)))
                                    {
                                        colVal = IocResponse.GetFirstNonEmpty(item, "VAL", "VAL_0", "VALUE", "");
                                        break;
                                    }
                                }
                            }

                            if (!string.IsNullOrWhiteSpace(colVal) && colVal != "null" && colVal != "-")
                            {
                                unitDataCount++;
                                foreach (var k in keysToRegister)
                                {
                                    if (!collectedValuesByInd.TryGetValue(k, out var colDict))
                                    {
                                        colDict = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                                        collectedValuesByInd[k] = colDict;
                                    }
                                    if (!colDict.TryGetValue(colKey, out var vList))
                                    {
                                        vList = new List<string>();
                                        colDict[colKey] = vList;
                                    }
                                    vList.Add(colVal);
                                }
                            }
                        }
                    }

                    if (unitDataCount > 0)
                    {
                        successfulUnits.Add(unit.UnitName);
                    }
                }
                catch (Exception ex)
                {
                    failedUnits.Add($"{unit.UnitName}: {ex.Message}");
                }
            }

            // 6. Ghi số liệu tổng hợp vào danh sách chỉ tiêu Master
            int totalUpdatedIndicators = 0;
            foreach (var ind in indicators)
            {
                if (ind.IsHeader)
                {
                    foreach (var h in headers)
                        ind.SetColumnValue(h.FldCode, "");
                    continue;
                }

                // Cập nhật công thức nếu có
                if (string.IsNullOrWhiteSpace(ind.Formula))
                {
                    if (!string.IsNullOrWhiteSpace(ind.IndId) && formulaMap.TryGetValue(ind.IndId, out var f1)) ind.Formula = f1;
                    else if (!string.IsNullOrWhiteSpace(ind.IndCode) && formulaMap.TryGetValue(ind.IndCode, out var f2)) ind.Formula = f2;
                }

                foreach (var h in headers)
                {
                    var colKey = h.FldCode;
                    if (ind.IsCellReadOnly(colKey)) continue;

                    // Tìm các giá trị đã thu thập được từ các đơn vị: Khớp chính xác tuyệt đối theo IND_ID hoặc IND_CODE (tránh trùng tên chỉ tiêu giữa các phòng ban)
                    List<string>? rawList = null;
                    if (!string.IsNullOrWhiteSpace(ind.IndId) && collectedValuesByInd.TryGetValue(IocResponse.NormalizeIdString(ind.IndId), out var d1) && d1.TryGetValue(colKey, out var l1))
                    {
                        rawList = l1;
                    }
                    else if (!string.IsNullOrWhiteSpace(ind.IndCode) && collectedValuesByInd.TryGetValue(ind.IndCode.Trim(), out var d2) && d2.TryGetValue(colKey, out var l2))
                    {
                        rawList = l2;
                    }

                    // QUY TẮC QUAN TRỌNG: Nếu không có đơn vị nào nhập -> để trống ("" / null), TUYỆT ĐỐI KHÔNG GÁN 0!
                    if (rawList == null || rawList.Count == 0)
                    {
                        ind.SetColumnValue(colKey, "");
                        continue;
                    }

                    if (rawList.Count == 1)
                    {
                        var formatted = ReportValueCodec.ForDisplay(h, rawList[0]);
                        ind.SetColumnValue(colKey, formatted);
                        ind.IsModified = true;
                        totalUpdatedIndicators++;
                    }
                    else
                    {
                        // Nhiều đơn vị cùng nhập cho 1 chỉ tiêu -> tính toán theo IND_TYPE
                        var numList = new List<double>();
                        foreach (var raw in rawList)
                        {
                            // Giá trị tổng hợp được lấy trực tiếp từ IOC, dùng dấu chấm thập phân.
                            var clean = raw.Trim();
                            if (double.TryParse(clean, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var d))
                            {
                                numList.Add(d);
                            }
                        }

                        if (numList.Count == 0)
                        {
                            ind.SetColumnValue(colKey, "");
                        }
                        else
                        {
                            double result = ind.IndType switch
                            {
                                "4" => numList.Average(), // Trung bình cộng
                                "5" => numList.Max(),     // Lớn nhất
                                "6" => numList.Min(),     // Nhỏ nhất
                                _ => numList.Sum()      // Tổng
                            };
                            var formatted = VietnameseNumberHelper.FormatVietnameseDouble(result);
                            ind.SetColumnValue(colKey, formatted);
                            ind.IsModified = true;
                            totalUpdatedIndicators++;
                        }
                    }
                }
            }

            // 7. Tự động tính toán công thức (FORMULA) và phân cấp cây cha - con
            IndicatorFormulaEngine.RecalculateParentSums(indicators, headers);

            // 8. Lưu số liệu tổng hợp vào cơ sở dữ liệu server qua FNC003_P220 (bỏ qua conflict check vì đây là số liệu mới tổng hợp từ các đơn vị)
            var (saveSuccess, saveMsg) = await _indicatorWriteService.SaveReportDataAsync(session, report, indicators, headers, topIndId, bypassConflictCheck: true);
            if (!saveSuccess)
            {
                return (false, $"Đã tổng hợp số liệu ({totalUpdatedIndicators} chỉ tiêu) nhưng lỗi lưu lên IOC: {saveMsg}", indicators, headers, topIndId);
            }

            var modeText = onlyApproved ? "báo cáo đã duyệt" : "tất cả báo cáo hợp lệ";
            var skipInfo = skippedUnits.Count > 0 ? $", bỏ qua {skippedUnits.Count} đơn vị không thuộc phạm vi" : "";
            var unitSummary = successfulUnits.Count > 0 ? $" từ {successfulUnits.Count} đơn vị ({string.Join(", ", successfulUnits.Take(3))}{(successfulUnits.Count > 3 ? "..." : "")})" : "";

            return (true, $"Đã tổng hợp {modeText} thành công ({totalUpdatedIndicators} chỉ tiêu{unitSummary}{skipInfo}) và lưu vào Báo cáo tổng hợp!", indicators, headers, topIndId);
        }
        catch (Exception ex)
        {
            return (false, IocResponse.FormatExceptionError(ex, "Lỗi tổng hợp báo cáo"), existingIndicators ?? new(), existingHeaders ?? new(), existingTopIndId ?? "");
        }
    }

    /// <summary>
    /// Tổng hợp hàng loạt nhiều báo cáo song song với số luồng tùy chỉnh
    /// </summary>
    public async Task<(int SuccessCount, int FailCount, List<string> ErrorMessages)> BatchAggregateReportsAsync(
        AuthSession session,
        List<ReportItem> reports,
        int maxDegreeOfParallelism,
        IProgress<(int Current, int Total, string ReportName, bool Success, string Message)>? progress = null,
        bool onlyApproved = false,
        ICollection<ReportItem>? successfulReports = null)
    {
        if (!session.IsAuthenticated || reports.Count == 0)
            return (0, 0, new List<string>());

        var semaphore = new SemaphoreSlim(Math.Max(1, Math.Min(20, maxDegreeOfParallelism)));
        int total = reports.Count;
        int current = 0;
        int successCount = 0;
        int failCount = 0;
        var errorMessages = new List<string>();

        var tasks = reports.Select(async report =>
        {
            await semaphore.WaitAsync();
            try
            {
                var (success, msg, _, _, _) = await AggregateReportAsync(session, report, onlyApproved: onlyApproved);
                int done = Interlocked.Increment(ref current);
                if (success)
                {
                    Interlocked.Increment(ref successCount);
                    if (successfulReports != null) lock (successfulReports) successfulReports.Add(report);
                }
                else
                {
                    Interlocked.Increment(ref failCount);
                    lock (errorMessages)
                    {
                        errorMessages.Add($"{report.ObjName} ({report.TimeName}): {msg}");
                    }
                }
                progress?.Report((done, total, report.ObjName, success, msg));
            }
            catch (Exception ex)
            {
                int done = Interlocked.Increment(ref current);
                Interlocked.Increment(ref failCount);
                var formattedErr = IocResponse.FormatExceptionError(ex);
                lock (errorMessages)
                {
                    errorMessages.Add($"{report.ObjName}: {formattedErr}");
                }
                progress?.Report((done, total, report.ObjName, false, formattedErr));
            }
            finally
            {
                semaphore.Release();
            }
        });

        await Task.WhenAll(tasks);
        return (successCount, failCount, errorMessages);
    }
}
