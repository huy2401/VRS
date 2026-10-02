using System;
using System.Collections.Concurrent;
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

public sealed class ReportWorkflowService
{
    private readonly NotificationService _notifications = new();

    /// <summary>
    /// IOC không có request đính chính hàng loạt đã được xác minh trong traffic lưu trữ.
    /// Chạy API đính chính từng báo cáo với giới hạn số request đồng thời.
    /// </summary>
    public Task<BatchCorrectionRequestResult> RequestCorrectionsAsync(
        AuthSession session,
        IEnumerable<ReportItem> reports,
        string reason = "",
        int maxConcurrency = 4)
    {
        return BatchCorrectionRequestService.ExecuteAsync(
            reports,
            report => RequestCorrectionAsync(session, report, reason),
            maxConcurrency);
    }

    /// <summary>
    /// Gửi yêu cầu đính chính số liệu lên hệ thống IOC (FNC010_P23, State = 6)
    /// Khớp chính xác với payload từ hệ thống IOC Hà Tĩnh
    /// </summary>
    public async Task<(bool Success, string Message)> RequestCorrectionAsync(AuthSession session, ReportItem report, string reason = "")
    {
        if (!session.IsAuthenticated)
            return (false, "Chưa xác thực phiên đăng nhập");

        try
        {
            var inputGrantId = report.InputGrantId;
            if (string.IsNullOrWhiteSpace(inputGrantId))
                return (false, "Không tìm thấy mã phân bổ (INPUT_GRANT_ID) của biểu mẫu này.");

            // Stored procedure FNC010_P23: {INPUT_GRANT_ID}$6${REASON}${USER_ID}
            var paramStr = $"{inputGrantId}$6${reason}${session.UserId}";
            var payload = new RestServicePayload
            {
                Func = "ajaxCALL_SP_I",
                Params = new List<object?> { "FNC010_P23", paramStr },
                Fcode = "FNC010",
                Uuid = session.Uuid
            };

            using var client = IocHttp.CreateClient(TimeSpan.FromSeconds(20));

            client.DefaultRequestHeaders.Add("Cookie", session.CookieString);
            client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/153.0.0.0 Safari/537.36");
            client.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");

            var jsonBody = JsonSerializer.Serialize(payload);
            using var content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

            using var response = await client.PostAsync(session.ApiUrl, content);
            if (!response.IsSuccessStatusCode)
            {
                if ((int)response.StatusCode == 500 || response.StatusCode == System.Net.HttpStatusCode.InternalServerError)
                    return (false, IocResponse.SessionExpiredMessage);

                return (false, $"Lỗi server HTTP {response.StatusCode}");
            }

            // Gửi thông báo SMS & đồng bộ hộp thông báo IOC
            _ = _notifications.PushReportInteractionNotificationAsync(session, new[] { inputGrantId }, 6, reason);

            return (true, "Đã gửi yêu cầu đính chính thành công lên cấp trên!");
        }
        catch (Exception ex)
        {
            return (false, IocResponse.FormatExceptionError(ex, "Lỗi kết nối khi gửi yêu cầu đính chính"));
        }
    }

    /// <summary>
    /// Gửi báo cáo lên Tỉnh / Cấp trên (FNC010_P19, State = 3)
    /// </summary>
    public async Task<(bool Success, string Message)> SendReportsAsync(AuthSession session, List<ReportItem> reports)
    {
        if (!session.IsAuthenticated)
            return (false, "Chưa xác thực phiên đăng nhập");

        if (reports == null || reports.Count == 0)
            return (false, "Không có báo cáo nào để gửi");

        try
        {
            var idList = reports
                .Where(r => !string.IsNullOrWhiteSpace(r.InputGrantId))
                .Select(r => new { ID = r.InputGrantId })
                .ToList();

            if (idList.Count == 0)
                return (false, "Không tìm thấy mã phân bổ (INPUT_GRANT_ID) hợp lệ");

            var jsonIds = JsonSerializer.Serialize(idList);
            var paramStr = $"{jsonIds}$3$${session.UserId}";

            var payload = new RestServicePayload
            {
                Func = "ajaxCALL_SP_I",
                Params = new List<object?> { "FNC010_P19", paramStr },
                Fcode = "FNC010",
                Uuid = session.Uuid
            };

            using var client = IocHttp.CreateClient(TimeSpan.FromSeconds(25));

            client.DefaultRequestHeaders.Add("Cookie", session.CookieString);
            client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/153.0.0.0 Safari/537.36");
            client.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");

            var jsonBody = JsonSerializer.Serialize(payload);
            using var content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

            using var response = await client.PostAsync(session.ApiUrl, content);
            if (!response.IsSuccessStatusCode)
            {
                if ((int)response.StatusCode == 500 || response.StatusCode == System.Net.HttpStatusCode.InternalServerError)
                    return (false, IocResponse.SessionExpiredMessage);

                return (false, $"Lỗi server HTTP {response.StatusCode}");
            }

            // Gửi thông báo SMS & đồng bộ hộp thông báo IOC
            _ = _notifications.PushReportInteractionNotificationAsync(session, reports.Select(r => r.InputGrantId), 3);

            return (true, $"Đã gửi thành công {reports.Count} báo cáo lên cấp trên!");
        }
        catch (Exception ex)
        {
            return (false, IocResponse.FormatExceptionError(ex, "Lỗi kết nối khi gửi báo cáo"));
        }
    }

    /// <summary>
    /// Phê duyệt nhiều báo cáo cùng lúc (FNC010_P19 hoặc FNC010_P23, State = 4)
    /// </summary>
    public async Task<(bool Success, string Message)> ApproveReportsAsync(AuthSession session, List<ReportItem> reports, ICollection<ReportItem>? successfulReports = null)
    {
        if (!session.IsAuthenticated)
            return (false, "Chưa xác thực phiên đăng nhập");

        if (reports == null || reports.Count == 0)
            return (false, "Không có báo cáo nào để duyệt");

        try
        {
            var idList = reports
                .Where(r => !string.IsNullOrWhiteSpace(r.InputGrantId))
                .Select(r => new { ID = r.InputGrantId })
                .ToList();

            if (idList.Count == 0)
                return (false, "Không tìm thấy mã phân bổ (INPUT_GRANT_ID) hợp lệ");

            var jsonIds = JsonSerializer.Serialize(idList);
            var paramStr = $"{jsonIds}$4$${session.UserId}";

            var payload = new RestServicePayload
            {
                Func = "ajaxCALL_SP_I",
                Params = new List<object?> { "FNC010_P19", paramStr },
                Fcode = "FNC010",
                Uuid = session.Uuid
            };

            using var client = IocHttp.CreateClient(TimeSpan.FromSeconds(25));

            client.DefaultRequestHeaders.Add("Cookie", session.CookieString);
            client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/153.0.0.0 Safari/537.36");
            client.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");

            var jsonBody = JsonSerializer.Serialize(payload);
            using var content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

            using var response = await client.PostAsync(session.ApiUrl, content);
            if (!response.IsSuccessStatusCode)
            {
                if ((int)response.StatusCode == 500 || response.StatusCode == System.Net.HttpStatusCode.InternalServerError)
                    return (false, IocResponse.SessionExpiredMessage);

                // Fallback: Duyệt từng báo cáo bằng FNC010_P23 nếu P19 không hỗ trợ
                int successCount = 0;
                foreach (var r in reports)
                {
                    var (s, _) = await ApproveReportAsync(session, r);
                    if (s) { successCount++; successfulReports?.Add(r); }
                }
                if (successCount > 0)
                {
                    return (true, $"Đã phê duyệt thành công {successCount}/{reports.Count} báo cáo!");
                }
                return (false, $"Lỗi server HTTP {response.StatusCode}");
            }

            foreach (var report in reports.Where(r => !string.IsNullOrWhiteSpace(r.InputGrantId))) successfulReports?.Add(report);
            _ = _notifications.PushReportInteractionNotificationAsync(session, reports.Select(r => r.InputGrantId), 4);
            return (true, $"Đã phê duyệt thành công {reports.Count} báo cáo!");
        }
        catch (Exception ex)
        {
            return (false, IocResponse.FormatExceptionError(ex, "Lỗi kết nối khi phê duyệt báo cáo"));
        }
    }

    /// <summary>
    /// Từ chối nhiều báo cáo cùng lúc (FNC010_P19, State = 8)
    /// Gọi API đúng 1 lần duy nhất với mảng JSON danh sách INPUT_GRANT_ID
    /// </summary>
    public async Task<(bool Success, string Message)> RejectReportsAsync(AuthSession session, List<ReportItem> reports, string reason = "", ICollection<ReportItem>? successfulReports = null)
    {
        if (!session.IsAuthenticated)
            return (false, "Chưa xác thực phiên đăng nhập");

        if (reports == null || reports.Count == 0)
            return (false, "Không có báo cáo nào để từ chối");

        try
        {
            var idList = reports
                .Where(r => !string.IsNullOrWhiteSpace(r.InputGrantId))
                .Select(r => new { ID = r.InputGrantId })
                .ToList();

            if (idList.Count == 0)
                return (false, "Không tìm thấy mã phân bổ (INPUT_GRANT_ID) hợp lệ");

            var jsonIds = JsonSerializer.Serialize(idList);
            var paramStr = $"{jsonIds}$8${reason}${session.UserId}";

            var payload = new RestServicePayload
            {
                Func = "ajaxCALL_SP_I",
                Params = new List<object?> { "FNC010_P19", paramStr },
                Fcode = "FNC010",
                Uuid = session.Uuid
            };

            using var client = IocHttp.CreateClient(TimeSpan.FromSeconds(30));

            client.DefaultRequestHeaders.Add("Cookie", session.CookieString);
            client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/153.0.0.0 Safari/537.36");
            client.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");

            var jsonBody = JsonSerializer.Serialize(payload);
            using var content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

            using var response = await client.PostAsync(session.ApiUrl, content);
            if (!response.IsSuccessStatusCode)
            {
                if ((int)response.StatusCode == 500 || response.StatusCode == System.Net.HttpStatusCode.InternalServerError)
                    return (false, IocResponse.SessionExpiredMessage);

                // Fallback: nếu P19 không hỗ trợ từ chối hàng loạt, gọi từng báo cáo qua P23
                int successCount = 0;
                foreach (var r in reports)
                {
                    var (s, _) = await RejectApprovalReportAsync(session, r, reason);
                    if (s) { successCount++; successfulReports?.Add(r); }
                }
                if (successCount > 0)
                {
                    _ = _notifications.PushReportInteractionNotificationAsync(session, reports.Select(r => r.InputGrantId), 8, reason);
                    return (true, $"Đã từ chối thành công {successCount}/{reports.Count} báo cáo!");
                }
                return (false, $"Lỗi server HTTP {response.StatusCode}");
            }

            _ = _notifications.PushReportInteractionNotificationAsync(session, reports.Select(r => r.InputGrantId), 8, reason);
            foreach (var report in reports.Where(r => !string.IsNullOrWhiteSpace(r.InputGrantId))) successfulReports?.Add(report);
            return (true, $"Đã từ chối thành công {reports.Count} báo cáo!");
        }
        catch (Exception ex)
        {
            return (false, IocResponse.FormatExceptionError(ex, "Lỗi kết nối khi từ chối hàng loạt báo cáo"));
        }
    }

    /// <summary>
    /// Phê duyệt báo cáo (FNC010_P23, State = 4)
    /// Chuyển báo cáo từ trạng thái "Báo cáo đã được gửi" sang "Báo cáo đã được duyệt"
    /// </summary>
    public async Task<(bool Success, string Message)> ApproveReportAsync(AuthSession session, ReportItem report)
    {
        if (!session.IsAuthenticated)
            return (false, "Chưa xác thực phiên đăng nhập");

        try
        {
            var inputGrantId = report.InputGrantId;
            if (string.IsNullOrWhiteSpace(inputGrantId))
                return (false, "Không tìm thấy mã phân bổ (INPUT_GRANT_ID) của biểu mẫu này.");

            var paramStr = $"{inputGrantId}$4$${session.UserId}";
            var payload = new RestServicePayload
            {
                Func = "ajaxCALL_SP_I",
                Params = new List<object?> { "FNC010_P23", paramStr },
                Fcode = "FNC010",
                Uuid = session.Uuid
            };

            using var client = IocHttp.CreateClient(TimeSpan.FromSeconds(25));

            client.DefaultRequestHeaders.Add("Cookie", session.CookieString);
            client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/153.0.0.0 Safari/537.36");
            client.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");

            var jsonBody = JsonSerializer.Serialize(payload);
            using var content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

            using var response = await client.PostAsync(session.ApiUrl, content);
            if (!response.IsSuccessStatusCode)
            {
                if ((int)response.StatusCode == 500 || response.StatusCode == System.Net.HttpStatusCode.InternalServerError)
                    return (false, IocResponse.SessionExpiredMessage);

                return (false, $"Lỗi server HTTP {response.StatusCode}");
            }

            // Gửi thông báo SMS nếu có
            try
            {
                if (long.TryParse(inputGrantId, out var grantIdNum))
                {
                    var smsUrl = session.ApiUrl.Replace("/RestService", "/sendSms");
                    var smsObj = new
                    {
                        TYPE = 2,
                        DATA = new
                        {
                            ARR_INPUT_GRANT_ID = new long[] { grantIdNum },
                            STATE = 4
                        }
                    };
                    var smsJson = JsonSerializer.Serialize(smsObj);
                    using var smsContent = new StringContent(smsJson, Encoding.UTF8, "application/x-www-form-urlencoded");
                    await client.PostAsync(smsUrl, smsContent);
                }
            }
            catch { }

            report.ApprovedDate = DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss");
            return (true, $"Đã phê duyệt thành công biểu mẫu \"{report.ObjName}\"!");
        }
        catch (Exception ex)
        {
            return (false, IocResponse.FormatExceptionError(ex, "Lỗi kết nối khi phê duyệt báo cáo"));
        }
    }

    /// <summary>
    /// Duyệt yêu cầu đính chính (FNC010_P23, State = 6)
    /// Cho phép đơn vị cấp dưới mở lại quyền chỉnh sửa số liệu
    /// </summary>
    public async Task<(bool Success, string Message)> ApproveCorrectionRequestAsync(AuthSession session, ReportItem report, string reason = "")
    {
        if (!session.IsAuthenticated)
            return (false, "Chưa xác thực phiên đăng nhập");

        try
        {
            var inputGrantId = report.InputGrantId;
            if (string.IsNullOrWhiteSpace(inputGrantId))
                return (false, "Không tìm thấy mã phân bổ (INPUT_GRANT_ID) của biểu mẫu này.");

            var paramStr = $"{inputGrantId}$6${reason}${session.UserId}";
            var payload = new RestServicePayload
            {
                Func = "ajaxCALL_SP_I",
                Params = new List<object?> { "FNC010_P23", paramStr },
                Fcode = "FNC010",
                Uuid = session.Uuid
            };

            using var client = IocHttp.CreateClient(TimeSpan.FromSeconds(25));

            client.DefaultRequestHeaders.Add("Cookie", session.CookieString);
            client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/153.0.0.0 Safari/537.36");
            client.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");

            var jsonBody = JsonSerializer.Serialize(payload);
            using var content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

            using var response = await client.PostAsync(session.ApiUrl, content);
            if (!response.IsSuccessStatusCode)
            {
                if ((int)response.StatusCode == 500 || response.StatusCode == System.Net.HttpStatusCode.InternalServerError)
                    return (false, IocResponse.SessionExpiredMessage);

                return (false, $"Lỗi server HTTP {response.StatusCode}");
            }

            try
            {
                if (long.TryParse(inputGrantId, out var grantIdNum))
                {
                    var smsUrl = session.ApiUrl.Replace("/RestService", "/sendSms");
                    var smsObj = new
                    {
                        TYPE = 2,
                        DATA = new
                        {
                            ARR_INPUT_GRANT_ID = new long[] { grantIdNum },
                            STATE = 6
                        }
                    };
                    var smsJson = JsonSerializer.Serialize(smsObj);
                    using var smsContent = new StringContent(smsJson, Encoding.UTF8, "application/x-www-form-urlencoded");
                    await client.PostAsync(smsUrl, smsContent);
                }
            }
            catch { }

            return (true, $"Đã duyệt yêu cầu đính chính cho biểu mẫu \"{report.ObjName}\" thành công!");
        }
        catch (Exception ex)
        {
            return (false, IocResponse.FormatExceptionError(ex, "Lỗi kết nối khi duyệt đính chính"));
        }
    }

    /// <summary>
    /// Từ chối yêu cầu đính chính trong màn hình Duyệt báo cáo (FNC010_P23, State = 4)
    /// Giữ nguyên trạng thái báo cáo đã duyệt, xóa yêu cầu đính chính
    /// </summary>
    public async Task<(bool Success, string Message)> RejectCorrectionRequestAsync(AuthSession session, ReportItem report, string reason = "")
    {
        if (!session.IsAuthenticated)
            return (false, "Chưa xác thực phiên đăng nhập");

        try
        {
            var inputGrantId = report.InputGrantId;
            if (string.IsNullOrWhiteSpace(inputGrantId))
                return (false, "Không tìm thấy mã phân bổ (INPUT_GRANT_ID) của biểu mẫu này.");

            var paramStr = $"{inputGrantId}$4${reason}${session.UserId}";
            var payload = new RestServicePayload
            {
                Func = "ajaxCALL_SP_I",
                Params = new List<object?> { "FNC010_P23", paramStr },
                Fcode = "FNC010",
                Uuid = session.Uuid
            };

            using var client = IocHttp.CreateClient(TimeSpan.FromSeconds(25));

            client.DefaultRequestHeaders.Add("Cookie", session.CookieString);
            client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/153.0.0.0 Safari/537.36");
            client.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");

            var jsonBody = JsonSerializer.Serialize(payload);
            using var content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

            using var response = await client.PostAsync(session.ApiUrl, content);
            if (!response.IsSuccessStatusCode)
            {
                if ((int)response.StatusCode == 500 || response.StatusCode == System.Net.HttpStatusCode.InternalServerError)
                    return (false, IocResponse.SessionExpiredMessage);

                return (false, $"Lỗi server HTTP {response.StatusCode}");
            }

            return (true, $"Đã từ chối yêu cầu đính chính cho biểu mẫu \"{report.ObjName}\" thành công!");
        }
        catch (Exception ex)
        {
            return (false, $"Lỗi kết nối khi từ chối yêu cầu đính chính: {ex.Message}");
        }
    }

    /// <summary>
    /// Xử lý nhiều yêu cầu đính chính cùng lúc (song song tối ưu)
    /// </summary>
    public async Task<(int SuccessCount, int FailCount, string Message, IReadOnlyList<ReportItem> SuccessfulReports)> BatchProcessCorrectionRequestsAsync(
        AuthSession session,
        List<ReportItem> reports,
        bool agree,
        string responseNote = "")
    {
        if (!session.IsAuthenticated)
            return (0, reports.Count, "Chưa xác thực phiên đăng nhập", Array.Empty<ReportItem>());

        if (reports == null || reports.Count == 0)
            return (0, 0, "Không có báo cáo nào để xử lý", Array.Empty<ReportItem>());

        int successCount = 0;
        int failCount = 0;
        var successfulReports = new ConcurrentBag<ReportItem>();

        // Xử lý song song với độ trễ tối thiểu
        await Parallel.ForEachAsync(reports, new ParallelOptions { MaxDegreeOfParallelism = 5 }, async (report, ct) =>
        {
            try
            {
                bool s;
                if (agree)
                {
                    var res = await ApproveCorrectionRequestAsync(session, report, responseNote);
                    s = res.Success;
                }
                else
                {
                    var res = await RejectCorrectionRequestAsync(session, report, responseNote);
                    s = res.Success;
                }

                if (s)
                {
                    successfulReports.Add(report);
                    Interlocked.Increment(ref successCount);
                }
                else
                {
                    Interlocked.Increment(ref failCount);
                }
            }
            catch
            {
                Interlocked.Increment(ref failCount);
            }
        });

        var actionText = agree ? "đồng ý đính chính" : "không đồng ý đính chính";
        return (successCount, failCount, $"Đã xử lý {actionText}: Thành công {successCount}/{reports.Count} báo cáo.", successfulReports.ToList());
    }

    /// <summary>
    /// Từ chối báo cáo trong màn hình Duyệt báo cáo (FNC010_P23, State = 8 hoặc 5)
    /// Trả lại báo cáo cho đơn vị kèm lý do
    /// </summary>
    public async Task<(bool Success, string Message)> RejectApprovalReportAsync(AuthSession session, ReportItem report, string reason)
    {
        if (!session.IsAuthenticated)
            return (false, "Chưa xác thực phiên đăng nhập");

        try
        {
            var inputGrantId = report.InputGrantId;
            if (string.IsNullOrWhiteSpace(inputGrantId))
                return (false, "Không tìm thấy mã phân bổ (INPUT_GRANT_ID) của biểu mẫu này.");

            var paramStr = $"{inputGrantId}$8${reason}${session.UserId}";
            var payload = new RestServicePayload
            {
                Func = "ajaxCALL_SP_I",
                Params = new List<object?> { "FNC010_P23", paramStr },
                Fcode = "FNC010",
                Uuid = session.Uuid
            };

            using var client = IocHttp.CreateClient(TimeSpan.FromSeconds(25));

            client.DefaultRequestHeaders.Add("Cookie", session.CookieString);
            client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/153.0.0.0 Safari/537.36");
            client.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");

            var jsonBody = JsonSerializer.Serialize(payload);
            using var content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

            using var response = await client.PostAsync(session.ApiUrl, content);
            if (!response.IsSuccessStatusCode)
            {
                if ((int)response.StatusCode == 500 || response.StatusCode == System.Net.HttpStatusCode.InternalServerError)
                    return (false, IocResponse.SessionExpiredMessage);

                return (false, $"Lỗi server HTTP {response.StatusCode}");
            }

            try
            {
                if (long.TryParse(inputGrantId, out var grantIdNum))
                {
                    var smsUrl = session.ApiUrl.Replace("/RestService", "/sendSms");
                    var smsObj = new
                    {
                        TYPE = 2,
                        DATA = new
                        {
                            ARR_INPUT_GRANT_ID = new long[] { grantIdNum },
                            STATE = 8
                        }
                    };
                    var smsJson = JsonSerializer.Serialize(smsObj);
                    using var smsContent = new StringContent(smsJson, Encoding.UTF8, "application/x-www-form-urlencoded");
                    await client.PostAsync(smsUrl, smsContent);
                }
            }
            catch { }

            return (true, $"Đã từ chối báo cáo \"{report.ObjName}\" thành công!");
        }
        catch (Exception ex)
        {
            return (false, IocResponse.FormatExceptionError(ex, "Lỗi kết nối khi từ chối báo cáo"));
        }
    }

    /// <summary>
    /// Trình nhiều báo cáo lên lãnh đạo bằng đúng một lệnh FNC010_P19 (State = 2).
    /// </summary>
    public async Task<(bool Success, string Message)> SubmitReportsToLeaderAsync(AuthSession session, List<ReportItem> reports, string opinion = "")
    {
        if (!session.IsAuthenticated)
            return (false, "Chưa xác thực phiên đăng nhập");

        var idList = reports?
            .Where(r => !string.IsNullOrWhiteSpace(r.InputGrantId))
            .Select(r => new { ID = r.InputGrantId })
            .ToList();

        if (idList == null || idList.Count == 0)
            return (false, "Không tìm thấy mã phân bổ (INPUT_GRANT_ID) hợp lệ");

        try
        {
            var jsonIds = JsonSerializer.Serialize(idList);
            var paramStr = $"{jsonIds}$2${opinion}${session.UserId}";
            var payload = new RestServicePayload
            {
                Func = "ajaxCALL_SP_I",
                Params = new List<object?> { "FNC010_P19", paramStr },
                Fcode = "FNC010",
                Uuid = session.Uuid
            };

            using var client = IocHttp.CreateClient(TimeSpan.FromSeconds(25));
            client.DefaultRequestHeaders.Add("Cookie", session.CookieString);
            client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/153.0.0.0 Safari/537.36");
            client.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");

            using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using var response = await client.PostAsync(session.ApiUrl, content);
            if (!response.IsSuccessStatusCode)
            {
                if ((int)response.StatusCode == 500 || response.StatusCode == System.Net.HttpStatusCode.InternalServerError)
                    return (false, IocResponse.SessionExpiredMessage);

                return (false, $"Lỗi server HTTP {response.StatusCode}");
            }

            var rawGrantIds = reports != null 
                ? reports.Select(r => r.InputGrantId).Where(id => !string.IsNullOrWhiteSpace(id)).ToList()
                : new List<string>();
            _ = _notifications.PushReportInteractionNotificationAsync(session, rawGrantIds, 2, opinion);

            return (true, $"Đã trình lãnh đạo thành công {idList.Count} báo cáo!");
        }
        catch (Exception ex)
        {
            return (false, IocResponse.FormatExceptionError(ex, "Lỗi kết nối khi trình lãnh đạo"));
        }
    }

    /// <summary>
    /// Trình báo cáo lên lãnh đạo (FNC010_P23, State = 2)
    /// Cập nhật trạng thái báo cáo thành "Đã trình lãnh đạo" kèm ý kiến/giải trình
    /// </summary>
    public async Task<(bool Success, string Message)> SubmitReportToLeaderAsync(AuthSession session, ReportItem report, string opinion = "")
    {
        if (!session.IsAuthenticated)
            return (false, "Chưa xác thực phiên đăng nhập");

        try
        {
            var inputGrantId = report.InputGrantId;
            if (string.IsNullOrWhiteSpace(inputGrantId))
                return (false, "Không tìm thấy mã phân bổ (INPUT_GRANT_ID) của biểu mẫu này.");

            var paramStr = $"{inputGrantId}$2${opinion}${session.UserId}";
            var payload = new RestServicePayload
            {
                Func = "ajaxCALL_SP_I",
                Params = new List<object?> { "FNC010_P23", paramStr },
                Fcode = "FNC010",
                Uuid = session.Uuid
            };

            using var client = IocHttp.CreateClient(TimeSpan.FromSeconds(25));

            client.DefaultRequestHeaders.Add("Cookie", session.CookieString);
            client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/153.0.0.0 Safari/537.36");
            client.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");

            var jsonBody = JsonSerializer.Serialize(payload);
            using var content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

            using var response = await client.PostAsync(session.ApiUrl, content);
            if (!response.IsSuccessStatusCode)
            {
                if ((int)response.StatusCode == 500 || response.StatusCode == System.Net.HttpStatusCode.InternalServerError)
                    return (false, IocResponse.SessionExpiredMessage);

                return (false, $"Lỗi server HTTP {response.StatusCode}");
            }

            // Gửi thông báo SMS & đồng bộ hộp thông báo IOC
            _ = _notifications.PushReportInteractionNotificationAsync(session, new[] { inputGrantId }, 2, opinion);

            return (true, $"Đã trình lãnh đạo báo cáo \"{report.ObjName}\" thành công!");
        }
        catch (Exception ex)
        {
            return (false, IocResponse.FormatExceptionError(ex, "Lỗi kết nối khi trình lãnh đạo"));
        }
    }
}
