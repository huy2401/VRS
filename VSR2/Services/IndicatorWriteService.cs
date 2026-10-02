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

public sealed class IndicatorWriteService
{

    /// <summary>
    /// Fetch nhẹ dữ liệu chỉ tiêu mới nhất từ server (FNC003_P105) để phục vụ merge trước khi lưu.
    /// Trả về Dictionary[indId → [fldCode → value]] — chỉ các ô có giá trị không rỗng.
    /// Nếu gọi thất bại thì trả về Dictionary rỗng (không chặn luồng lưu).
    /// </summary>
    private async Task<Dictionary<string, Dictionary<string, string>>> FetchLatestIndicatorValuesAsync(
        AuthSession session, ReportItem report, List<ColumnHeaderInfo> headers,
        string attrId, string topIndId)
    {
        var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var objId = report.ObjId;
            var targetOrgId = !string.IsNullOrWhiteSpace(report.TargetOrgId) && report.TargetOrgId != "-1" && report.TargetOrgId != "0"
                ? report.TargetOrgId
                : session.OrgId;
            var tenantId = session.TenantId;
            var periodId = report.TimeId;

            // Tính submitType và preTimeId từ thông tin báo cáo (không gọi lại FNC003_P03)
            var submitType = ReportMetadata.ResolveSubmitType(report.PeriodTypeName, report.TimeName);
            var preTimeId = ReportMetadata.CalculatePreTimeId(periodId, submitType);

            var paramStr = $"{tenantId}${objId}${attrId}${topIndId}${targetOrgId}${periodId}${submitType}${preTimeId}";
            var p105Payload = new RestServicePayload
            {
                Func = IocOperations.CallSpQuery,
                Params = new List<object?> { IocProcedures.GetIndicators, paramStr, 0 },
                Fcode = IocFunctionCodes.Fnc003,
                Uuid = session.Uuid
            };

            var p105Rows = await IocResponse.ExecuteRestServiceQueryAsync(session, p105Payload);

            foreach (var row in p105Rows)
            {
                var indId = IocResponse.NormalizeIdString(IocResponse.GetString(row, IocFields.IndId));
                if (string.IsNullOrWhiteSpace(indId)) continue;

                var colValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                foreach (var col in headers)
                {
                    string colVal = string.Empty;

                    // A. Tìm giá trị trong thuộc tính trực tiếp của row
                    var candidates = new List<string>();
                    if (!string.IsNullOrWhiteSpace(col.Field)) candidates.Add(col.Field);
                    if (!string.IsNullOrWhiteSpace(col.AttrId)) candidates.Add($"C{col.AttrId}");
                    if (!string.IsNullOrWhiteSpace(col.FldCode)) candidates.Add(col.FldCode);
                    if (!string.IsNullOrWhiteSpace(col.AttrCode)) candidates.Add(col.AttrCode);

                    foreach (var cand in candidates)
                    {
                        var v = ReportValueCodec.Read(row, cand, col);
                        if (ReportValueCodec.HasValue(col, v))
                        {
                            colVal = v;
                            break;
                        }
                    }

                    // B. Tìm trong ATTR_INFO array
                    if (string.IsNullOrEmpty(colVal) &&
                        row.TryGetProperty("ATTR_INFO", out var attrInfoProp) &&
                        attrInfoProp.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var a in attrInfoProp.EnumerateArray())
                        {
                            var ac = IocResponse.GetString(a, "ATTR_CODE");
                            var fc = IocResponse.GetString(a, "FLD_CODE");
                            var av = ReportValueCodec.Read(a, "ATTR_VAL", col);
                            if ((!string.IsNullOrWhiteSpace(fc) && fc.Equals(col.FldCode, StringComparison.OrdinalIgnoreCase)) ||
                                (!string.IsNullOrWhiteSpace(ac) && ac.Equals(col.AttrCode, StringComparison.OrdinalIgnoreCase)))
                            {
                                if (ReportValueCodec.HasValue(col, av))
                                {
                                    colVal = av;
                                    break;
                                }
                            }
                        }
                    }

                    // C. Fallback nếu chỉ có 1 cột
                    if (string.IsNullOrEmpty(colVal) && headers.Count == 1)
                    {
                        var fallback = ReportValueCodec.ReadFirst(row, col, "VAL_0", "VAL", "VALUE", "ATTR_VAL", "RESULT", "DATA_VAL");
                        if (ReportValueCodec.HasValue(col, fallback))
                            colVal = fallback;
                    }

                    if (ReportValueCodec.HasValue(col, colVal))
                    {
                        // Chuẩn hóa về định dạng hiển thị Việt Nam để nhất quán với
                        // _originalColumnValues (cũng được lưu ở định dạng này).
                        // Đảm bảo so sánh conflict không bị sai do khác format (vd: "1234" vs "1.234").
                        colVal = ReportValueCodec.ForDisplay(col, colVal);
                    }
                    else
                    {
                        colVal = string.Empty;
                    }

                    colValues[col.FldCode] = colVal;
                }

                result[indId] = colValues;
            }
        }
        catch
        {
            // Stop saving if the merge baseline cannot be read; an empty fallback
            // would allow stale local values to overwrite another user's edits.
            throw;
        }
        return result;
    }

    /// <summary>
    /// Lưu số liệu báo cáo lên hệ thống IOC (FNC003_P220) cho tất cả các cột động.
    /// Tự động fetch dữ liệu mới nhất từ server trước khi lưu để merge an toàn khi nhiều người
    /// cùng điền đồng thời (Fetch-before-Save Merge):
    ///   - Ô người dùng đã chỉnh sửa (IsModified = true) → ưu tiên giá trị cục bộ
    ///   - Ô chưa chạm vào (IsModified = false)          → lấy giá trị mới nhất từ server (kể cả khi đã bị xóa)
    /// </summary>
    public async Task<(bool Success, string Message)> SaveReportDataAsync(AuthSession session, ReportItem report, List<IndicatorItem> indicators, List<ColumnHeaderInfo> headers, string topIndId, string attrId = "", List<IndicatorItem>? deletedIndicators = null, bool bypassConflictCheck = false)
    {
        if (!session.IsAuthenticated)
            return (false, "Hết phiên đăng nhập, hãy đăng nhập lại.");

        try
        {
            // ── Fetch-before-Save Merge ──────────────────────────────────────────────────
            // Bước 1: Lấy dữ liệu mới nhất từ server (tránh ghi đè dữ liệu người khác vừa lưu)
            var serverValues = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            if (!bypassConflictCheck && !string.IsNullOrWhiteSpace(attrId) && !string.IsNullOrWhiteSpace(topIndId))
            {
                serverValues = await FetchLatestIndicatorValuesAsync(session, report, headers, attrId, topIndId);
            }
            // ────────────────────────────────────────────────────────────────────────────

            // Refresh untouched cells even if another cell blocks this save.
            var conflicts = bypassConflictCheck ? new List<string>()
                : IndicatorSaveMerge.Apply(indicators, headers, serverValues);
            if (conflicts.Count > 0)
            {
                return (false, $"Có {conflicts.Count} ô xung đột với dữ liệu mới trên máy chủ. Chọn dữ liệu cần giữ tại các ô viền đỏ trước khi lưu.");
            }

            var objSave = new List<object>();

            foreach (var ind in indicators)
            {
                if (ind.IsHeader && !ind.IsSubInd)
                {
                    objSave.Add(new
                    {
                        IND_ID = ind.IndId,
                        IND_CODE = ind.IndCode,
                        IND_TYPE = "2",
                        FIELD_ID = ind.FieldId,
                        ATTR_INFO = Array.Empty<object>()
                    });
                }
                else
                {
                    var attrInfoList = new List<object>();

                    // Lấy giá trị server cho chỉ tiêu này (nếu có)
                    serverValues.TryGetValue(ind.IndId, out var serverColValues);

                    foreach (var col in headers)
                    {
                        string finalVal;

                        var localVal = ind.GetColumnValue(col.FldCode);
                        var isCellModified = ind.IsCellModified(col.FldCode);

                        // ── Merge logic ──────────────────────────────────────────────────
                        // IsModified = true  → người dùng đã chỉnh sửa → giữ giá trị cục bộ
                        // IsModified = false → chưa chỉnh sửa → lấy giá trị mới nhất từ server (kể cả trường hợp ô bị người khác xóa thành rỗng)
                        if (isCellModified)
                        {
                            finalVal = localVal; // Local wins, including an explicit empty deletion
                        }
                        else if (serverColValues != null && serverColValues.TryGetValue(col.FldCode, out var serverVal))
                        {
                            // Server wins (fresher data from another user hoặc ô đã bị người khác xóa).
                            // FetchLatestIndicatorValuesAsync đã chuẩn hóa về display format hoặc rỗng nếu bị xóa.
                            finalVal = serverVal ?? string.Empty;
                        }
                        else
                        {
                            finalVal = localVal;  // Fallback to local khi không lấy được dữ liệu server
                        }
                        // ────────────────────────────────────────────────────────────────

                        // Empty values are sent only for an edited cell: this is the explicit
                        // deletion command.  Untouched empty cells remain omitted.
                        if (ReportValueCodec.HasValue(col, finalVal) || isCellModified)
                        {
                            // Only numeric columns use IOC decimal notation. Text is preserved verbatim.
                            var cleanVal = ReportValueCodec.ForSave(col, finalVal);
                            attrInfoList.Add(new
                            {
                                ATTR_CODE = col.AttrCode,
                                FLD_CODE = col.FldCode,
                                ATTR_VAL = cleanVal
                            });
                        }
                    }

                    if (ind.IsSubInd)
                    {
                        objSave.Add(new
                        {
                            // Web IOC gửi -1 cho dòng mới; IOC sẽ cấp IND_ID thật khi lưu.
                            IND_ID = ind.IsNewSubIndicator ? "-1" : ind.IndId,
                            IND_CODE = ind.IndCode,
                            IND_NAME = ind.IndName,
                            IND_UNIT = ind.IndUnit,
                            IND_INDEX = ind.SttDisplay,
                            IND_TYPE = "1",
                            PARENT_ID = ind.ParentId,
                            ORG_ID = ind.OrgId,
                            FIELD_ID = ind.FieldId,
                            ATTR_INFO = attrInfoList
                        });
                    }
                    else
                    {
                        objSave.Add(new
                        {
                            IND_ID = ind.IndId,
                            IND_CODE = ind.IndCode,
                            IND_TYPE = ind.IndType,
                            FIELD_ID = ind.FieldId,
                            ATTR_INFO = attrInfoList
                        });
                    }
                }
            }

            // ── Xử lý xóa các chỉ tiêu con đã bị người dùng xóa bằng FNC003_P09 ───────────
            if (deletedIndicators != null && deletedIndicators.Count > 0)
            {
                foreach (var delInd in deletedIndicators)
                {
                    if (!string.IsNullOrWhiteSpace(delInd.IndId) && delInd.IndId != "-1")
                    {
                        var (delOk, delMsg) = await DeleteIndicatorAsync(session, report, delInd.IndId);
                        if (!delOk && delMsg.Contains("phiên đăng nhập", StringComparison.OrdinalIgnoreCase))
                        {
                            return (false, delMsg);
                        }
                    }
                }
            }

            var targetOrgId = !string.IsNullOrWhiteSpace(report.TargetOrgId) && report.TargetOrgId != "-1" && report.TargetOrgId != "0"
                ? report.TargetOrgId
                : session.OrgId;
            var jsonSaveStr = JsonSerializer.Serialize(objSave);
            var paramStrSave = $"{session.TenantId}${targetOrgId}${report.TimeId}${report.ObjId}${jsonSaveStr}$1${topIndId}";

            var savePayload = new RestServicePayload
            {
                Func = IocOperations.CallSpSave,
                Params = new List<object?> { IocProcedures.SaveReport, paramStrSave },
                Fcode = IocFunctionCodes.Fnc003,
                Uuid = session.Uuid
            };

            using var client = IocHttp.CreateClient(TimeSpan.FromSeconds(25));

            client.DefaultRequestHeaders.Add("Cookie", session.CookieString);
            client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");

            var jsonBody = JsonSerializer.Serialize(savePayload);
            using var content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

            using var response = await client.PostAsync(session.ApiUrl, content);
            var respText = await response.Content.ReadAsStringAsync();
            if (IocResponse.IsSessionExpiredResponse(response, respText))
                return (false, IocResponse.SessionExpiredMessage);

            if (!response.IsSuccessStatusCode)
            {
                if ((int)response.StatusCode == 500 || response.StatusCode == System.Net.HttpStatusCode.InternalServerError)
                    return (false, IocResponse.SessionExpiredMessage);

                return (false, $"Lỗi server HTTP {response.StatusCode}");
            }

            return IocSaveResponse.Parse(respText);
        }
        catch (Exception ex)
        {
            return (false, IocResponse.FormatExceptionError(ex, "Lỗi kết nối khi lưu"));
        }
    }

    /// <summary>
    /// Xóa một chỉ tiêu con khỏi hệ thống IOC thông qua SP FNC003_P09 (ajaxCALL_SP_S).
    /// Tham số định dạng: {TenantId}${OrgId}${ObjId}${TimeId}${IndId}
    /// </summary>
    public async Task<(bool Success, string Message)> DeleteIndicatorAsync(AuthSession session, ReportItem report, string indId)
    {
        if (!session.IsAuthenticated || string.IsNullOrWhiteSpace(indId) || indId == "-1")
            return (false, "Tham số không hợp lệ.");

        try
        {
            var targetOrgId = !string.IsNullOrWhiteSpace(report.TargetOrgId) && report.TargetOrgId != "-1" && report.TargetOrgId != "0"
                ? report.TargetOrgId
                : session.OrgId;

            var paramStr = $"{session.TenantId}${targetOrgId}${report.ObjId}${report.TimeId}${indId}";

            var payload = new RestServicePayload
            {
                Func = IocOperations.CallSpSave,
                Params = new List<object?> { IocProcedures.DeleteIndicator, paramStr },
                Fcode = IocFunctionCodes.Fnc003,
                Uuid = session.Uuid
            };

            using var client = IocHttp.CreateClient(TimeSpan.FromSeconds(20));

            client.DefaultRequestHeaders.Add("Cookie", session.CookieString);
            client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");

            var jsonBody = JsonSerializer.Serialize(payload);
            using var content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

            using var response = await client.PostAsync(session.ApiUrl, content);
            var respText = await response.Content.ReadAsStringAsync();

            if (IocResponse.IsSessionExpiredResponse(response, respText))
                return (false, IocResponse.SessionExpiredMessage);

            if (!response.IsSuccessStatusCode)
            {
                if ((int)response.StatusCode == 500 || response.StatusCode == System.Net.HttpStatusCode.InternalServerError)
                    return (false, IocResponse.SessionExpiredMessage);

                return (false, $"Lỗi server HTTP {response.StatusCode}");
            }

            return (true, "Đã xóa chỉ tiêu thành công.");
        }
        catch (Exception ex)
        {
            return (false, IocResponse.FormatExceptionError(ex, "Lỗi kết nối khi xóa chỉ tiêu"));
        }
    }
}
