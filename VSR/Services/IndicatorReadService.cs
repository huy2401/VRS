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

public sealed class IndicatorReadService
{
    private readonly ReportSchemaService _reportSchemaService = new();

    /// <summary>
    /// Lấy danh sách chỉ tiêu chi tiết của báo cáo kèm dữ liệu đã nhập (FNC003_P03 + FNC003_S315 + FNC003_P105 + FNC003_S202)
    /// </summary>
    public async Task<(List<IndicatorItem> Indicators, List<ColumnHeaderInfo> Headers, string AttrId, string TopIndId, string SubmitType, bool IsUnitVisible, bool IsSttVisible, bool IsCodeVisible, double NameWidth, double SttWidth, double CodeWidth, double UnitWidth, string ErrorMessage)> GetReportIndicatorsAsync(AuthSession session, ReportItem report)
    {
        var indicators = new List<IndicatorItem>();
        var headers = new List<ColumnHeaderInfo>();

        if (!session.IsAuthenticated)
            return (indicators, headers, "", "", "", true, true, false, 400, 65, 180, 110, "Chưa xác thực phiên đăng nhập");

        try
        {
            var objId = report.ObjId;
            var targetOrgId = !string.IsNullOrWhiteSpace(report.TargetOrgId) && report.TargetOrgId != "-1" && report.TargetOrgId != "0"
                ? report.TargetOrgId
                : session.OrgId;
            var tenantId = session.TenantId;
            var periodId = report.TimeId;

            // 1. Call FNC003_P03 to get ATTR_ID and TOP_IND_ID
            var p03Payload = new RestServicePayload
            {
                Func = IocOperations.CallSpQuery,
                Params = new List<object?> { IocProcedures.GetStructure, objId, 0 },
                Fcode = IocFunctionCodes.Fnc003,
                Uuid = session.Uuid
            };

            var p03Rows = await IocResponse.ExecuteRestServiceQueryAsync(session, p03Payload);
            string attrId = "";
            string topIndId = "";
            string submitType = "";
            double? p03SttWidth = null;
            double? p03CodeWidth = null;
            double? p03UnitWidth = null;
            double? p03NameWidth = null;

            if (p03Rows.Count > 0)
            {
                var row0 = p03Rows[0];
                var fetchedAttr = IocResponse.GetString(row0, IocFields.AttrId);
                var fetchedInd = IocResponse.GetString(row0, IocFields.IndId);
                var fetchedSubmit = IocResponse.GetString(row0, IocFields.SubmitType);

                if (!string.IsNullOrWhiteSpace(fetchedAttr) && fetchedAttr != "null")
                    attrId = fetchedAttr;
                if (!string.IsNullOrWhiteSpace(fetchedInd) && fetchedInd != "null")
                    topIndId = fetchedInd;
                if (!string.IsNullOrWhiteSpace(fetchedSubmit) && fetchedSubmit != "null" && fetchedSubmit != "0")
                    submitType = fetchedSubmit;

                var p03Dec = IocResponse.GetFirstNonEmpty(row0, "DECIMAL_PLACES", "DECIMAL_DIGITS", "DECIMAL_DIGIT", "DEC_NUM", "DEC_PLACE", "SCALE", "ROUND", "DECIMAL_CONFIG", "NUM_DECIMAL", "DECIMAL_NUM", "DECIMAL", "NUM_DIGIT", "DEC_DIGIT", "CONFIG_DECIMAL", "DECIMAL_SETTING", "DATA_SCALE", "PRECISION");
                if (int.TryParse(p03Dec, out var pDec) && pDec >= 0)
                {
                    report.DecimalDigits = Math.Clamp(pDec, 0, 10);
                }

                if (double.TryParse(IocResponse.GetString(row0, "INDEX_WIDTH"), out var iw) && iw >= 30) p03SttWidth = iw;
                if (double.TryParse(IocResponse.GetString(row0, "IND_CODE_WIDTH"), out var cw) && cw >= 30) p03CodeWidth = cw;
                if (double.TryParse(IocResponse.GetString(row0, "IND_UNIT_WIDTH"), out var uw) && uw >= 30) p03UnitWidth = uw;
                if (double.TryParse(IocResponse.GetString(row0, "IND_NAME_WIDTH"), out var nw) && nw >= 50) p03NameWidth = nw;
            }

            if (string.IsNullOrWhiteSpace(attrId) || string.IsNullOrWhiteSpace(topIndId))
            {
                return (indicators, headers, attrId, topIndId, submitType, true, true, false, 400, 65, 180, 110, "Không tìm thấy thông tin cấu trúc biểu mẫu (ATTR_ID / TOP_IND_ID) từ hệ thống IOC.");
            }

            // 2. Fetch dynamic column headers for this specific report (FNC003_S13 + S315/S312)
            var (loadedHeaders, isUnitVisible, isSttVisible, isCodeVisible, nameWidth, sttWidth, codeWidth, unitWidth) = await _reportSchemaService.GetReportHeadersAsync(session, objId, attrId, report.DecimalDigits);

            if (p03SttWidth.HasValue) sttWidth = p03SttWidth.Value;
            if (p03CodeWidth.HasValue) codeWidth = p03CodeWidth.Value;
            if (p03UnitWidth.HasValue) unitWidth = p03UnitWidth.Value;
            if (p03NameWidth.HasValue) nameWidth = p03NameWidth.Value;

            headers = loadedHeaders;

            // 2.5. IOC có thể cấu hình một số ô được điền cứng qua FNC072_S02.
            // Ví dụ payload 02/10/2026: LINK_TYPE=2, khóa theo IND_ID + ATTR_CODE.
            var hardLinkedCells = await GetHardLinkedCellsAsync(session, objId, tenantId);

            // 3. Resolve submit_type and pre_time_id
            if (string.IsNullOrWhiteSpace(submitType))
            {
                submitType = ReportMetadata.ResolveSubmitType(report.PeriodTypeName, report.TimeName);
            }
            var preTimeId = ReportMetadata.CalculatePreTimeId(periodId, submitType);

            // 3.5. Fetch formulas from FNC003_S202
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
                        new() { Name = "[0]", Value = objId },
                        new() { Name = "[1]", Value = tenantId }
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

            // 4. Call FNC003_P105
            var paramStr = $"{tenantId}${objId}${attrId}${topIndId}${targetOrgId}${periodId}${submitType}${preTimeId}";
            var p105Payload = new RestServicePayload
            {
                Func = IocOperations.CallSpQuery,
                Params = new List<object?> { IocProcedures.GetIndicators, paramStr, 0 },
                Fcode = IocFunctionCodes.Fnc003,
                Uuid = session.Uuid
            };

            var p105Rows = await IocResponse.ExecuteRestServiceQueryAsync(session, p105Payload);
            if (p105Rows.Count == 0)
            {
                return (indicators, headers, attrId, topIndId, submitType, isUnitVisible, isSttVisible, isCodeVisible, nameWidth, sttWidth, codeWidth, unitWidth, "Không lấy được chỉ tiêu nào từ hệ thống IOC.");
            }

            // Detect all parent IDs present in p105Rows
            var allParentIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in p105Rows)
            {
                var pId = IocResponse.NormalizeIdString(IocResponse.GetString(row, IocFields.ParentId));
                if (!string.IsNullOrWhiteSpace(pId) && pId != "0" && pId != topIndId)
                {
                    allParentIds.Add(pId);
                }
            }

            int stt = 1;
            foreach (var row in p105Rows)
            {
                var indId = IocResponse.NormalizeIdString(IocResponse.GetString(row, IocFields.IndId));
                var indCode = IocResponse.GetString(row, IocFields.IndCode);
                var indName = IocResponse.GetFirstNonEmpty(row, IocFields.IndName, "NAME", "TITLE");
                var indUnit = IocResponse.GetFirstNonEmpty(row, IocFields.IndUnit, "UNIT_NAME", "UNIT");
                var indType = IocResponse.GetString(row, IocFields.IndType, "1");
                var groupId = IocResponse.GetString(row, "GROUP_ID", "1");
                var fieldId = IocResponse.NormalizeIdString(IocResponse.GetString(row, "FIELD_ID"));
                var preVal = IocResponse.GetFirstNonEmpty(row, "PRE_VAL", "VAL_PRE", "");
                var parentId = IocResponse.NormalizeIdString(IocResponse.GetString(row, IocFields.ParentId));
                var rootId = IocResponse.NormalizeIdString(IocResponse.GetString(row, "ROOT_ID"));
                var dataId = IocResponse.NormalizeIdString(IocResponse.GetString(row, "DATA_ID"));
                var orgId = IocResponse.NormalizeIdString(IocResponse.GetString(row, "ORG_ID"));

                var rawAllowAdd = IocResponse.GetString(row, "ALLOW_ADD_ROW");
                bool allowAddRow = rawAllowAdd == "1" || rawAllowAdd.Equals("true", StringComparison.OrdinalIgnoreCase);

                var rawIsSubInd = IocResponse.GetString(row, "IS_SUB_IND");
                bool isSubInd = rawIsSubInd == "1" || rawIsSubInd.Equals("true", StringComparison.OrdinalIgnoreCase);

                var formula = IocResponse.GetString(row, IocFields.Formula);
                if (string.IsNullOrWhiteSpace(formula) && formulaMap.TryGetValue(indId, out var mappedF))
                {
                    formula = mappedF;
                }
                if (string.IsNullOrWhiteSpace(formula) && formulaMap.TryGetValue(indCode, out var mappedF2))
                {
                    formula = mappedF2;
                }

                bool hasChildren = allParentIds.Contains(indId);

                // Resolve STT / Indicator Index (STT Display)
                var sttDisplay = IocResponse.GetFirstNonEmpty(row, IocFields.IndIndex, "RN", "STT", "ORDER_BY", "STT_DISPLAY");
                if (string.IsNullOrWhiteSpace(sttDisplay))
                {
                    sttDisplay = indType == "2" ? "—" : stt.ToString();
                }

                int level = 0;
                if (indCode.Contains('.'))
                {
                    level = indCode.Count(c => c == '.');
                }
                else if (isSubInd)
                {
                    level = 1;
                }

                var indItem = new IndicatorItem
                {
                    Stt = stt++,
                    SttDisplay = sttDisplay,
                    IndId = indId,
                    IndCode = indCode,
                    IndName = indName,
                    IndUnit = indUnit,
                    IndType = indType,
                    GroupId = groupId,
                    FieldId = fieldId,
                    PreVal = preVal,
                    Level = level,
                    ParentId = parentId,
                    RootId = rootId,
                    DataId = dataId,
                    OrgId = orgId,
                    AllowAddRow = allowAddRow,
                    IsSubInd = isSubInd,
                    Formula = formula,
                    HasChildren = hasChildren,
                    RawAttrInfo = row.TryGetProperty("ATTR_INFO", out var ap) ? ap.Clone() : null
                };

                // Chỉ tiêu có FORMULA: bỏ qua dữ liệu từ API, sẽ được tính lại bởi RecalculateFormulas()
                if (!string.IsNullOrWhiteSpace(formula))
                {
                    indicators.Add(indItem);
                    continue;
                }

                // Extract values for each dynamic column header
                foreach (var col in headers)
                {
                    string colVal = "";

                    // A. Search in direct properties on row: Field (e.g. C958089), C{AttrId}, FldCode, AttrCode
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

                    // B. Search in ATTR_INFO array
                    if (string.IsNullOrEmpty(colVal) && row.TryGetProperty("ATTR_INFO", out var attrInfoProp) && attrInfoProp.ValueKind == JsonValueKind.Array)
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

                    // C. Fallback for primary column only if single dynamic column exists
                    if (string.IsNullOrEmpty(colVal) && headers.Count == 1)
                    {
                        var fallback = ReportValueCodec.ReadFirst(row, col, "VAL_0", "VAL", "VALUE", "ATTR_VAL", "RESULT", "DATA_VAL");
                        if (ReportValueCodec.HasValue(col, fallback))
                        {
                            colVal = fallback;
                        }
                    }

                    if (ReportValueCodec.HasValue(col, colVal))
                    {
                        colVal = ReportValueCodec.ForDisplay(col, colVal);
                    }

                    var hardKey = BuildLinkedCellKey(indId, col.AttrCode);
                    if (hardLinkedCells.TryGetValue(hardKey, out var linkedContent))
                    {
                        if (!string.IsNullOrWhiteSpace(linkedContent))
                        {
                            colVal = ReportValueCodec.ForDisplay(col, linkedContent);
                        }
                        indItem.MarkCellReadOnly(col.FldCode);
                    }

                    indItem.SetColumnValue(col.FldCode, colVal);
                }

                indicators.Add(indItem);
            }

            // Nếu toàn bộ chỉ tiêu không có đơn vị tính -> ẩn cột đơn vị tính
            if (isUnitVisible && indicators.All(i => string.IsNullOrWhiteSpace(i.IndUnit)))
            {
                isUnitVisible = false;
            }

            return (indicators, headers, attrId, topIndId, submitType, isUnitVisible, isSttVisible, isCodeVisible, nameWidth, sttWidth, codeWidth, unitWidth, string.Empty);
        }
        catch (Exception ex)
        {
            return (indicators, headers, "", "", "", true, true, false, 400, 65, 180, 110, IocResponse.FormatExceptionError(ex, "Lỗi nạp chỉ tiêu"));
        }
    }

    private static string BuildLinkedCellKey(string indId, string attrCode) =>
        $"{IocResponse.NormalizeIdString(indId)}\u001f{(attrCode ?? string.Empty).Trim().ToUpperInvariant()}";

    private static async Task<Dictionary<string, string>> GetHardLinkedCellsAsync(
        AuthSession session, string objId, string tenantId)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        var payload = new RestServicePayload
        {
            Func = IocOperations.ExecuteQuery,
            Params = new List<object?> { "", IocProcedures.GetLinkedCells, null },
            Fcode = IocFunctionCodes.Fnc003,
            Uuid = session.Uuid,
            Options = new List<QueryOption>
            {
                new() { Name = "[0]", Value = objId },
                new() { Name = "[1]", Value = tenantId }
            }
        };

        var rows = await IocResponse.ExecuteRestServiceQueryAsync(session, payload);
        foreach (var row in rows)
        {
            var linkType = IocResponse.GetString(row, "LINK_TYPE");
            if (linkType != "2") continue;

            var indId = IocResponse.NormalizeIdString(IocResponse.GetString(row, IocFields.IndId));
            var attrCode = IocResponse.GetString(row, IocFields.AttrCode);
            if (string.IsNullOrWhiteSpace(indId) || string.IsNullOrWhiteSpace(attrCode)) continue;

            result[BuildLinkedCellKey(indId, attrCode)] = IocResponse.GetString(row, "LINK_CONTENT");
        }
        return result;
    }

    /// <summary>
    /// Lấy danh sách chỉ tiêu và số liệu từ kỳ trước của báo cáo
    /// </summary>
    public async Task<(List<IndicatorItem> Indicators, List<ColumnHeaderInfo> Headers, string PreTimeId, string ErrorMessage)> GetPrePeriodIndicatorsAsync(AuthSession session, ReportItem report, string attrId, string topIndId, string submitType)
    {
        var indicators = new List<IndicatorItem>();
        var headers = new List<ColumnHeaderInfo>();
        if (!session.IsAuthenticated)
            return (indicators, headers, "", "Chưa xác thực phiên đăng nhập");

        try
        {
            if (string.IsNullOrWhiteSpace(submitType))
            {
                submitType = ReportMetadata.ResolveSubmitType(report.PeriodTypeName, report.TimeName);
            }

            var preTimeId = ReportMetadata.CalculatePreTimeId(report.TimeId, submitType);
            if (string.IsNullOrWhiteSpace(preTimeId) || preTimeId == report.TimeId)
            {
                return (indicators, headers, preTimeId, "Không xác định được chu kỳ trước của báo cáo này.");
            }

            var prePreTimeId = ReportMetadata.CalculatePreTimeId(preTimeId, submitType);
            var targetOrgId = !string.IsNullOrWhiteSpace(report.TargetOrgId) && report.TargetOrgId != "-1" && report.TargetOrgId != "0"
                ? report.TargetOrgId
                : session.OrgId;
            var tenantId = session.TenantId;
            var objId = report.ObjId;

            if (string.IsNullOrWhiteSpace(attrId) || string.IsNullOrWhiteSpace(topIndId))
            {
                var p03Payload = new RestServicePayload
                {
                    Func = "ajaxCALL_SP_O",
                    Params = new List<object?> { "FNC003_P03", objId, 0 },
                    Fcode = "FNC003",
                    Uuid = session.Uuid
                };
                var p03Rows = await IocResponse.ExecuteRestServiceQueryAsync(session, p03Payload);
                if (p03Rows.Count > 0)
                {
                    var r0 = p03Rows[0];
                    attrId = IocResponse.GetString(r0, "ATTR_ID", attrId);
                    topIndId = IocResponse.GetString(r0, "IND_ID", topIndId);
                }
            }

            // 1. Fetch dynamic column headers
            var (loadedHeaders, _, _, _, _, _, _, _) = await _reportSchemaService.GetReportHeadersAsync(session, objId, attrId, report.DecimalDigits);
            headers = loadedHeaders;

            // 2. Call FNC003_P105 with preTimeId
            var paramStr = $"{tenantId}${objId}${attrId}${topIndId}${targetOrgId}${preTimeId}${submitType}${prePreTimeId}";
            var p105Payload = new RestServicePayload
            {
                Func = "ajaxCALL_SP_O",
                Params = new List<object?> { "FNC003_P105", paramStr, 0 },
                Fcode = "FNC003",
                Uuid = session.Uuid
            };

            var p105Rows = await IocResponse.ExecuteRestServiceQueryAsync(session, p105Payload);
            if (p105Rows.Count == 0)
            {
                return (indicators, headers, preTimeId, "Không có dữ liệu kỳ trước trên hệ thống IOC.");
            }

            int stt = 1;
            foreach (var row in p105Rows)
            {
                var indId = IocResponse.NormalizeIdString(IocResponse.GetString(row, "IND_ID"));
                var indCode = IocResponse.GetString(row, "IND_CODE");
                var indName = IocResponse.GetFirstNonEmpty(row, "IND_NAME", "NAME", "TITLE");
                var indUnit = IocResponse.GetFirstNonEmpty(row, "IND_UNIT", "UNIT_NAME", "UNIT");
                var indType = IocResponse.GetString(row, "IND_TYPE", "1");
                var fieldId = IocResponse.NormalizeIdString(IocResponse.GetString(row, "FIELD_ID"));
                var preVal = IocResponse.GetFirstNonEmpty(row, "PRE_VAL", "VAL_PRE", "");
                var parentId = IocResponse.NormalizeIdString(IocResponse.GetString(row, "PARENT_ID"));

                var indItem = new IndicatorItem
                {
                    Stt = stt++,
                    IndId = indId,
                    IndCode = indCode,
                    IndName = indName,
                    IndUnit = indUnit,
                    IndType = indType,
                    FieldId = fieldId,
                    PreVal = preVal,
                    ParentId = parentId
                };

                foreach (var col in headers)
                {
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

                    if (ReportValueCodec.HasValue(col, colVal))
                    {
                        colVal = ReportValueCodec.ForDisplay(col, colVal);
                    }

                    indItem.SetColumnValue(col.FldCode, colVal);
                }

                indicators.Add(indItem);
            }

            return (indicators, headers, preTimeId, "");
        }
        catch (Exception ex)
        {
            return (indicators, headers, "", IocResponse.FormatExceptionError(ex, "Lỗi nạp dữ liệu kỳ trước"));
        }
    }
}
