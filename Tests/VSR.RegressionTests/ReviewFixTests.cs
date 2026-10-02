using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using VSR.Helpers;
using VSR.Models;
using VSR.Services;
using VSR.ViewModels;

internal static class ReviewFixTests
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
    private static void Pass(string message) => Console.WriteLine("PASS: " + message);
    private static AuthSession Session() => new() { CookieString = "synthetic-test-cookie", Uuid = Guid.NewGuid().ToString() };
    private static NotificationItem Notice(string id, object? obj = null, string name = "Report", string status = "1", string hour = "10:00:00") => new()
    {
        MsgId = id, ObjId = obj, ObjName = name, OrgName = "Test unit", TimeName = "Quý 1/2026",
        MsgStatus = status, SndDt = "29/09/2026", SndHour = hour
    };

    public static async Task RunAsync()
    {
        ValueRoundTrip();
        SaveResponses();
        HttpFailures();
        Credentials();
        NotificationKeys();
        SelectAll();
        await NotificationRaces();
        await HistoryCache();
        await CookieIsolation();
        await RejectUntrustedTls();
    }

    private static void ValueRoundTrip()
    {
        var column = new ColumnHeaderInfo { DataType = "String" };
        foreach (var raw in new[] { "1.234", "123,456", "-", "00123", "  text\nnext line  ", " ", "null", "" })
        {
            var saved = ReportValueCodec.ForSave(column, raw);
            using var json = JsonDocument.Parse(JsonSerializer.Serialize(new { FN01 = saved }));
            var loaded = ReportValueCodec.ForDisplay(column, ReportValueCodec.Read(json.RootElement, "FN01", column));
            Check(loaded == raw, "String roundtrip changed: " + raw);
        }
        column.DataType = "Real";
        Check(ReportValueCodec.ForSave(column, "1.234") == "1234", "Numeric grouping changed");
        Check(ReportValueCodec.ForSave(column, "123,456") == "123.456", "Numeric decimal changed");
        Check(ReportValueCodec.ForSave(column, "-") == "", "Numeric empty marker changed");
        Pass("String values roundtrip unchanged; numeric conversion preserved");
    }

    private static void SaveResponses()
    {
        foreach (var code in new object[] { "1", 1, 1.0m })
        {
            var body = new { MSG_CODE = code, MSG_TEXT = "OK" };
            Check(IocSaveResponse.Parse(JsonSerializer.Serialize(new { result = body })).Success, "Object success rejected");
            Check(IocSaveResponse.Parse(JsonSerializer.Serialize(new { result = JsonSerializer.Serialize(body) })).Success, "Encoded success rejected");
        }
        foreach (var json in new[] { "{}", "null", "[]", "{\"result\":1}", "{\"result\":\"error 1\"}", "{\"result\":{\"MSG_CODE\":11}}", "{\"result\":{\"MSG_CODE\":0,\"MSG_TEXT\":\"error 1\"}}", "{broken", "{\"result\":null}" })
            Check(!IocSaveResponse.Parse(json).Success, "Unconfirmed response accepted: " + json);
        Pass("Only an explicit valid MSG_CODE=1 confirms saving");
    }

    private static void HttpFailures()
    {
        foreach (var status in new[] { 401, 403, 500, 502, 503, 302 })
        {
            using var response = new HttpResponseMessage((HttpStatusCode)status);
            bool thrown = false;
            try { IocHttp.EnsureQuerySuccess(response); }
            catch (HttpRequestException ex) { thrown = ex.StatusCode == (HttpStatusCode)status; }
            Check(thrown, "HTTP error swallowed: " + status);
        }
        using var success = new HttpResponseMessage(HttpStatusCode.OK);
        IocHttp.EnsureQuerySuccess(success);
        Pass("HTTP authentication, server and redirect failures cannot become empty results");
    }

    private static void Credentials()
    {
        const string secret = "synthetic password 123!";
        var legacy = JsonSerializer.Serialize(new { Username = "test", Password = secret, AutoLogin = true });
        var (accounts, migrate) = CredentialFileCodec.Deserialize(legacy);
        Check(migrate && accounts.Single().Password == secret, "Legacy account not loaded");
        var protectedJson = CredentialFileCodec.Serialize(accounts);
        Check(!protectedJson.Contains(secret) && !protectedJson.Contains("\"Password\":"), "Plain password persisted");
        var (restored, again) = CredentialFileCodec.Deserialize(protectedJson);
        Check(!again && restored.Single().Password == secret, "DPAPI roundtrip failed");
        var (damaged, _) = CredentialFileCodec.Deserialize("[{\"Username\":\"test\",\"ProtectedPassword\":\"broken\",\"AutoLogin\":true}]");
        Check(damaged.Single().Password == "" && !damaged.Single().AutoLogin && damaged.Single().ProtectedPassword == "broken", "Unrecoverable credential not retained safely");
        Pass("Legacy passwords migrate to current-user DPAPI without plaintext or credential loss");
    }

    private static void NotificationKeys()
    {
        var a = Notice("1", "", "Report A");
        var b = Notice("2", " ", "Report B");
        Check(NotificationIdentity.OlderUnreadIds(new[] { a, b }).Count == 0, "Empty IDs merged unrelated reports");
        var older = Notice("3", "123.0", hour: "09:00:00");
        var newer = Notice("4", 123, status: "2");
        Check(NotificationIdentity.OlderUnreadIds(new[] { older, newer }).SetEquals(new[] { "3" }), "Numeric ID normalization/newer read notification failed");
        newer.TimeName = "Quý 2/2026";
        Check(NotificationIdentity.OlderUnreadIds(new[] { older, newer }).Count == 0, "Different periods merged");
        Pass("Notification identity separates reports and periods, normalizes numeric IDs");
    }

    private static void SelectAll()
    {
        var vm = new MainViewModel();
        var reports = Enumerable.Range(0, 2000).Select(i => new ReportItem { ObjName = "Group " + i % 20, ObjId = i.ToString(), Category = ReportCategoryType.Input }).ToList();
        typeof(MainViewModel).GetField("_allReports", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(vm, reports);
        vm.ApplyFilter();
        int notifications = 0;
        vm.ReportList.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.ReportList.SelectedInputReportsCount)) notifications++; };
        vm.ReportList.IsAllSelected = true;
        Check(vm.ReportList.GetAllSelectedReports().Count == 2000 && vm.ReportList.SelectedInputReportsCount == 2000 && vm.ReportList.IsAllSelected == true, "Select all lost children");
        Check(notifications == 1, "Select all recalculated counters repeatedly");
        vm.ReportList.IsAllSelected = false;
        Check(vm.ReportList.SelectedInputReportsCount == 0 && vm.ReportList.IsAllSelected == false && notifications == 2, "Deselect all failed");
        Pass("Selecting/deselecting 2000 reports updates counters once per batch");
    }

    private static async Task NotificationRaces()
    {
        var delayed = new TaskCompletionSource<(List<NotificationItem>, int, string)>();
        var service = new FakeNotifications { Fetch = filter => filter == "1" ? delayed.Task : Task.FromResult((new List<NotificationItem> { Notice("read", status: "2") }, 0, "")) };
        var vm = new MainViewModel(service) { Session = Session() };
        vm.NotificationCenter.UnreadNotificationCount = 7;
        var oldRequest = vm.NotificationCenter.LoadNotificationsListAsync();
        vm.NotificationCenter.SelectedNotificationFilterIndex = 1;
        Check(vm.NotificationCenter.Notifications.Single().MsgIdString == "read" && vm.NotificationCenter.UnreadNotificationCount == 7, "Read tab reset unread badge");
        delayed.SetResult((new List<NotificationItem> { Notice("stale") }, 1, ""));
        await oldRequest;
        Check(vm.NotificationCenter.Notifications.Single().MsgIdString == "read", "Old unread request replaced read tab");
        var afterLogout = new TaskCompletionSource<(List<NotificationItem>, int, string)>();
        service.Fetch = _ => afterLogout.Task;
        var pending = vm.NotificationCenter.LoadNotificationsListAsync();
        vm.Session = null;
        vm.NotificationCenter.Notifications.Clear();
        afterLogout.SetResult((new List<NotificationItem> { Notice("private-old-account", status: "2") }, 0, ""));
        await pending;
        Check(vm.NotificationCenter.Notifications.Count == 0 && !vm.NotificationCenter.IsLoadingNotifications, "Request repopulated previous session data");
        Pass("Fast filter changes preserve newest list/badge; session changes reject stale data");
    }

    private static async Task HistoryCache()
    {
        var now = DateTimeOffset.UtcNow;
        var cache = new NotificationReadCache(() => now);
        int calls = 0;
        var session = new object();
        var pending = new TaskCompletionSource<(List<NotificationItem>, string)>();
        Task<(List<NotificationItem>, string)> Fetch() { calls++; return pending.Task; }
        var one = cache.GetAsync(session, Fetch);
        var two = cache.GetAsync(session, Fetch);
        pending.SetResult((new List<NotificationItem>(), ""));
        await Task.WhenAll(one, two);
        await cache.GetAsync(session, Fetch);
        Check(calls == 1, "Concurrent/cached history repeated requests");
        now = now.AddMinutes(2);
        await cache.GetAsync(session, Fetch);
        Check(calls == 2, "Expired cache was retained");
        await cache.GetAsync(new object(), Fetch);
        Check(calls == 3, "Cache crossed sessions");
        cache.Invalidate();
        await cache.GetAsync(session, Fetch);
        Check(calls == 4, "Cache mutation invalidation failed");
        Pass("Read history shares in-flight requests, expires and isolates sessions");
    }

    private static async Task CookieIsolation()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var url = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/";
        var received = new List<string>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var server = Task.Run(async () =>
        {
            for (int i = 0; i < 3; i++)
            {
                using var socket = await listener.AcceptTcpClientAsync(timeout.Token);
                using var stream = socket.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
                string cookie = "";
                while (await reader.ReadLineAsync(timeout.Token) is { Length: > 0 } line)
                    if (line.StartsWith("Cookie:", StringComparison.OrdinalIgnoreCase)) cookie = line;
                received.Add(cookie);
                await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\nSet-Cookie: poison=server\r\n\r\nOK"), timeout.Token);
            }
        });
        foreach (var cookie in new[] { "user=A", "user=B", "" })
        {
            using var client = IocHttp.CreateClient(TimeSpan.FromSeconds(5));
            if (cookie.Length > 0) client.DefaultRequestHeaders.Add("Cookie", cookie);
            using var response = await client.GetAsync(url, timeout.Token);
            response.EnsureSuccessStatusCode();
        }
        await server;
        Check(received[0].Contains("user=A") && received[1].Contains("user=B") && received[2] == "" && received.All(c => !c.Contains("poison")), "Pooled handler leaked cookies");
        Pass("Pooled HTTP transport does not share request/server cookies between accounts");
    }

    private static async Task RejectUntrustedTls()
    {
        using var key = System.Security.Cryptography.RSA.Create(2048);
        var request = new System.Security.Cryptography.X509Certificates.CertificateRequest("CN=localhost", key,
            System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1);
        using var generated = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1));
        // Schannel needs an imported private key for the loopback TLS server.
        using var certificate = System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadPkcs12(
            generated.Export(System.Security.Cryptography.X509Certificates.X509ContentType.Pfx), null);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var server = Task.Run(async () =>
        {
            using var socket = await listener.AcceptTcpClientAsync(timeout.Token);
            using var tls = new System.Net.Security.SslStream(socket.GetStream());
            try
            {
                await tls.AuthenticateAsServerAsync(new System.Net.Security.SslServerAuthenticationOptions { ServerCertificate = certificate }, timeout.Token);
            }
            catch (Exception ex) when (ex is System.Security.Authentication.AuthenticationException or IOException) { }
        });
        using var client = IocHttp.CreateClient(TimeSpan.FromSeconds(5));
        bool rejected = false;
        try { using var response = await client.GetAsync($"https://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/", timeout.Token); }
        catch (HttpRequestException ex) { rejected = ex.InnerException is System.Security.Authentication.AuthenticationException; }
        await server;
        Check(rejected, "Expected certificate validation to reject the loopback server");
        Pass("Untrusted HTTPS certificate is rejected by the pooled transport");
    }

    private sealed class FakeNotifications : NotificationService
    {
        public Func<string, Task<(List<NotificationItem>, int, string)>> Fetch { get; set; } = _ => Task.FromResult((new List<NotificationItem>(), 0, ""));
        public override Task<(List<NotificationItem> Items, int UnreadCount, string ErrorMessage)> FetchNotificationsAsync(AuthSession session, string readType = "1", string dateFrom = "01/01/1990", string dateTo = "", string orgFilter = "-1", string userFilter = "-1") => Fetch(readType);
        public override Task<int> FetchUnreadNotificationCountAsync(AuthSession session) => Task.FromResult(7);
    }
}
