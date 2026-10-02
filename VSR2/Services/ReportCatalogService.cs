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

public sealed class ReportCatalogService
{

    /// <summary>
    /// Tải danh sách báo cáo cho một mục (Tab) cụ thể khi người dùng bấm Làm mới
    /// Giúp thao tác cực nhanh và không cần gọi cả 5 API
    /// </summary>
    public async Task<(List<ReportItem> Reports, string ErrorMessage)> GetReportsForTabAsync(AuthSession session, int tabIndex, bool includeApproved = false)
    {
        if (!session.IsAuthenticated)
            return (new List<ReportItem>(), "Chưa xác thực phiên đăng nhập");

        try
        {
            return tabIndex switch
            {
                0 => session.IsInputTabAllowed ? await FetchInputReportsAsync(session) : (new List<ReportItem>(), string.Empty),
                1 => session.IsSubmitTabAllowed ? await FetchSubmitReportsAsync(session) : (new List<ReportItem>(), string.Empty),
                2 or 5 => session.IsTrackingTabAllowed ? await FetchTrackingReportsAsync(session) : (new List<ReportItem>(), string.Empty),
                3 => session.IsApprovalTabAllowed ? await FetchApprovalReportsAsync(session, includeApproved: includeApproved) : (new List<ReportItem>(), string.Empty),
                4 => session.IsAggregateTabAllowed ? await FetchAggregateReportsAsync(session) : (new List<ReportItem>(), string.Empty),
                _ => (new List<ReportItem>(), "Mục không hợp lệ")
            };
        }
        catch (Exception ex)
        {
            return (new List<ReportItem>(), IocResponse.FormatExceptionError(ex, "Lỗi tải dữ liệu mục"));
        }
    }

    /// <summary>
    /// Tải danh sách báo cáo cần nhập liệu (FNC002_S107_1)
    /// </summary>
    private async Task<(List<ReportItem> Reports, string ErrorMessage)> FetchInputReportsAsync(AuthSession session)
    {
        var reports = new List<ReportItem>();
        try
        {
            var payload = new RestServicePayload
            {
                Func = "ajaxExecuteQueryO",
                Params = new List<object?> { "", "FNC002_S107_1", null },
                Fcode = "FNC002",
                Uuid = session.Uuid,
                Options = new List<QueryOption>
                {
                    new() { Name = "[0]", Value = session.TenantId },
                    new() { Name = "[1]", Value = "-1" },
                    new() { Name = "[2]", Value = "-1" },
                    new() { Name = "[3]", Value = -1 },
                    new() { Name = "[4]", Value = -1 },
                    new() { Name = "[5]", Value = ",1," },
                    new() { Name = "[6]", Value = session.TenantId },
                    new() { Name = "[7]", Value = session.OrgId },
                    new() { Name = "[8]", Value = string.IsNullOrWhiteSpace(session.OrgType) ? "7" : session.OrgType },
                    new() { Name = "[9]", Value = -1 },
                    new() { Name = "[10]", Value = -1 },
                    new() { Name = "[11]", Value = session.OrgId },
                    new() { Name = "[12]", Value = session.TenantId },
                    new() { Name = "[13]", Value = session.UserId },
                    new() { Name = "[14]", Value = session.TenantId },
                    new() { Name = "[15]", Value = session.OrgId },
                    new() { Name = "[16]", Value = session.TenantId },
                    new() { Name = "[17]", Value = session.OrgId },
                    new() { Name = "[18]", Value = session.TenantId },
                    new() { Name = "[19]", Value = session.OrgId },
                    new() { Name = "[20]", Value = ",null," },
                    new() { Name = "[21]", Value = $",{session.UserId}," }
                }
            };

            var rows = await IocResponse.ExecuteRestServiceQueryAsync(session, payload);
            var stt = 1;
            foreach (var row in rows)
            {
                var objId = IocResponse.GetString(row, "OBJ_ID");
                var cleanObjId = IocResponse.NormalizeIdString(objId);

                var rawName = IocResponse.GetFirstNonEmpty(row, "TITLE", "OBJ_NAME", "OBJECT_NAME", "REPORT_NAME", "TEN_BIEU_MAU", "BIEU_MAU", "NAME");
                var rawPeriodType = IocResponse.GetFirstNonEmpty(row, "PERIOD_TYPE_NAME", "PERIOD_NAME", "");

                var rawTimeName = IocResponse.GetString(row, "TIME_NAME");
                var cleanTimeName = Regex.Replace(rawTimeName.Trim(), @"^\s+", "");

                var submitType = IocResponse.GetString(row, "SUBMIT_TYPE");
                var periodTypeName = ReportMetadata.ResolvePeriodType(cleanTimeName, rawName, rawPeriodType, submitType);
                var resolvedName = ReportMetadata.ResolveReportName(rawName, periodTypeName);

                var stateIdStr = IocResponse.GetFirstNonEmpty(row, "STATE_ID", "STATUS", "STATUS_ID", "OBJ_STATE");
                int.TryParse(stateIdStr, out var stateId);
                var statusName = IocResponse.GetString(row, "STATUS_NAME", "");

                // Filter: Tab 1 chỉ gồm các báo cáo cần nhập liệu (1, 7, 8, 5, 6, 9)
                // Tuyệt đối loại bỏ các báo cáo đã trình (2), đã gửi (3), đã duyệt (4)
                if (stateId is 2 or 3 or 4 ||
                    statusName.Contains("đã gửi") ||
                    statusName.Contains("đã duyệt") ||
                    statusName.Contains("cấp đơn vị giao") ||
                    statusName.Contains("trình lãnh đạo"))
                {
                    continue;
                }

                var senderOrg = IocResponse.GetFirstNonEmpty(row, "ASSIGN_ORG", "SENDER_NAME", "ORG_NAME", "");
                var reportOrg = IocResponse.GetFirstNonEmpty(row, "RECEIPT_NAME", "ORG_NAME", "");
                var targetOrgId = IocResponse.NormalizeIdString(IocResponse.GetFirstNonEmpty(row, "ORG_ID", "RECEIPT_ID", session.OrgId));
                var rawDec = IocResponse.GetFirstNonEmpty(row, "DECIMAL_PLACES", "DECIMAL_DIGITS", "DECIMAL_DIGIT", "DEC_NUM", "DEC_PLACE", "SCALE", "ROUND", "DECIMAL_CONFIG", "NUM_DECIMAL", "DECIMAL_NUM", "DECIMAL", "NUM_DIGIT", "DEC_DIGIT", "CONFIG_DECIMAL", "DECIMAL_SETTING", "DATA_SCALE", "PRECISION");
                int? decDigits = null;
                if (int.TryParse(rawDec, out var pDec) && pDec >= 0)
                {
                    decDigits = Math.Clamp(pDec, 0, 10);
                }

                var startDate = ReportMetadata.FormatReportDate(IocResponse.GetFirstNonEmpty(row, "START_DATE", "INPUT_FR", ""));
                var endDate = ReportMetadata.FormatReportDate(IocResponse.GetFirstNonEmpty(row, "END_DATE", "INPUT_TO", ""));
                if (!ReportItem.IsWithinOneYear(startDate, cleanTimeName, endDate))
                {
                    continue;
                }

                var item = new ReportItem
                {
                    Stt = stt++,
                    InputGrantId = IocResponse.NormalizeIdString(IocResponse.GetString(row, "INPUT_GRANT_ID")),
                    ObjId = cleanObjId,
                    ObjCode = IocResponse.GetString(row, "OBJ_CODE"),
                    ObjName = resolvedName,
                    TimeId = IocResponse.NormalizeIdString(IocResponse.GetString(row, "TIME_ID")),
                    TimeName = cleanTimeName,
                    PeriodTypeName = periodTypeName,
                    Status = !string.IsNullOrWhiteSpace(stateIdStr) ? stateIdStr : "7",
                    StatusName = statusName,
                    StateId = stateId != 0 ? stateId : 7,
                    Category = ReportCategoryType.Input,
                    DecimalDigits = decDigits,
                    Note = IocResponse.GetFirstNonEmpty(row, "NOTE", "REASON", "REASON_REJECT", "COMMENT", "DESCR", "OPINION", ""),
                    StartDate = startDate,
                    EndDate = endDate,
                    OrgName = senderOrg,
                    SenderOrgName = senderOrg,
                    ReportOrgName = !string.IsNullOrWhiteSpace(reportOrg) ? reportOrg : senderOrg,
                    TargetOrgId = targetOrgId,
                    UserName = IocResponse.GetString(row, "USER_NAME", "")
                };

                reports.Add(item);
            }

            return (reports, string.Empty);
        }
        catch (Exception ex)
        {
            return (reports, IocResponse.FormatExceptionError(ex));
        }
    }

    /// <summary>
    /// Tải danh sách báo cáo đã trình duyệt / gửi cấp trên (FNC010_S22_2)
    /// </summary>
    private async Task<(List<ReportItem> Reports, string ErrorMessage)> FetchSubmitReportsAsync(AuthSession session)
    {
        var reports = new List<ReportItem>();
        try
        {
            var payload = new RestServicePayload
            {
                Func = "ajaxExecuteQueryO",
                Params = new List<object?> { "", "FNC010_S22_2", null },
                Fcode = "FNC010",
                Uuid = session.Uuid,
                Options = new List<QueryOption>
                {
                    new() { Name = "[0]", Value = session.OrgId },
                    new() { Name = "[1]", Value = "-1" },
                    new() { Name = "[2]", Value = "-1" },
                    new() { Name = "[3]", Value = "-1" },
                    new() { Name = "[4]", Value = "-1" },
                    new() { Name = "[5]", Value = "-1" },
                    new() { Name = "[6]", Value = "-1" },
                    new() { Name = "[7]", Value = "-1" },
                    new() { Name = "[8]", Value = "-1" },
                    new() { Name = "[9]", Value = -1 },
                    new() { Name = "[10]", Value = -1 },
                    new() { Name = "[11]", Value = session.TenantId },
                    new() { Name = "[12]", Value = -1 },
                    new() { Name = "[13]", Value = -1 },
                    new() { Name = "[14]", Value = -1 },
                    new() { Name = "[15]", Value = -1 },
                    new() { Name = "[16]", Value = -1 },
                    new() { Name = "[17]", Value = -1 },
                    new() { Name = "[18]", Value = session.TenantId },
                    new() { Name = "[19]", Value = session.UserId }
                }
            };

            var rows = await IocResponse.ExecuteRestServiceQueryAsync(session, payload);
            var stt = 1;
            foreach (var row in rows)
            {
                var objId = IocResponse.GetString(row, "OBJ_ID");
                var cleanObjId = IocResponse.NormalizeIdString(objId);

                var rawName = IocResponse.GetFirstNonEmpty(row, "OBJ_NAME", "TITLE", "OBJECT_NAME", "REPORT_NAME", "TEN_BIEU_MAU", "NAME");
                var rawPeriodType = IocResponse.GetFirstNonEmpty(row, "PERIOD_TYPE_NAME", "PERIOD_NAME", "");

                var rawTimeName = IocResponse.GetString(row, "TIME_NAME");
                var cleanTimeName = Regex.Replace(rawTimeName.Trim(), @"^\s+", "");

                var submitType = IocResponse.GetString(row, "SUBMIT_TYPE");
                var periodTypeName = ReportMetadata.ResolvePeriodType(cleanTimeName, rawName, rawPeriodType, submitType);
                var resolvedName = ReportMetadata.ResolveReportName(rawName, periodTypeName);

                var stateIdStr = IocResponse.GetFirstNonEmpty(row, "STATE_ID", "STATUS", "STATUS_ID");
                int.TryParse(stateIdStr, out var stateId);
                var stateName = IocResponse.GetFirstNonEmpty(row, "STATE_NAME", "STATUS_NAME", "");

                var senderOrg = IocResponse.GetFirstNonEmpty(row, "ASSIGN_ORG", "SENDER_NAME", "ORG_NAME", "");
                var reportOrg = IocResponse.GetFirstNonEmpty(row, "RECEIPT_NAME", "ORG_NAME", "");
                var targetOrgId = IocResponse.NormalizeIdString(IocResponse.GetFirstNonEmpty(row, "ORG_ID", "RECEIPT_ID", session.OrgId));

                var rawDec = IocResponse.GetFirstNonEmpty(row, "DECIMAL_PLACES", "DECIMAL_DIGITS", "DECIMAL_DIGIT", "DEC_NUM", "DEC_PLACE", "SCALE", "ROUND", "DECIMAL_CONFIG", "NUM_DECIMAL", "DECIMAL_NUM", "DECIMAL", "NUM_DIGIT", "DEC_DIGIT", "CONFIG_DECIMAL", "DECIMAL_SETTING", "DATA_SCALE", "PRECISION");
                int? decDigits = null;
                if (int.TryParse(rawDec, out var pDec) && pDec >= 0)
                {
                    decDigits = Math.Clamp(pDec, 0, 10);
                }

                var startDate = ReportMetadata.FormatReportDate(IocResponse.GetFirstNonEmpty(row, "START_DATE", "INPUT_FR", ""));
                var endDate = ReportMetadata.FormatReportDate(IocResponse.GetFirstNonEmpty(row, "END_DATE", "INPUT_TO", ""));
                if (!ReportItem.IsWithinOneYear(startDate, cleanTimeName, endDate))
                {
                    continue;
                }

                var item = new ReportItem
                {
                    Stt = stt++,
                    InputGrantId = IocResponse.NormalizeIdString(IocResponse.GetFirstNonEmpty(row, "ID", "INPUT_GRANT_ID")),
                    ObjId = cleanObjId,
                    ObjCode = IocResponse.GetString(row, "OBJ_CODE"),
                    ObjName = resolvedName,
                    TimeId = IocResponse.NormalizeIdString(IocResponse.GetString(row, "TIME_ID")),
                    TimeName = cleanTimeName,
                    PeriodTypeName = periodTypeName,
                    Status = !string.IsNullOrWhiteSpace(stateIdStr) ? stateIdStr : "2",
                    StatusName = !string.IsNullOrWhiteSpace(stateName) ? stateName : "Đã trình lãnh đạo",
                    StateId = stateId != 0 ? stateId : 2,
                    Category = ReportCategoryType.Submit,
                    DecimalDigits = decDigits,
                    StartDate = startDate,
                    EndDate = endDate,
                    OrgName = senderOrg,
                    SenderOrgName = senderOrg,
                    ReportOrgName = !string.IsNullOrWhiteSpace(reportOrg) ? reportOrg : senderOrg,
                    TargetOrgId = targetOrgId,
                    UserName = IocResponse.GetString(row, "USER_NAME", "")
                };

                reports.Add(item);
            }

            return (reports, string.Empty);
        }
        catch (Exception ex)
        {
            return (reports, IocResponse.FormatExceptionError(ex));
        }
    }

    /// <summary>
    /// Tải danh sách báo cáo theo dõi trạng thái (FNC010_S24)
    /// </summary>
    private async Task<(List<ReportItem> Reports, string ErrorMessage)> FetchTrackingReportsAsync(AuthSession session)
    {
        var reports = new List<ReportItem>();
        try
        {
            var payload = new RestServicePayload
            {
                Func = "ajaxExecuteQueryO",
                Params = new List<object?> { "", "FNC010_S24", null },
                Fcode = "FNC010",
                Uuid = session.Uuid,
                Options = new List<QueryOption>
                {
                    new() { Name = "[0]", Value = session.OrgId },
                    new() { Name = "[1]", Value = "-1" },
                    new() { Name = "[2]", Value = "-1" },
                    new() { Name = "[3]", Value = "-1" },
                    new() { Name = "[4]", Value = "-1" },
                    new() { Name = "[5]", Value = "-1" },
                    new() { Name = "[6]", Value = "-1" },
                    new() { Name = "[7]", Value = "-1" },
                    new() { Name = "[8]", Value = "-1" },
                    new() { Name = "[9]", Value = -1 },
                    new() { Name = "[10]", Value = -1 },
                    new() { Name = "[11]", Value = session.OrgId },
                    new() { Name = "[12]", Value = "5" },
                    new() { Name = "[13]", Value = "5" },
                    new() { Name = "[14]", Value = "5" },
                    new() { Name = "[15]", Value = -1 },
                    new() { Name = "[16]", Value = -1 },
                    new() { Name = "[17]", Value = -1 },
                    new() { Name = "[18]", Value = -1 },
                    new() { Name = "[19]", Value = -1 },
                    new() { Name = "[20]", Value = -1 },
                    new() { Name = "[21]", Value = session.UserId }
                }
            };

            var rows = await IocResponse.ExecuteRestServiceQueryAsync(session, payload);
            var stt = 1;
            foreach (var row in rows)
            {
                var objId = IocResponse.GetString(row, "OBJ_ID");
                var cleanObjId = IocResponse.NormalizeIdString(objId);

                var rawName = IocResponse.GetFirstNonEmpty(row, "OBJ_NAME", "TITLE", "OBJECT_NAME", "REPORT_NAME", "TEN_BIEU_MAU", "NAME");
                var rawPeriodType = IocResponse.GetFirstNonEmpty(row, "PERIOD_TYPE_NAME", "PERIOD_NAME", "");

                var rawTimeName = IocResponse.GetString(row, "TIME_NAME");
                var cleanTimeName = Regex.Replace(rawTimeName.Trim(), @"^\s+", "");

                var submitType = IocResponse.GetString(row, "SUBMIT_TYPE");
                var periodTypeName = ReportMetadata.ResolvePeriodType(cleanTimeName, rawName, rawPeriodType, submitType);
                var resolvedName = ReportMetadata.ResolveReportName(rawName, periodTypeName);

                var stateIdStr = IocResponse.GetFirstNonEmpty(row, "STATE_ID", "STATUS", "STATUS_ID");
                int.TryParse(stateIdStr, out var stateId);
                var stateName = IocResponse.GetFirstNonEmpty(row, "STATE_NAME", "STATUS_NAME", "");
                var note = IocResponse.GetString(row, "NOTE", "");
                var correctionReqStr = IocResponse.GetString(row, "CORRECTION_REQ", "0");
                int.TryParse(correctionReqStr, out var correctionReq);

                var startDate = ReportMetadata.FormatReportDate(IocResponse.GetFirstNonEmpty(row, "START_DATE", "INPUT_FR", ""));
                // FNC010_S24 trả END_DATE có cả giờ hết hạn thực tế, còn END_DATE2 chỉ có ngày.
                // Ưu tiên END_DATE để nhận đúng các báo cáo hết hạn ngay trong ngày hiện tại.
                var endDate = ReportMetadata.FormatReportDate(IocResponse.GetFirstNonEmpty(row, "END_DATE", "END_DATE2", "INPUT_TO", ""));
                var isExpired = ReportItem.IsExpiredAt(endDate);

                // Tab Trạng thái báo cáo đã gửi hiển thị báo cáo đã gửi, đã duyệt và báo cáo đã hết hạn.
                if (stateId != 3 && stateId != 4 && !isExpired)
                {
                    var sLower = stateName.ToLower();
                    if (sLower.Contains("đã gửi") || sLower.Contains("da gui"))
                    {
                        stateId = 3;
                    }
                    else if (sLower.Contains("đã duyệt") || sLower.Contains("cấp đơn vị giao") || sLower.Contains("phê duyệt"))
                    {
                        stateId = 4;
                    }
                    else
                    {
                        // Bỏ qua các báo cáo ở trạng thái khác
                        continue;
                    }
                }

                var finalStatusName = isExpired && stateId != 4
                    ? "Báo cáo đã hết hạn"
                    : stateId == 4
                        ? "Báo cáo đã được duyệt"
                        : (!string.IsNullOrWhiteSpace(stateName) ? stateName : "Báo cáo đã được gửi");

                var senderOrg = IocResponse.GetFirstNonEmpty(row, "SENDER_NAME", "ASSIGN_ORG", "ORG_NAME", "");
                var reportOrg = IocResponse.GetFirstNonEmpty(row, "RECEIPT_NAME", "ORG_NAME", "");
                var targetOrgId = IocResponse.NormalizeIdString(IocResponse.GetFirstNonEmpty(row, "ORG_ID", "RECEIPT_ID", session.OrgId));

                var rawDec = IocResponse.GetFirstNonEmpty(row, "DECIMAL_PLACES", "DECIMAL_DIGITS", "DECIMAL_DIGIT", "DEC_NUM", "DEC_PLACE", "SCALE", "ROUND", "DECIMAL_CONFIG", "NUM_DECIMAL", "DECIMAL_NUM", "DECIMAL", "NUM_DIGIT", "DEC_DIGIT", "CONFIG_DECIMAL", "DECIMAL_SETTING", "DATA_SCALE", "PRECISION");
                int? decDigits = null;
                if (int.TryParse(rawDec, out var pDec) && pDec >= 0)
                {
                    decDigits = Math.Clamp(pDec, 0, 10);
                }

                if (!ReportItem.IsWithinOneYear(startDate, cleanTimeName, endDate))
                {
                    continue;
                }

                var item = new ReportItem
                {
                    Stt = stt++,
                    InputGrantId = IocResponse.NormalizeIdString(IocResponse.GetFirstNonEmpty(row, "ID", "INPUT_GRANT_ID")),
                    ObjId = cleanObjId,
                    ObjCode = IocResponse.GetString(row, "OBJ_CODE"),
                    ObjName = resolvedName,
                    TimeId = IocResponse.NormalizeIdString(IocResponse.GetString(row, "TIME_ID")),
                    TimeName = cleanTimeName,
                    PeriodTypeName = periodTypeName,
                    Status = stateId.ToString(),
                    StatusName = finalStatusName,
                    StateId = stateId,
                    Category = ReportCategoryType.Tracking,
                    DecimalDigits = decDigits,
                    Note = note,
                    CorrectionReq = correctionReq,
                    StartDate = startDate,
                    EndDate = endDate,
                    ApprovedDate = ReportMetadata.FormatReportDate(IocResponse.GetFirstNonEmpty(row, "SND_DATE", "TMP", "APPROVED_DATE", "APPROVE_DATE", "DATE_APPROVED", "APPROVE_TIME", "APPROVAL_DATE", "UPDATED_DATE", "UPDATE_DATE", "END_DATE2", "END_DATE", "")),
                    OrgName = senderOrg,
                    SenderOrgName = senderOrg,
                    ReportOrgName = !string.IsNullOrWhiteSpace(reportOrg) ? reportOrg : senderOrg,
                    TargetOrgId = targetOrgId,
                    UserName = IocResponse.GetString(row, "USER_NAME", "")
                };

                reports.Add(item);
            }

            return (reports, string.Empty);
        }
        catch (Exception ex)
        {
            return (reports, IocResponse.FormatExceptionError(ex));
        }
    }

    /// <summary>
    /// Tải danh sách báo cáo cần duyệt / đã duyệt (FNC010_S20)
    /// </summary>
    public async Task<(List<ReportItem> Reports, string ErrorMessage)> FetchApprovalReportsAsync(AuthSession session, bool includeApproved = true)
    {
        var reports = new List<ReportItem>();
        try
        {
            var payload = new RestServicePayload
            {
                Func = "ajaxExecuteQueryO",
                Params = new List<object?> { "", "FNC010_S20", null },
                Fcode = "FNC010",
                Uuid = session.Uuid,
                Options = new List<QueryOption>
                {
                    new() { Name = "[0]", Value = session.OrgId },
                    new() { Name = "[1]", Value = "-1" },
                    new() { Name = "[2]", Value = "-1" },
                    new() { Name = "[3]", Value = "-1" },
                    new() { Name = "[4]", Value = "-1" },
                    new() { Name = "[5]", Value = "-1" },
                    new() { Name = "[6]", Value = "-1" },
                    new() { Name = "[7]", Value = "-1" },
                    new() { Name = "[8]", Value = "-1" },
                    new() { Name = "[9]", Value = -1 },
                    new() { Name = "[10]", Value = -1 },
                    new() { Name = "[11]", Value = session.UserId },
                    new() { Name = "[12]", Value = session.UserId },
                    new() { Name = "[13]", Value = "-1" },
                    new() { Name = "[14]", Value = "-1" },
                    new() { Name = "[15]", Value = -1 },
                    new() { Name = "[16]", Value = -1 },
                    new() { Name = "[17]", Value = -1 },
                    new() { Name = "[18]", Value = -1 },
                    new() { Name = "[19]", Value = -1 },
                    new() { Name = "[20]", Value = -1 },
                    new() { Name = "[21]", Value = session.UserId }
                }
            };

            var rows = await IocResponse.ExecuteRestServiceQueryAsync(session, payload);
            var stt = 1;
            foreach (var row in rows)
            {
                var objId = IocResponse.GetString(row, "OBJ_ID");
                var cleanObjId = IocResponse.NormalizeIdString(objId);

                var rawName = IocResponse.GetFirstNonEmpty(row, "OBJ_NAME", "TITLE", "OBJECT_NAME", "REPORT_NAME", "TEN_BIEU_MAU", "NAME");
                var rawPeriodType = IocResponse.GetFirstNonEmpty(row, "PERIOD_TYPE_NAME", "PERIOD_NAME", "");

                var rawTimeName = IocResponse.GetString(row, "TIME_NAME");
                var cleanTimeName = Regex.Replace(rawTimeName.Trim(), @"^\s+", "");

                var submitType = IocResponse.GetString(row, "SUBMIT_TYPE");
                var periodTypeName = ReportMetadata.ResolvePeriodType(cleanTimeName, rawName, rawPeriodType, submitType);
                var resolvedName = ReportMetadata.ResolveReportName(rawName, periodTypeName);

                var stateIdStr = IocResponse.GetFirstNonEmpty(row, "STATE_ID", "STATUS", "STATUS_ID");
                int.TryParse(stateIdStr, out var stateId);
                var stateName = IocResponse.GetFirstNonEmpty(row, "STATE_NAME", "STATUS_NAME", "");
                var note = IocResponse.GetString(row, "NOTE", "");
                var correctionReqStr = IocResponse.GetString(row, "CORRECTION_REQ", "0");
                int.TryParse(correctionReqStr, out var correctionReq);

                // YÊU CẦU: Tại Duyệt báo cáo, CHỈ LẤY ĐÚNG 2 LOẠI BÁO CÁO:
                // 1. Báo cáo đã được gửi (STATE_ID == 3)
                // 2. Báo cáo đã được duyệt cấp đơn vị giao (STATE_ID == 4)
                if (stateId != 3 && stateId != 4)
                {
                    var sLower = stateName.ToLower();
                    if (sLower.Contains("đã gửi") || sLower.Contains("da gui"))
                    {
                        stateId = 3;
                    }
                    else if (sLower.Contains("đã duyệt") || sLower.Contains("cấp đơn vị giao") || sLower.Contains("phê duyệt"))
                    {
                        stateId = 4;
                    }
                    else
                    {
                        // Bỏ qua các loại báo cáo khác
                        continue;
                    }
                }

                // Nếu không tải báo cáo đã duyệt (chỉ tải Báo cáo đã gửi & Yêu cầu đính chính khi mới đăng nhập)
                if (!includeApproved && stateId == 4 && correctionReq == 0)
                {
                    continue;
                }

                var finalStatusName = stateId == 4 ? "Báo cáo đã được duyệt" : "Báo cáo đã được gửi";

                var senderOrg = IocResponse.GetFirstNonEmpty(row, "SENDER_NAME", "ASSIGN_ORG", "ORG_NAME", "");
                var reportOrg = IocResponse.GetFirstNonEmpty(row, "RECEIPT_NAME", "ORG_NAME", "");
                var targetOrgId = IocResponse.NormalizeIdString(IocResponse.GetFirstNonEmpty(row, "ORG_ID", "RECEIPT_ID", ""));

                var rawDec = IocResponse.GetFirstNonEmpty(row, "DECIMAL_PLACES", "DECIMAL_DIGITS", "DECIMAL_DIGIT", "DEC_NUM", "DEC_PLACE", "SCALE", "ROUND", "DECIMAL_CONFIG", "NUM_DECIMAL", "DECIMAL_NUM", "DECIMAL", "NUM_DIGIT", "DEC_DIGIT", "CONFIG_DECIMAL", "DECIMAL_SETTING", "DATA_SCALE", "PRECISION");
                int? decDigits = null;
                if (int.TryParse(rawDec, out var pDec) && pDec >= 0)
                {
                    decDigits = Math.Clamp(pDec, 0, 10);
                }

                var startDate = ReportMetadata.FormatReportDate(IocResponse.GetFirstNonEmpty(row, "START_DATE", "INPUT_FR", ""));
                var endDate = ReportMetadata.FormatReportDate(IocResponse.GetFirstNonEmpty(row, "END_DATE2", "END_DATE", "INPUT_TO", ""));
                if (!ReportItem.IsWithinOneYear(startDate, cleanTimeName, endDate))
                {
                    continue;
                }

                var item = new ReportItem
                {
                    Stt = stt++,
                    InputGrantId = IocResponse.NormalizeIdString(IocResponse.GetFirstNonEmpty(row, "ID", "INPUT_GRANT_ID")),
                    ObjId = cleanObjId,
                    ObjCode = IocResponse.GetString(row, "OBJ_CODE"),
                    ObjName = resolvedName,
                    TimeId = IocResponse.NormalizeIdString(IocResponse.GetString(row, "TIME_ID")),
                    TimeName = cleanTimeName,
                    PeriodTypeName = periodTypeName,
                    Status = stateId.ToString(),
                    StatusName = finalStatusName,
                    StateId = stateId,
                    Category = ReportCategoryType.Approval,
                    DecimalDigits = decDigits,
                    Note = note,
                    CorrectionReq = correctionReq,
                    StartDate = startDate,
                    EndDate = endDate,
                    ApprovedDate = ReportMetadata.FormatReportDate(IocResponse.GetFirstNonEmpty(row, "SND_DATE", "TMP", "APPROVED_DATE", "APPROVE_DATE", "DATE_APPROVED", "APPROVE_TIME", "APPROVAL_DATE", "UPDATED_DATE", "UPDATE_DATE", "END_DATE2", "END_DATE", "")),
                    OrgName = senderOrg,
                    SenderOrgName = senderOrg,
                    ReportOrgName = reportOrg,
                    TargetOrgId = targetOrgId,
                    UserName = IocResponse.GetString(row, "USER_NAME", "")
                };

                reports.Add(item);
            }

            return (reports, string.Empty);
        }
        catch (Exception ex)
        {
            return (reports, IocResponse.FormatExceptionError(ex));
        }
    }

    /// <summary>
    /// Tải danh sách báo cáo tổng hợp (FNC002_S08 - Danh sách báo cáo tổng hợp)
    /// Sử dụng API khác biệt hoàn toàn so với FNC002_S107_1 của Nhập báo cáo số liệu
    /// </summary>
    private async Task<(List<ReportItem> Reports, string ErrorMessage)> FetchAggregateReportsAsync(AuthSession session)
    {
        var reports = new List<ReportItem>();
        try
        {
            var orgType = string.IsNullOrWhiteSpace(session.OrgType) ? "2" : session.OrgType;

            var payload = new RestServicePayload
            {
                Func = "ajaxExecuteQueryO",
                Params = new List<object?> { "", "FNC002_S08", null },
                Fcode = "FNC002",
                Uuid = session.Uuid,
                Options = new List<QueryOption>
                {
                    new() { Name = "[0]", Value = session.TenantId },
                    new() { Name = "[1]", Value = "-1" },
                    new() { Name = "[2]", Value = "-1" },
                    new() { Name = "[3]", Value = -1 },
                    new() { Name = "[4]", Value = -1 },
                    new() { Name = "[5]", Value = "1" },
                    new() { Name = "[6]", Value = session.TenantId },
                    new() { Name = "[7]", Value = session.OrgId },
                    new() { Name = "[8]", Value = orgType },
                    new() { Name = "[9]", Value = orgType },
                    new() { Name = "[10]", Value = -1 },
                    new() { Name = "[11]", Value = -1 },
                    new() { Name = "[12]", Value = session.OrgId }
                }
            };

            var rows = await IocResponse.ExecuteRestServiceQueryAsync(session, payload);
            var stt = 1;
            foreach (var row in rows)
            {
                var objId = IocResponse.GetString(row, "OBJ_ID");
                var cleanObjId = IocResponse.NormalizeIdString(objId);

                var rawName = IocResponse.GetFirstNonEmpty(row, "TITLE", "OBJ_NAME", "OBJECT_NAME", "REPORT_NAME", "NAME");
                var rawPeriodType = IocResponse.GetFirstNonEmpty(row, "PERIOD_TYPE_NAME", "PERIOD_NAME", "");

                var rawTimeName = IocResponse.GetString(row, "TIME_NAME");
                var cleanTimeName = Regex.Replace(rawTimeName.Trim(), @"^\s+", "");

                var submitType = IocResponse.GetString(row, "SUBMIT_TYPE");
                var periodTypeName = ReportMetadata.ResolvePeriodType(cleanTimeName, rawName, rawPeriodType, submitType);
                var resolvedName = ReportMetadata.ResolveReportName(rawName, periodTypeName);

                // FNC002_S08 trả về STATUS dạng text (VD: "Đã giao", "Đang nhập liệu/tổng hợp")
                var statusText = IocResponse.GetString(row, "STATUS", "");
                var stateId = ResolveStateIdFromStatusText(statusText);

                var senderOrg = IocResponse.GetFirstNonEmpty(row, "ASSIGN_ORG", "SENDER_NAME", "ORG_NAME", "");
                var reportOrg = IocResponse.GetFirstNonEmpty(row, "RECEIPT_NAME", "ORG_NAME", senderOrg);
                var targetOrgId = IocResponse.NormalizeIdString(IocResponse.GetFirstNonEmpty(row, "ORG_ID", "RECEIPT_ID", session.OrgId));
                var programName = IocResponse.GetString(row, "PROGRAM_NAME", "");

                var rawDec = IocResponse.GetFirstNonEmpty(row, "DECIMAL_PLACES", "DECIMAL_DIGITS", "DECIMAL_DIGIT", "DEC_NUM", "DEC_PLACE", "SCALE", "ROUND", "DECIMAL_CONFIG", "NUM_DECIMAL", "DECIMAL_NUM", "DECIMAL", "NUM_DIGIT", "DEC_DIGIT", "CONFIG_DECIMAL", "DECIMAL_SETTING", "DATA_SCALE", "PRECISION");
                int? decDigits = null;
                if (int.TryParse(rawDec, out var pDec) && pDec >= 0)
                {
                    decDigits = Math.Clamp(pDec, 0, 10);
                }

                var startDate = ReportMetadata.FormatReportDate(IocResponse.GetFirstNonEmpty(row, "START_DATE", "INPUT_FR", ""));
                var endDate = ReportMetadata.FormatReportDate(IocResponse.GetFirstNonEmpty(row, "END_DATE", "INPUT_TO", ""));
                if (!ReportItem.IsWithinOneYear(startDate, cleanTimeName, endDate))
                {
                    continue;
                }

                var item = new ReportItem
                {
                    Stt = stt++,
                    InputGrantId = IocResponse.NormalizeIdString(IocResponse.GetFirstNonEmpty(row, "KEY", "INPUT_GRANT_ID", "ID")),
                    ObjId = cleanObjId,
                    ObjCode = IocResponse.GetString(row, "OBJ_CODE"),
                    ObjName = resolvedName,
                    TimeId = IocResponse.NormalizeIdString(IocResponse.GetString(row, "TIME_ID")),
                    TimeName = cleanTimeName,
                    PeriodTypeName = periodTypeName,
                    Status = stateId.ToString(),
                    StatusName = statusText,
                    StateId = stateId,
                    Category = ReportCategoryType.Aggregate,
                    DecimalDigits = decDigits,
                    Note = IocResponse.GetString(row, "NOTE", ""),
                    StartDate = startDate,
                    EndDate = endDate,
                    OrgName = senderOrg,
                    SenderOrgName = senderOrg,
                    ReportOrgName = reportOrg,
                    TargetOrgId = targetOrgId,
                    UserName = IocResponse.GetString(row, "USER_NAME", "")
                };

                reports.Add(item);
            }

            return (reports, string.Empty);
        }
        catch (Exception ex)
        {
            return (reports, IocResponse.FormatExceptionError(ex));
        }
    }

    /// <summary>
    /// Chuyển đổi STATUS text từ FNC002_S08 sang StateId số
    /// </summary>
    private static int ResolveStateIdFromStatusText(string statusText)
    {
        if (string.IsNullOrWhiteSpace(statusText))
            return 1;

        var lower = statusText.ToLower();

        if (lower.Contains("đã duyệt"))
            return 4;
        if (lower.Contains("đã gửi"))
            return 3;
        if (lower.Contains("trình") || lower.Contains("lãnh đạo"))
            return 2;
        if (lower.Contains("từ chối"))
        {
            if (lower.Contains("cấp đơn vị giao"))
                return 8;
            return 5;
        }
        if (lower.Contains("đính chính"))
            return 6;
        if (lower.Contains("nhập liệu") || lower.Contains("tổng hợp"))
            return 7;
        if (lower.Contains("đã giao"))
            return 1;

        return 1;
    }
}
