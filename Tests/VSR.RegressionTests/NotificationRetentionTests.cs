using VSR.Helpers;
using VSR.Models;
using VSR.Services;
using VSR.ViewModels;

internal static class NotificationRetentionTests
{
    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
    private static NotificationItem Item(string id, string date, object? status = null) => new()
    { MsgId = id, SndDt = date, MsgStatus = status };
    private static AuthSession Session() => new() { CookieString = "fake", Uuid = "fake", UserId = "12", TenantId = "85" };

    public static async Task RunAsync()
    {
        var today = new DateTime(2026, 9, 29);
        Check(NotificationRetention.ListStart(today) == "29/09/2024", "Two-year rolling window changed");
        Check(NotificationRetention.ListStart(new DateTime(2024, 2, 29)) == "28/02/2022", "Leap-year window failed");
        Check(NotificationRetention.ShouldDelete(Item("1", "28/09/2025", 2), today), "Old read item retained");
        foreach (var item in new[] { Item("2", "29/09/2025", 2), Item("3", "28/09/2024", 1),
            Item("4", "28/09/2024"), Item("5", "bad-date", 2), Item("6", "01/01/2030", 2), Item("", "01/01/2020", 2) })
            Check(!NotificationRetention.ShouldDelete(item, today), "Unsafe or recent item selected for deletion");
        Console.WriteLine("PASS: Notification retention uses calendar years and protects unread, boundary and unknown-date/status items");

        var fake = new Fake();
        fake.Items.AddRange(Enumerable.Range(1, 205).Select(i => Item(i.ToString(), "01/01/2020", 2)));
        fake.Items.Add(Item("1", "01/01/2020", 2));
        fake.Items.Add(Item("300", "01/01/2020", 1));
        var (deleted, error) = await fake.CleanupReadNotificationsAsync(Session(), () => true, today);
        Check(deleted == 205 && error == "" && fake.Batches.Select(b => b.Length).SequenceEqual(new[] { 100, 100, 5 }), "Cleanup batches/deduplication failed");
        Check(fake.From == "01/01/1990" && fake.To == "28/09/2025" && fake.ReadType == "2", "Cleanup failed to query old read history");
        Console.WriteLine("PASS: Login cleanup includes history older than two years and deletes only eligible IDs in bounded batches");

        fake = new Fake();
        fake.Items.Add(Item("1", "01/01/2020", 2));
        bool current = true;
        fake.OnFetch = () => current = false;
        await fake.CleanupReadNotificationsAsync(Session(), () => current, today);
        Check(fake.Batches.Count == 0, "Logout during fetch still deleted notifications");
        fake.OnFetch = null;
        fake.Error = "load failed";
        var failure = await fake.CleanupReadNotificationsAsync(Session(), () => true, today);
        Check(failure.ErrorMessage == "load failed" && fake.Batches.Count == 0, "Failed fetch triggered deletion");
        fake.Error = "";
        fake.PartialDelete = true;
        failure = await fake.CleanupReadNotificationsAsync(Session(), () => true, today);
        Check(failure.ErrorMessage.Length > 0 && fake.Batches.Count == 1, "Partial delete reported success");
        Console.WriteLine("PASS: Notification cleanup stops after logout, load errors or incomplete deletion");

        fake = new Fake();
        var session = Session();
        var vm = new NotificationCenterViewModel(fake, () => session);
        await vm.InitializeForLoginAsync();
        Check(fake.Syncs == 1 && fake.Fetches == 2, "Login did not sync, clean and load");
        Check(fake.From == "" && fake.To == "" && fake.ReadType == "1", "Visible list reused maintenance dates");
        await vm.LoadNotificationsListAsync();
        Check(fake.Fetches == 3 && fake.Syncs == 1, "Normal refresh reran login cleanup");
        Console.WriteLine("PASS: Login initializes cleanup once and normal list refresh keeps the default two-year window");

        await using var server = new OrganizationServiceTests.LocalRestServer(200, "{\"result\":[]}");
        var liveSession = Session();
        liveSession.ApiUrl = server.Url;
        var service = new NotificationService();
        var started = DateTime.Today;
        await service.FetchNotificationsAsync(liveSession);
        await service.FetchUnreadNotificationCountAsync(liveSession);
        foreach (var request in server.Requests)
        {
            using var json = System.Text.Json.JsonDocument.Parse(request.Body);
            var options = json.RootElement.GetProperty("options").EnumerateArray()
                .ToDictionary(o => o.GetProperty("name").GetString()!, o => o.GetProperty("value").GetString());
            Check(options["[7]"] == NotificationRetention.ListStart(started)
                && options["[8]"] == NotificationRetention.Format(started), "List/badge query did not use two-year dates");
        }
        Check(server.Requests.Count == 2, "List/badge did not both query scoped notifications");
        Console.WriteLine("PASS: Real notification list and unread badge payloads both use the rolling two-year window");

        var markFake = new Fake();
        var markSession = Session();
        var center = new NotificationCenterViewModel(markFake, () => markSession);
        var correctionReport = new ReportItem
        {
            ObjId = "100",
            ObjName = "Báo cáo A",
            TimeName = "Quý 1/2026",
            OrgName = "Đơn vị A",
            Category = ReportCategoryType.Approval
        };
        center.Notifications.Add(new NotificationItem
        {
            MsgId = "11", ObjId = "100", ObjName = "Báo cáo A", TimeName = "Quý 1/2026",
            OrgName = "Đơn vị A", MsgStatus = "1", ActionName = "đã có yêu cầu đính chính"
        });
        center.Notifications.Add(new NotificationItem
        {
            MsgId = "12", ObjId = "100", ObjName = "Báo cáo A", TimeName = "Quý 1/2026",
            OrgName = "Đơn vị A", MsgStatus = "1", ActionName = "đã gửi báo cáo"
        });
        center.Notifications.Add(new NotificationItem
        {
            MsgId = "13", ObjId = "100", ObjName = "Báo cáo A", TimeName = "Quý 1/2026",
            OrgName = "Đơn vị A", MsgStatus = "1", ActionName = "đã được duyệt yêu cầu đính chính"
        });
        markFake.Items.AddRange(center.Notifications);
        await center.MarkCorrectionRequestNotificationsAsReadForReportAsync(correctionReport);
        Check(markFake.MarkedBatches.Count >= 1 && markFake.MarkedBatches[0].SequenceEqual(new[] { "11" }),
            "Correction decision marked unrelated or outcome notifications as read");
        Console.WriteLine("PASS: Correction decisions mark only the matching incoming correction-request notification as read");
    }

    private sealed class Fake : NotificationService
    {
        public List<NotificationItem> Items = new();
        public List<string[]> Batches = new();
        public List<string[]> MarkedBatches = new();
        public string From = "", To = "", ReadType = "", Error = "";
        public int Syncs, Fetches;
        public bool PartialDelete;
        public Action? OnFetch;
        public override Task<(bool Success, string ErrorMessage)> SyncNotificationsAsync(AuthSession session)
        { Syncs++; return Task.FromResult((true, "")); }
        public override Task<(List<NotificationItem> Items, int UnreadCount, string ErrorMessage)> FetchNotificationsAsync(
            AuthSession session, string readType = "1", string dateFrom = "", string dateTo = "", string orgFilter = "-1", string userFilter = "-1")
        {
            Fetches++; From = dateFrom; To = dateTo; ReadType = readType; OnFetch?.Invoke();
            return Task.FromResult((Items.ToList(), Items.Count(n => n.IsUnread), Error));
        }
        public override Task<(int DeletedCount, string ErrorMessage)> DeleteNotificationsAsync(AuthSession session, IEnumerable<string> ids)
        { var batch = ids.ToArray(); Batches.Add(batch); return Task.FromResult((PartialDelete ? 0 : batch.Length, "")); }
        public override Task<(int UpdatedCount, string ErrorMessage)> MarkNotificationsAsReadAsync(AuthSession session, IEnumerable<string> ids)
        { var batch = ids.ToArray(); MarkedBatches.Add(batch); return Task.FromResult((batch.Length, "")); }
        public override Task<int> FetchUnreadNotificationCountAsync(AuthSession session) => Task.FromResult(0);
    }
}
