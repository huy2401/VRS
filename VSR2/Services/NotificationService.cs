using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using VSR.Models;
using VSR.Helpers;

namespace VSR.Services;

public class NotificationService
{
    #region Notifications (ADM023: S03_01, S05, I10, U11)

    /// <summary>
    /// Đếm thông báo chưa đọc trong cùng khoảng hai năm với danh sách hiển thị
    /// </summary>
    public virtual async Task<int> FetchUnreadNotificationCountAsync(AuthSession session)
    {
        if (!session.IsAuthenticated) return 0;
        var (_, unread, error) = await FetchNotificationsAsync(session, readType: "1");
        return string.IsNullOrEmpty(error) ? unread : -1;
    }
    /// <summary>
    /// Đồng bộ thông báo mới từ hệ thống qua ADM023_I10
    /// </summary>
    public virtual async Task<(bool Success, string ErrorMessage)> SyncNotificationsAsync(AuthSession session)
    {
        if (!session.IsAuthenticated) return (false, "Chưa xác thực phiên đăng nhập");

        var org = string.IsNullOrWhiteSpace(session.OrgId) ? "3105323" : session.OrgId;
        var user = string.IsNullOrWhiteSpace(session.UserId) ? "221849" : session.UserId;
        var tenant = string.IsNullOrWhiteSpace(session.TenantId) ? "85" : session.TenantId;

        var options = new List<QueryOption>
        {
            new() { Type = "[I]", Value = user },
            new() { Type = "[I]", Value = tenant },
            new() { Type = "[I]", Value = org },
            new() { Type = "[I]", Value = tenant },
            new() { Type = "[I]", Value = user }
        };

        var payload = new RestServicePayload
        {
            Func = "executeSQL",
            Params = new List<object?> { "", "ADM023_I10" },
            Options = options,
            Fcode = "ADM023",
            Uuid = session.Uuid
        };

        try
        {
            using var client = IocHttp.CreateClient(TimeSpan.FromSeconds(15));
            client.DefaultRequestHeaders.Add("Cookie", session.CookieString);
            client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");

            var jsonBody = JsonSerializer.Serialize(payload);
            using var content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

            using var response = await client.PostAsync(session.ApiUrl, content);
            if (!response.IsSuccessStatusCode)
            {
                return (false, $"Lỗi server HTTP {response.StatusCode}");
            }
            return (true, string.Empty);
        }
        catch (Exception ex)
        {
            return (false, IocResponse.FormatExceptionError(ex, "Lỗi đồng bộ thông báo"));
        }
    }

    /// <summary>
    /// Gửi thông báo tương tác (SMS + Đồng bộ bảng thông báo người nhận qua ADM023_I10) khi người dùng thao tác trên báo cáo
    /// </summary>
    public async Task PushReportInteractionNotificationAsync(AuthSession session, IEnumerable<string> inputGrantIds, int targetState, string note = "")
    {
        if (session == null || !session.IsAuthenticated) return;
        try
        {
            var validIds = inputGrantIds
                .Where(id => !string.IsNullOrWhiteSpace(id) && long.TryParse(id, out _))
                .Select(long.Parse)
                .Distinct()
                .ToArray();

            if (validIds.Length > 0)
            {
                using var client = IocHttp.CreateClient(TimeSpan.FromSeconds(15));
                client.DefaultRequestHeaders.Add("Cookie", session.CookieString);
                client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/153.0.0.0 Safari/537.36");
                client.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");

                // 1. Gửi qua dịch vụ /sendSms của IOC
                try
                {
                    var smsUrl = session.ApiUrl.Replace("/RestService", "/sendSms");
                    var smsObj = new
                    {
                        TYPE = 2,
                        DATA = new
                        {
                            ARR_INPUT_GRANT_ID = validIds,
                            STATE = targetState
                        }
                    };
                    var smsJson = JsonSerializer.Serialize(smsObj);
                    using var smsContent = new StringContent(smsJson, Encoding.UTF8, "application/x-www-form-urlencoded");
                    using var response = await client.PostAsync(smsUrl, smsContent);
                }
                catch { }

                // 2. Kích hoạt ADM023_I10 để đồng bộ dữ liệu vào bảng thông báo
                try
                {
                    await SyncNotificationsAsync(session);
                }
                catch { }
            }
        }
        catch { }
    }

    /// <summary>
    /// Đánh dấu đã đọc danh sách thông báo theo MSG_ID qua ADM023_U07 (MSG_STATUS = 2, không xóa khỏi DB)
    /// </summary>
    public virtual async Task<(int UpdatedCount, string ErrorMessage)> MarkNotificationsAsReadAsync(
        AuthSession session,
        IEnumerable<string> msgIds)
    {
        if (!session.IsAuthenticated) return (0, "Chưa xác thực phiên đăng nhập");
        var idList = msgIds.Where(id => !string.IsNullOrWhiteSpace(id)).ToList();
        if (idList.Count == 0) return (0, string.Empty);

        var user = string.IsNullOrWhiteSpace(session.UserId) ? "221849" : session.UserId;
        var tenant = string.IsNullOrWhiteSpace(session.TenantId) ? "85" : session.TenantId;

        // Chuỗi danh sách ID phân tách bằng dấu phẩy theo chuẩn IOC: ,id1,id2,id3,
        var idsString = "," + string.Join(",", idList) + ",";

        var options = new List<QueryOption>
        {
            new() { Type = "[I]", Value = user },
            new() { Type = "[I]", Value = tenant },
            new() { Type = "[S]", Value = idsString }
        };

        var payload = new RestServicePayload
        {
            Func = "executeSQL",
            Params = new List<object?> { "", "ADM023_U07" },
            Options = options,
            Fcode = "ADM023",
            Uuid = session.Uuid
        };

        try
        {
            using var client = IocHttp.CreateClient(TimeSpan.FromSeconds(15));
            client.DefaultRequestHeaders.Add("Cookie", session.CookieString);
            client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");

            var jsonBody = JsonSerializer.Serialize(payload);
            using var content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

            using var response = await client.PostAsync(session.ApiUrl, content);
            if (!response.IsSuccessStatusCode)
            {
                return (0, $"Lỗi server HTTP {response.StatusCode}");
            }

            var respText = await response.Content.ReadAsStringAsync();
            int updated = idList.Count;
            try
            {
                using var doc = JsonDocument.Parse(respText);
                if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("result", out var resProp))
                {
                    if (resProp.ValueKind == JsonValueKind.Number && resProp.TryGetInt32(out var cnt))
                    {
                        updated = cnt;
                    }
                    else if (resProp.ValueKind == JsonValueKind.String && int.TryParse(resProp.GetString(), out var cntParsed))
                    {
                        updated = cntParsed;
                    }
                }
                else if (doc.RootElement.ValueKind == JsonValueKind.Number && doc.RootElement.TryGetInt32(out var directCnt))
                {
                    updated = directCnt;
                }
            }
            catch { }

            return (updated, string.Empty);
        }
        catch (Exception ex)
        {
            return (0, IocResponse.FormatExceptionError(ex, "Lỗi đánh dấu đã đọc thông báo"));
        }
    }

    /// <summary>
    /// Xóa / Đánh dấu đã đọc danh sách thông báo theo MSG_ID qua ADM023_U11
    /// </summary>
    public virtual async Task<(int DeletedCount, string ErrorMessage)> DeleteNotificationsAsync(
        AuthSession session,
        IEnumerable<string> msgIds)
    {
        if (!session.IsAuthenticated) return (0, "Chưa xác thực phiên đăng nhập");
        var idList = msgIds.Where(id => !string.IsNullOrWhiteSpace(id)).ToList();
        if (idList.Count == 0) return (0, string.Empty);

        var user = string.IsNullOrWhiteSpace(session.UserId) ? "221849" : session.UserId;
        var tenant = string.IsNullOrWhiteSpace(session.TenantId) ? "85" : session.TenantId;

        // Chuỗi danh sách ID phân tách bằng dấu phẩy theo chuẩn IOC: ,id1,id2,id3,
        var idsString = "," + string.Join(",", idList) + ",";

        var options = new List<QueryOption>
        {
            new() { Type = "[I]", Value = user },
            new() { Type = "[I]", Value = tenant },
            new() { Type = "[S]", Value = idsString }
        };

        var payload = new RestServicePayload
        {
            Func = "executeSQL",
            Params = new List<object?> { "", "ADM023_U11" },
            Options = options,
            Fcode = "ADM023",
            Uuid = session.Uuid
        };

        try
        {
            using var client = IocHttp.CreateClient(TimeSpan.FromSeconds(15));
            client.DefaultRequestHeaders.Add("Cookie", session.CookieString);
            client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");

            var jsonBody = JsonSerializer.Serialize(payload);
            using var content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

            using var response = await client.PostAsync(session.ApiUrl, content);
            if (!response.IsSuccessStatusCode)
            {
                return (0, $"Lỗi server HTTP {response.StatusCode}");
            }

            var respText = await response.Content.ReadAsStringAsync();
            int deleted = -1;
            try
            {
                using var doc = JsonDocument.Parse(respText);
                if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("result", out var resProp))
                {
                    if (resProp.ValueKind == JsonValueKind.Number && resProp.TryGetInt32(out var cnt))
                    {
                        deleted = cnt;
                    }
                    else if (resProp.ValueKind == JsonValueKind.String && int.TryParse(resProp.GetString(), out var cntParsed))
                    {
                        deleted = cntParsed;
                    }
                }
                else if (doc.RootElement.ValueKind == JsonValueKind.Number && doc.RootElement.TryGetInt32(out var directCnt))
                {
                    deleted = directCnt;
                }
            }
            catch { }

            if (deleted < 0 || deleted > idList.Count)
                return (0, "Máy chủ chưa xác nhận số thông báo đã xóa.");
            return (deleted, string.Empty);
        }
        catch (Exception ex)
        {
            return (0, IocResponse.FormatExceptionError(ex, "Lỗi xóa thông báo"));
        }
    }

    /// <summary>
    /// Lấy danh sách chi tiết thông báo từ ADM023_S05
    /// readType: "1" = Chưa đọc (mặc định), "0" = Tất cả, "2" = Đã đọc
    /// </summary>
    public virtual async Task<(List<NotificationItem> Items, int UnreadCount, string ErrorMessage)> FetchNotificationsAsync(
        AuthSession session,
        string readType = "1",
        string dateFrom = "",
        string dateTo = "",
        string orgFilter = "-1",
        string userFilter = "-1")
    {
        var result = new List<NotificationItem>();
        if (!session.IsAuthenticated) return (result, 0, "Chưa xác thực phiên đăng nhập");

        var today = DateTime.Today;
        if (string.IsNullOrWhiteSpace(dateFrom)) dateFrom = NotificationRetention.ListStart(today);

        if (string.IsNullOrWhiteSpace(dateTo))
        {
            dateTo = NotificationRetention.Format(today);
        }
        if (string.IsNullOrWhiteSpace(readType) || readType == "-1")
        {
            readType = "1";
        }
        if (string.IsNullOrWhiteSpace(orgFilter))
        {
            orgFilter = "-1";
        }
        if (string.IsNullOrWhiteSpace(userFilter))
        {
            userFilter = "-1";
        }

        var org = string.IsNullOrWhiteSpace(session.OrgId) ? "3105323" : session.OrgId;
        var user = string.IsNullOrWhiteSpace(session.UserId) ? "221849" : session.UserId;
        var tenant = string.IsNullOrWhiteSpace(session.TenantId) ? "85" : session.TenantId;

        var options = new List<QueryOption>
        {
            new() { Name = "[0]", Value = org },
            new() { Name = "[1]", Value = tenant },
            new() { Name = "[2]", Value = user },
            new() { Name = "[3]", Value = "-1" },
            new() { Name = "[4]", Value = "-1" },
            new() { Name = "[5]", Value = orgFilter },
            new() { Name = "[6]", Value = "-1" },
            new() { Name = "[7]", Value = dateFrom },
            new() { Name = "[8]", Value = dateTo },
            new() { Name = "[9]", Value = userFilter == "-1" ? user : userFilter },
            new() { Name = "[10]", Value = readType },
            new() { Name = "[11]", Value = readType },
            new() { Name = "[12]", Value = tenant },
            new() { Name = "[13]", Value = user },
            new() { Name = "[14]", Value = tenant },
            new() { Name = "[15]", Value = user }
        };

        var payload = new RestServicePayload
        {
            Func = "ajaxExecuteQueryO",
            Params = new List<object?> { "", "ADM023_S05", null },
            Options = options,
            Fcode = "ADM023",
            Uuid = session.Uuid
        };

        try
        {
            var jsonElements = await IocResponse.ExecuteRestServiceQueryAsync(session, payload);
            int unread = 0;
            foreach (var elem in jsonElements)
            {
                try
                {
                    var item = JsonSerializer.Deserialize<NotificationItem>(elem.GetRawText());
                    if (item != null && !string.IsNullOrWhiteSpace(item.MsgIdString))
                    {
                        result.Add(item);
                        if (item.IsUnread) unread++;
                    }
                }
                catch { }
            }
            return (result, unread, string.Empty);
        }
        catch (Exception ex)
        {
            return (result, 0, IocResponse.FormatExceptionError(ex, "Lỗi tải thông báo"));
        }
    }

    /// <summary>
    /// Maintenance-only query: include older history so read items outside the two-year
    /// display window can also be removed. Never load this history into the visible list.
    /// </summary>
    public async Task<(int DeletedCount, string ErrorMessage)> CleanupReadNotificationsAsync(
        AuthSession session, Func<bool> isCurrentSession, DateTime? currentDate = null)
    {
        if (!session.IsAuthenticated || !isCurrentSession()) return (0, "");
        if (string.IsNullOrWhiteSpace(session.UserId) || string.IsNullOrWhiteSpace(session.TenantId))
            return (0, "Thiếu thông tin người dùng để dọn thông báo.");
        var today = (currentDate ?? DateTime.Today).Date;
        var (items, _, error) = await FetchNotificationsAsync(session, readType: "2",
            dateFrom: "01/01/1990", dateTo: NotificationRetention.Format(today.AddYears(-1).AddDays(-1)));
        if (!isCurrentSession()) return (0, "");
        if (!string.IsNullOrEmpty(error)) return (0, error);
        var ids = items.GroupBy(item => item.MsgIdString)
            .Where(group => group.All(item => NotificationRetention.ShouldDelete(item, today)))
            .Select(group => group.Key).ToArray();
        int total = 0;
        foreach (var batch in ids.Chunk(100))
        {
            if (!isCurrentSession()) break;
            var (deleted, deleteError) = await DeleteNotificationsAsync(session, batch);
            total += deleted;
            if (!string.IsNullOrEmpty(deleteError)) return (total, deleteError);
            if (deleted != batch.Length) return (total, "Máy chủ chưa xóa đủ thông báo cũ; sẽ thử lại ở lần đăng nhập sau.");
        }
        return (total, "");
    }

    #endregion
}
