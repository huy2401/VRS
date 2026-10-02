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

public sealed class ReportSchemaService
{

    /// <summary>
    /// Lấy danh sách các cột động theo cấu trúc của báo cáo (FNC003_S13 + FNC003_S315 / FNC003_S312)
    /// </summary>
    public async Task<(List<ColumnHeaderInfo> Headers, bool IsUnitVisible, bool IsSttVisible, bool IsCodeVisible, double NameWidth, double SttWidth, double CodeWidth, double UnitWidth)> GetReportHeadersAsync(AuthSession session, string objId, string attrId, int? defaultDecimalDigits = null)
    {
        var headers = new List<ColumnHeaderInfo>();
        bool isUnitVisible = true;
        bool isSttVisible = true;
        bool isCodeVisible = false;
        double nameWidth = 400;
        double sttWidth = 65;
        double codeWidth = 180;
        double unitWidth = 110;
        int? s101DecPlaces = null;
        if (!session.IsAuthenticated) return (headers, isUnitVisible, isSttVisible, isCodeVisible, nameWidth, sttWidth, codeWidth, unitWidth);

        try
        {
            var tenantId = session.TenantId;

            // 0. Gọi FNC003_S101 để trích xuất cấu hình hiển thị cột gốc của biểu mẫu (INDEX_SHOW, IND_CODE_SHOW, IND_UNIT_SHOW, Cấu hình số thập phân)
            try
            {
                var s101Payload = new RestServicePayload
                {
                    Func = "ajaxExecuteQueryO",
                    Params = new List<object?> { "", "FNC003_S101", null },
                    Fcode = "FNC003",
                    Uuid = session.Uuid,
                    Options = new List<QueryOption>
                    {
                        new() { Name = "[0]", Value = objId },
                        new() { Name = "[1]", Value = tenantId }
                    }
                };
                var s101Rows = await IocResponse.ExecuteRestServiceQueryAsync(session, s101Payload);
                if (s101Rows.Count > 0)
                {
                    var s101 = s101Rows[0];
                    if (double.TryParse(IocResponse.GetString(s101, "INDEX_WIDTH"), out var iw) && iw >= 30) sttWidth = iw;
                    if (double.TryParse(IocResponse.GetString(s101, "IND_CODE_WIDTH"), out var cw) && cw >= 30) codeWidth = cw;
                    if (double.TryParse(IocResponse.GetString(s101, "IND_UNIT_WIDTH"), out var uw) && uw >= 30) unitWidth = uw;
                    if (double.TryParse(IocResponse.GetString(s101, "IND_NAME_WIDTH"), out var nw) && nw >= 50) nameWidth = nw;

                    var s101Dec = IocResponse.GetFirstNonEmpty(s101, "DECIMAL_PLACES", "DECIMAL_DIGITS", "DECIMAL_DIGIT", "DEC_NUM", "DEC_PLACE", "SCALE", "ROUND", "DECIMAL_CONFIG", "NUM_DECIMAL", "DECIMAL_NUM", "DECIMAL", "NUM_DIGIT", "DEC_DIGIT", "CONFIG_DECIMAL", "DECIMAL_SETTING", "DATA_SCALE", "PRECISION");
                    if (int.TryParse(s101Dec, out var sDec) && sDec >= 0)
                    {
                        s101DecPlaces = Math.Clamp(sDec, 0, 10);
                    }
                }
            }
            catch { }

            // 1. Call FNC003_S13 (sqlGetAttrHidden) to get hidden attribute IDs
            var s13Payload = new RestServicePayload
            {
                Func = "ajaxExecuteQueryO",
                Params = new List<object?> { "", "FNC003_S13", null },
                Fcode = "FNC003",
                Uuid = session.Uuid,
                Options = new List<QueryOption>
                {
                    new() { Name = "[0]", Value = objId }
                }
            };

            var s13Rows = await IocResponse.ExecuteRestServiceQueryAsync(session, s13Payload);
            var hiddenAttrIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var hiddenList = new List<string>();

            foreach (var r in s13Rows)
            {
                var hId = IocResponse.GetString(r, "ATTR_ID");
                var hCode = IocResponse.GetFirstNonEmpty(r, "ATTR_CODE", "CODE", "FIELD", "FLD_CODE");
                var hName = IocResponse.GetFirstNonEmpty(r, "ATTR_NAME", "NAME", "SHORT_NAME", "TITLE").ToLower();
                if (!string.IsNullOrWhiteSpace(hId) && hId != "null")
                {
                    hiddenAttrIds.Add(hId);
                    hiddenList.Add(hId);
                }
                if (hCode.Equals("IND_UNIT", StringComparison.OrdinalIgnoreCase) || hCode.Equals("UNIT", StringComparison.OrdinalIgnoreCase) || hName.Contains("đơn vị tính") || hName.Contains("don vi tinh") || hName.Contains("đvt") || hName.Contains("dvt"))
                {
                    isUnitVisible = false;
                }
                if (hCode.Equals("RN", StringComparison.OrdinalIgnoreCase) || hCode.Equals("STT", StringComparison.OrdinalIgnoreCase) || hCode.Equals("IND_INDEX", StringComparison.OrdinalIgnoreCase) || hCode.Equals("ORDER_BY", StringComparison.OrdinalIgnoreCase) || hCode.Equals("STT_DISPLAY", StringComparison.OrdinalIgnoreCase) || hName.Contains("stt") || hName.Contains("số thứ tự") || hName.Contains("so thu tu") || hName.Contains("thứ tự") || hName.Contains("thu tu") || hName.Contains("chỉ mục") || hName.Contains("chi muc"))
                {
                    isSttVisible = false;
                }
                if (hCode.Equals("IND_CODE", StringComparison.OrdinalIgnoreCase) || hCode.Equals("CODE", StringComparison.OrdinalIgnoreCase) || hName.Contains("mã chỉ tiêu") || hName.Contains("ma chi tieu") || hName.Contains("mã số") || hName.Contains("ma so"))
                {
                    isCodeVisible = false;
                }
            }

            string hiddenStr = hiddenList.Count > 0 ? $",{string.Join(",", hiddenList)}," : "";

            // 2. Call FNC003_S315 (if hidden attributes exist) or FNC003_S312
            RestServicePayload headerPayload;
            if (!string.IsNullOrWhiteSpace(hiddenStr))
            {
                headerPayload = new RestServicePayload
                {
                    Func = "ajaxExecuteQueryO",
                    Params = new List<object?> { "", "FNC003_S315", null },
                    Fcode = "FNC003",
                    Uuid = session.Uuid,
                    Options = new List<QueryOption>
                    {
                        new() { Name = "[0]", Value = objId },
                        new() { Name = "[1]", Value = tenantId },
                        new() { Name = "[2]", Value = objId },
                        new() { Name = "[3]", Value = tenantId },
                        new() { Name = "[4]", Value = attrId },
                        new() { Name = "[5]", Value = objId },
                        new() { Name = "[6]", Value = tenantId },
                        new() { Name = "[7]", Value = objId },
                        new() { Name = "[8]", Value = tenantId },
                        new() { Name = "[9]", Value = attrId },
                        new() { Name = "[10]", Value = hiddenStr }
                    }
                };
            }
            else
            {
                headerPayload = new RestServicePayload
                {
                    Func = "ajaxExecuteQueryO",
                    Params = new List<object?> { "", "FNC003_S312", null },
                    Fcode = "FNC003",
                    Uuid = session.Uuid,
                    Options = new List<QueryOption>
                    {
                        new() { Name = "[0]", Value = objId },
                        new() { Name = "[1]", Value = tenantId },
                        new() { Name = "[2]", Value = objId },
                        new() { Name = "[3]", Value = tenantId },
                        new() { Name = "[4]", Value = attrId },
                        new() { Name = "[5]", Value = objId },
                        new() { Name = "[6]", Value = tenantId },
                        new() { Name = "[7]", Value = objId },
                        new() { Name = "[8]", Value = tenantId },
                        new() { Name = "[9]", Value = attrId }
                    }
                };
            }

            var headerRows = await IocResponse.ExecuteRestServiceQueryAsync(session, headerPayload);
            if (headerRows.Count == 0 && !string.IsNullOrWhiteSpace(hiddenStr))
            {
                // Fallback to FNC003_S312 if FNC003_S315 returned 0 rows
                try
                {
                    var fallbackPayload = new RestServicePayload
                    {
                        Func = "ajaxExecuteQueryO",
                        Params = new List<object?> { "", "FNC003_S312", null },
                        Fcode = "FNC003",
                        Uuid = session.Uuid,
                        Options = new List<QueryOption>
                        {
                            new() { Name = "[0]", Value = objId },
                            new() { Name = "[1]", Value = tenantId },
                            new() { Name = "[2]", Value = objId },
                            new() { Name = "[3]", Value = tenantId },
                            new() { Name = "[4]", Value = attrId },
                            new() { Name = "[5]", Value = objId },
                            new() { Name = "[6]", Value = tenantId },
                            new() { Name = "[7]", Value = objId },
                            new() { Name = "[8]", Value = tenantId },
                            new() { Name = "[9]", Value = attrId }
                        }
                    };
                    var s312Rows = await IocResponse.ExecuteRestServiceQueryAsync(session, fallbackPayload);
                    if (s312Rows.Count > 0)
                        headerRows = s312Rows;
                }
                catch { }
            }

            bool isSttFound = false;
            bool isUnitFound = false;
            bool isCodeFound = false;

            // Filter leaf headers that are visible and not hidden
            foreach (var h in headerRows)
            {
                var isLeaf = IocResponse.GetFirstNonEmpty(h, "IS_LEAF", "CNT_LEAF");
                if (isLeaf != "1" && isLeaf != "1.0") continue;

                var isHidden = IocResponse.GetString(h, "IS_HIDDEN", "0");
                var visible = IocResponse.GetString(h, "VISIBLE", "1");
                var isHideField = IocResponse.GetString(h, "IS_HIDE", "0");
                var isShowField = IocResponse.GetString(h, "IS_SHOW", "1");
                var showField = IocResponse.GetString(h, "SHOW", "1");
                var statusField = IocResponse.GetString(h, "STATUS", "1");
                var colAttrId = IocResponse.GetString(h, "ATTR_ID");
                var colWidthStr = IocResponse.GetString(h, "COL_WIDTH", "0");
                _ = double.TryParse(colWidthStr, out var w);

                var isHide = isHidden == "1" || isHidden.Equals("true", StringComparison.OrdinalIgnoreCase) ||
                             visible == "0" || visible.Equals("false", StringComparison.OrdinalIgnoreCase) ||
                             isHideField == "1" || isHideField.Equals("true", StringComparison.OrdinalIgnoreCase) ||
                             isShowField == "0" || isShowField.Equals("false", StringComparison.OrdinalIgnoreCase) ||
                             showField == "0" || showField.Equals("false", StringComparison.OrdinalIgnoreCase) ||
                             statusField == "0" ||
                             hiddenAttrIds.Contains(colAttrId);

                var attrCode = IocResponse.GetFirstNonEmpty(h, "ATTR_CODE", "CODE", "FIELD", "FLD_CODE");
                var attrName = IocResponse.GetFirstNonEmpty(h, "SHORT_NAME", "ATTR_NAME", "NAME", "TITLE");
                var attrNameLower = attrName.ToLower();

                bool isSttCol = attrCode.Equals("RN", StringComparison.OrdinalIgnoreCase) ||
                                attrCode.Equals("STT", StringComparison.OrdinalIgnoreCase) ||
                                attrCode.Equals("IND_INDEX", StringComparison.OrdinalIgnoreCase) ||
                                attrCode.Equals("ORDER_BY", StringComparison.OrdinalIgnoreCase) ||
                                attrCode.Equals("STT_DISPLAY", StringComparison.OrdinalIgnoreCase) ||
                                attrCode.Equals("INDEX", StringComparison.OrdinalIgnoreCase) ||
                                attrNameLower.Equals("stt") ||
                                attrNameLower.Contains("số thứ tự") ||
                                attrNameLower.Contains("so thu tu") ||
                                attrNameLower.Equals("thứ tự") ||
                                attrNameLower.Equals("thu tu");

                bool isUnitCol = attrCode.Equals("IND_UNIT", StringComparison.OrdinalIgnoreCase) ||
                                 attrCode.Equals("UNIT", StringComparison.OrdinalIgnoreCase) ||
                                 attrNameLower.Contains("đơn vị tính") || attrNameLower.Contains("don vi tinh") ||
                                 attrNameLower.Equals("đvt") || attrNameLower.Equals("dvt");

                bool isCodeCol = attrCode.Equals("IND_CODE", StringComparison.OrdinalIgnoreCase) ||
                                 attrCode.Equals("CODE", StringComparison.OrdinalIgnoreCase) ||
                                 attrNameLower.Contains("mã chỉ tiêu") || attrNameLower.Contains("ma chi tieu") ||
                                 attrNameLower.Contains("mã số") || attrNameLower.Contains("ma so");

                bool isNameCol = attrCode.Equals("IND_NAME", StringComparison.OrdinalIgnoreCase) ||
                                 attrCode.Equals("NAME", StringComparison.OrdinalIgnoreCase) ||
                                 attrNameLower.Contains("tên chỉ tiêu") || attrNameLower.Contains("ten chi tieu") ||
                                 attrNameLower.Contains("nhiệm vụ") || attrNameLower.Contains("nhiem vu");

                if (isSttCol)
                {
                    isSttFound = true;
                    isSttVisible = !isHide;
                    if (w >= 40) sttWidth = w;
                    continue;
                }
                if (isUnitCol)
                {
                    isUnitFound = true;
                    isUnitVisible = !isHide;
                    if (w >= 50) unitWidth = w;
                    continue;
                }
                if (isCodeCol)
                {
                    isCodeFound = true;
                    isCodeVisible = !isHide;
                    if (w >= 50) codeWidth = w;
                    continue;
                }
                if (isNameCol)
                {
                    if (w >= 80) nameWidth = w;
                    continue;
                }

                if (isHide) continue;

                var fldCode = IocResponse.GetString(h, "FLD_CODE");
                var field = IocResponse.GetString(h, "FIELD");

                var rawDataType = IocResponse.GetFirstNonEmpty(h, "DATA_TYPE", "DATA_TYPE_ID", "ATTR_TYPE", "FIELD_TYPE", "TYPE", "");
                var rawAlign = IocResponse.GetFirstNonEmpty(h, "ALIGN", "TEXT_ALIGN", "ALIGNMENT", "");
                var rawFontSize = IocResponse.GetFirstNonEmpty(h, "FONT_SIZE", "SIZE", "12");
                _ = double.TryParse(rawFontSize, out var fontSize);
                if (fontSize <= 0) fontSize = 12;

                var rawDec = IocResponse.GetFirstNonEmpty(h, "DECIMAL_PLACES", "DECIMAL_DIGITS", "DECIMAL_DIGIT", "DEC_NUM", "DEC_PLACE", "SCALE", "ROUND", "DECIMAL_CONFIG", "NUM_DECIMAL", "DECIMAL_NUM", "DECIMAL", "NUM_DIGIT", "DEC_DIGIT", "CONFIG_DECIMAL", "DECIMAL_SETTING", "DATA_SCALE", "PRECISION");
                int decPlaces = 4;
                if (int.TryParse(rawDec, out var parsedDec) && parsedDec >= 0)
                {
                    decPlaces = Math.Clamp(parsedDec, 0, 10);
                }
                else if (s101DecPlaces.HasValue)
                {
                    decPlaces = s101DecPlaces.Value;
                }
                else if (defaultDecimalDigits.HasValue)
                {
                    decPlaces = defaultDecimalDigits.Value;
                }

                // Tên trường khác nhau giữa các cấu hình IOC. Giá trị 0/thiếu nghĩa là
                // không giới hạn từ API, nên áp dụng mức an toàn 1.000 ký tự theo yêu cầu UI.
                var rawMaxLength = IocResponse.GetFirstNonEmpty(h,
                    "MAX_LENGTH", "MAX_LEN", "MAXLENGTH", "DATA_LENGTH", "DATA_LEN",
                    "FIELD_LENGTH", "COLUMN_LENGTH", "ATTR_LENGTH", "CHAR_LENGTH",
                    "CHARACTER_MAXIMUM_LENGTH", "MAX_CHAR", "MAX_CHARS", "LENGTH");
                var maxLength = int.TryParse(rawMaxLength, out var parsedMaxLength) && parsedMaxLength > 0
                    ? parsedMaxLength
                    : 1000;

                string resolvedDataType = "Real";
                var dtLower = rawDataType.ToLower();
                if (dtLower == "1" || dtLower.Contains("nguyên") || dtLower.Contains("integer") || dtLower.Contains("int"))
                {
                    resolvedDataType = "Integer";
                }
                else if (dtLower == "3" || dtLower.Contains("chuỗi") || dtLower.Contains("string") || dtLower.Contains("text") || dtLower.Contains("varchar") || dtLower.Contains("char") || dtLower.Contains("date"))
                {
                    resolvedDataType = "String";
                }
                else if (dtLower == "2" || dtLower.Contains("thực") || dtLower.Contains("real") || dtLower.Contains("float") || dtLower.Contains("double") || dtLower.Contains("decimal") || dtLower.Contains("number"))
                {
                    resolvedDataType = "Real";
                }

                string resolvedAlign = "Right";
                var alLower = rawAlign.ToLower();
                if (alLower == "1" || alLower.Contains("left") || alLower.Contains("trái"))
                {
                    resolvedAlign = "Left";
                }
                else if (alLower == "2" || alLower.Contains("center") || alLower.Contains("giữa"))
                {
                    resolvedAlign = "Center";
                }
                else if (alLower == "3" || alLower.Contains("right") || alLower.Contains("phải"))
                {
                    resolvedAlign = "Right";
                }
                else
                {
                    resolvedAlign = resolvedDataType == "String" ? "Left" : "Right";
                }

                headers.Add(new ColumnHeaderInfo
                {
                    AttrId = colAttrId,
                    AttrCode = !string.IsNullOrWhiteSpace(attrCode) ? attrCode : "CTKTXH",
                    FldCode = fldCode,
                    HeaderName = !string.IsNullOrWhiteSpace(attrName) ? attrName : "Giá trị",
                    Field = !string.IsNullOrWhiteSpace(field) ? field : fldCode,
                    ColWidth = w > 50 ? w : (resolvedDataType == "String" ? 220 : 150),
                    DataType = resolvedDataType,
                    DecimalDigits = decPlaces,
                    MaxLength = maxLength,
                    Align = resolvedAlign,
                    FontSize = fontSize
                });
            }

            if (headerRows.Count > 0)
            {
                if (!isSttFound) isSttVisible = false;
                if (!isUnitFound) isUnitVisible = false;
                if (!isCodeFound) isCodeVisible = false;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Lỗi lấy header động: {ex.Message}");
        }

        // If no dynamic columns returned from API, fallback to default 1 "Giá trị" column
        if (headers.Count == 0)
        {
            headers.Add(new ColumnHeaderInfo
            {
                AttrId = attrId,
                AttrCode = "CTKTXH",
                FldCode = "FN01",
                HeaderName = "Giá trị",
                Field = "FN01",
                ColWidth = 160,
                DataType = "Real",
                DecimalDigits = s101DecPlaces ?? defaultDecimalDigits ?? 4,
                Align = "Right",
                FontSize = 12
            });
        }

        return (headers, isUnitVisible, isSttVisible, isCodeVisible, nameWidth, sttWidth, codeWidth, unitWidth);
    }
}
