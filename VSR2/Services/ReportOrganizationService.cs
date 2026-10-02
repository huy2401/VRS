using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using VSR.Models;

namespace VSR.Services;

/// <summary>Danh sách đơn vị và trạng thái gửi từ RestService của phiên đăng nhập hiện tại.</summary>
public sealed class ReportOrganizationService
{
    /// <summary>
    /// FNC006_S200 trả danh sách đơn vị được giao và trạng thái gửi cho đúng biểu mẫu/kỳ.
    /// Kết quả rỗng là không có đơn vị; lỗi tải được chuyển cho giao diện hoặc luồng tổng hợp xử lý.
    /// </summary>
    public async Task<List<AssignedUnitStatus>> GetAssignedUnitsStatusAsync(AuthSession session, ReportItem report)
    {
        if (!session.IsAuthenticated)
            throw new InvalidOperationException("Chưa xác thực phiên đăng nhập");
        if (string.IsNullOrWhiteSpace(report.ObjId) || string.IsNullOrWhiteSpace(report.TimeId))
            throw new InvalidOperationException("Thiếu mã biểu mẫu hoặc kỳ báo cáo để kiểm tra đơn vị.");

        var orgId = !string.IsNullOrWhiteSpace(report.TargetOrgId) ? report.TargetOrgId : session.OrgId;
        var payload = new RestServicePayload
        {
            Func = "ajaxExecuteQueryO",
            Params = new List<object?> { "", "FNC006_S200", null },
            Fcode = "FNC006",
            Uuid = session.Uuid,
            Options = new List<QueryOption>
            {
                new() { Name = "[0]", Value = session.TenantId },
                new() { Name = "[1]", Value = session.TenantId },
                new() { Name = "[2]", Value = session.TenantId },
                new() { Name = "[3]", Value = $",{report.ObjId}," },
                new() { Name = "[4]", Value = orgId },
                new() { Name = "[5]", Value = report.TimeId },
                new() { Name = "[6]", Value = "" }
            }
        };

        var rows = await IocResponse.ExecuteRestServiceQueryAsync(session, payload);
        var result = new List<AssignedUnitStatus>();
        foreach (var row in rows)
        {
            var unitName = IocResponse.GetFirstNonEmpty(row, "TITLE", "ORG_NAME", "UNIT_NAME");
            if (string.IsNullOrWhiteSpace(unitName)) continue;

            var orgIdStr = IocResponse.NormalizeIdString(IocResponse.GetFirstNonEmpty(row, "ORG_ID"));
            var statusStr = IocResponse.GetFirstNonEmpty(row, "STATUS_STR", "STATUS_NAME");
            var sndDate = IocResponse.GetFirstNonEmpty(row, "SND_DATE", "SUBMIT_DATE", "UPDATE_DATE");
            var rawStatus = IocResponse.GetString(row, "STATUS", "");

            if (string.IsNullOrWhiteSpace(statusStr) && !string.IsNullOrWhiteSpace(rawStatus))
            {
                statusStr = rawStatus switch
                {
                    "1" => "Đã giao",
                    "2" => "Đã trình lãnh đạo",
                    "3" => "Lãnh đạo đã duyệt",
                    "4" => "Báo cáo đã được duyệt cấp đơn vị giao",
                    "5" => "Báo cáo bị từ chối cấp đơn vị giao",
                    "6" => "Báo cáo cần đính chính",
                    _ => $"Trạng thái {rawStatus}"
                };
            }

            int.TryParse(rawStatus, out var statusCode);
            if (statusCode == 0 && !string.IsNullOrWhiteSpace(statusStr))
            {
                var status = statusStr.ToLowerInvariant();
                if (status.Contains("đã giao")) statusCode = 1;
                else if (status.Contains("trình")) statusCode = 2;
                else if (status.Contains("đã gửi") || status.Contains("lãnh đạo đã duyệt")) statusCode = 3;
                else if (status.Contains("đã được duyệt") || status.Contains("đã phê duyệt")) statusCode = 4;
                else if (status.Contains("từ chối") || status.Contains("trả lại")) statusCode = 5;
                else if (status.Contains("đính chính")) statusCode = 6;
            }

            result.Add(new AssignedUnitStatus
            {
                Stt = result.Count + 1,
                UnitName = unitName,
                OrgCode = orgIdStr,
                OrgId = orgIdStr,
                StatusCode = statusCode,
                StatusStr = statusStr,
                SubmitDate = sndDate
            });
        }
        return result;
    }
}
