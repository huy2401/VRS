using VSR.Models;
using VSR.Services;
using VSR.ViewModels;

internal static class NotificationInteractionTests
{
    public static async Task RunAsync()
    {
        var session = new AuthSession { CookieString = "fake", Uuid = "fake" };
        var service = new Fake();
        var center = new NotificationCenterViewModel(service, () => session);
        var notice = Notice("1", "đã giao", "R");
        center.Notifications.Add(notice);
        center.UnreadNotificationCount = 2;
        await center.MarkNotificationAsReadAsync(notice);
        Check(service.Fetches == 0 && center.Notifications.Count == 0 && center.UnreadNotificationCount == 1,
            "Dismiss reloaded notifications or failed to update local badge");
        service.Error = "offline";
        center.Notifications.Add(Notice("2", "đã giao", "R"));
        await center.MarkNotificationAsReadAsync(center.Notifications[0]);
        Check(center.Notifications.Count == 1, "Failed dismiss removed local notification");
        Console.WriteLine("PASS: Dismiss updates cache without fetching and preserves notices on failure");

        service = new Fake();
        center = new NotificationCenterViewModel(service, () => session);
        service.Items.Add(Notice("3", "đã giao", "old"));
        service.Items.Add(Notice("4", "đã trình", "current"));
        center.ReportSnapshotLoader = (_, tab) => Task.FromResult((
            tab == 1 ? new List<ReportItem> { new() { ObjId = "current", TimeName = "Quý 1/2026", Category = ReportCategoryType.Submit } }
                     : new List<ReportItem>(), ""));
        await center.LoadNotificationsListAsync();
        Check(service.Marked.Contains("3") && !service.Marked.Contains("4"), "Obsolete assignment retained or current submission removed");
        Console.WriteLine("PASS: Report reconciliation reads obsolete assignment and retains current submission");

        await WebSubmissionCleanupAsync(session);

        service = new Fake();
        center = new NotificationCenterViewModel(service, () => session);
        service.Items.Add(Notice("5", "đã giao", "R"));
        center.ReportSnapshotLoader = (_, _) => Task.FromResult((new List<ReportItem>(), "HTTP 500"));
        await center.LoadNotificationsListAsync();
        Check(service.Marked.Count == 0, "Failed report load marked notification read");
        Console.WriteLine("PASS: Failed report query cannot classify a notification as obsolete");

        // Report interactions find unread notices even while the visible list is empty/read.
        await center.MarkNotificationsAsReadForReportsAsync(new[] { new ReportItem { ObjId = "R", TimeName = "Quý 1/2026" } });
        Check(service.Marked.Contains("5"), "Report interaction depended on visible notification filter");
        Console.WriteLine("PASS: Report interactions mark related unread notices independently of visible list");

        service = new Fake();
        center = new NotificationCenterViewModel(service, () => session);
        var submitted = Notice("20", "đã trình", "quarterly");
        submitted.TimeName = "Quý 3/2026";
        submitted.OrgName = "Sở Tài Chính";
        submitted.SndHour = "09:10:43";
        var approved = Notice("21", "đã được duyệt", "quarterly");
        approved.TimeName = submitted.TimeName;
        approved.OrgName = "Tỉnh Hà Tĩnh";
        approved.SndHour = "17:08:58";
        service.Items.AddRange(new[] { submitted, approved });
        await center.LoadNotificationsListAsync();
        Check(service.Marked.SetEquals(new[] { "20" }) && center.Notifications.Single().MsgIdString == "21",
            "Submission and approval from different senders did not retain only latest report notification");
        var main = new MainViewModel { Session = session };
        main.NotificationCenter.Notifications.Add(submitted);
        submitted.MsgStatus = "1";
        main.NotificationCenter.Notifications.Add(approved);
        Check(main.TrackingNotificationCount == 1 && main.SubmitNotificationCount == 0,
            "Badges counted the old report notification before server reconciliation");
        var incomingA = Notice("30", "đã gửi", "quarterly");
        var incomingB = Notice("31", "đã gửi", "quarterly");
        incomingB.OrgName = "Đơn vị B";
        incomingA.InputGrantId = "100";
        incomingB.InputGrantId = "200";
        incomingB.ObjId = "different-object-id";
        Check(VSR.Helpers.NotificationIdentity.OlderUnreadIds(new[] { incomingA, incomingB }).SetEquals(new[] { "30" }),
            "Same report name/period was split by sender or grant/object ID");
        incomingB.TimeName = "Quý 2/2026";
        Check(VSR.Helpers.NotificationIdentity.OlderUnreadIds(new[] { incomingA, incomingB }).Count == 0,
            "Different report periods were merged");
        Console.WriteLine("PASS: Latest report notification is grouped only by name and period, regardless of sender or IDs");
    }

    private static async Task WebSubmissionCleanupAsync(AuthSession session)
    {
        var service = new Fake { ReturnedMarkCount = 0 };
        var reports = new List<ReportItem>();
        for (var i = 1; i <= 10; i++)
        {
            // IOC exposes the original event alongside the report's current state.
            // A user has sent these reports through the web without reading the notices.
            var notice = System.Text.Json.JsonSerializer.Deserialize<NotificationItem>(
                $$"""{"MSG_ID":{{100 + i}},"OBJ_ID":{{i}},"INPUT_GRANT_ID":{{1000 + i}},"OBJ_NAME":"Báo cáo {{i}}","TIME_NAME":"Quý 3/2026","ACTION_NAME":"đã được trình","ACTION":2,"STATE_ID":{{(i % 2 == 0 ? 4 : 3)}},"MSG_STATUS":1}""")!;
            service.Items.Add(notice);
            reports.Add(new ReportItem { ObjId = i.ToString(), InputGrantId = (1000 + i).ToString(),
                ObjName = notice.ObjName!, TimeName = notice.TimeName!, Category = ReportCategoryType.Tracking });
            Check(notice.GetTargetCategoryIndex(session) == 1, "Current report state redirected an old submission notice away from Submit");
        }
        var numericOnly = new NotificationItem { Action = 2, StateId = 4 };
        Check(numericOnly.GetTargetCategoryIndex(session) == 1, "ACTION fallback was overridden by current STATE_ID");
        var current = Notice("200", "đã trình", "still-waiting");
        current.StateId = 2;
        current.Action = 2;
        service.Items.Add(current);
        var center = new NotificationCenterViewModel(service, () => session)
        {
            ReportSnapshotLoader = (_, tab) => Task.FromResult((tab == 1
                ? new List<ReportItem> { new() { ObjId = "still-waiting", TimeName = current.TimeName!, Category = ReportCategoryType.Submit } }
                : reports, ""))
        };
        await center.InitializeForLoginAsync();
        Check(service.Marked.SetEquals(Enumerable.Range(101, 10).Select(i => i.ToString()))
            && center.UnreadNotificationCount == 1 && center.Notifications.Single().MsgIdString == "200",
            "Login failed to clear ten old web-submitted notices or removed the current submission");
        await center.RefreshNotificationCountAsync();
        Check(center.UnreadNotificationCount == 1 && service.Items.Count(n => n.IsUnread) == 1,
            "Server badge restored obsolete notices after cleanup");
        Console.WriteLine("PASS: Login clears ten web-submitted notices despite newer STATE_ID and ambiguous update count");

        service.PersistMark = false;
        service.Items[0].MsgStatus = "1";
        await center.LoadNotificationsListAsync();
        Check(center.UnreadNotificationCount == 2 && center.Notifications.Any(n => n.MsgIdString == "101")
            && center.NotificationStatusMessage.Contains("Chưa dọn"), "An unpersisted server write was silently hidden locally");
        service.Error = "offline";
        await center.LoadNotificationsListAsync();
        Check(center.UnreadNotificationCount == 2 && center.NotificationStatusMessage.Contains("offline"),
            "Cleanup write errors were hidden by the successful load message");
        Console.WriteLine("PASS: Cleanup verifies server persistence and preserves notices with a visible error on failure");

        var pendingCount = new TaskCompletionSource<int>();
        service.CountLoader = () => pendingCount.Task;
        var staleCount = center.RefreshNotificationCountAsync();
        service.CountLoader = null;
        service.Error = "";
        service.PersistMark = true;
        await center.LoadNotificationsListAsync();
        pendingCount.SetResult(11);
        await staleCount;
        Check(center.UnreadNotificationCount == 1, "A pre-cleanup count request overwrote the verified badge");
        Console.WriteLine("PASS: Late pre-cleanup count cannot overwrite the verified unread badge");

        foreach (var response in new[] { "{\"error_code\":2}", "<html>login.jsp</html>", "null", "{\"result\":-1}" })
        {
            await using var server = new OrganizationServiceTests.LocalRestServer(200, response);
            var httpSession = new AuthSession { CookieString = "fake", Uuid = "fake", ApiUrl = server.Url };
            var (_, error) = await new NotificationService().MarkNotificationsAsReadAsync(httpSession, new[] { "101" });
            Check(error.Length > 0, "HTTP 200 error/invalid response was accepted as a successful notification update");
        }
        Console.WriteLine("PASS: Real notification write rejects HTTP 200 session errors and invalid update responses");
    }
    private static NotificationItem Notice(string id, string action, string obj) => new()
    {
        MsgId = id, ObjId = obj, ObjName = obj, MsgStatus = "1", ActionName = action,
        TimeName = "Quý 1/2026", OrgName = "Đơn vị A", SndDt = "30/09/2026"
    };
    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
    private sealed class Fake : NotificationService
    {
        public List<NotificationItem> Items = new();
        public HashSet<string> Marked = new();
        public int Fetches;
        public string Error = "";
        public int? ReturnedMarkCount;
        public bool PersistMark = true;
        public Func<Task<int>>? CountLoader;
        public override Task<(List<NotificationItem> Items, int UnreadCount, string ErrorMessage)> FetchNotificationsAsync(
            AuthSession session, string readType = "1", string dateFrom = "", string dateTo = "", string orgFilter = "-1", string userFilter = "-1")
        {
            Fetches++;
            return Task.FromResult((Items.Where(n => readType == "1" ? n.IsUnread : !n.IsUnread).ToList(), Items.Count(n => n.IsUnread), ""));
        }
        public override Task<(int UpdatedCount, string ErrorMessage)> MarkNotificationsAsReadAsync(AuthSession session, IEnumerable<string> ids)
        {
            var list = ids.ToList();
            if (Error != "") return Task.FromResult((0, Error));
            Marked.UnionWith(list);
            if (PersistMark)
                foreach (var n in Items.Where(n => list.Contains(n.MsgIdString))) n.MsgStatus = "2";
            return Task.FromResult((ReturnedMarkCount ?? list.Count, ""));
        }
        public override Task<int> FetchUnreadNotificationCountAsync(AuthSession session) => CountLoader?.Invoke() ?? Task.FromResult(Items.Count(n => n.IsUnread));
        public override Task<(bool Success, string ErrorMessage)> SyncNotificationsAsync(AuthSession session) => Task.FromResult((true, ""));
    }
}
