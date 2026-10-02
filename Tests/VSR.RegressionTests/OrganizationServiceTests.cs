using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using VSR.Models;
using VSR.Services;

internal static class OrganizationServiceTests
{
    public static async Task RunAsync()
    {
        await UsesCurrentSession();
        await EmptyStaysEmpty();
        await FailuresAreReported();
        await InvalidInputDoesNotQuery();
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static AuthSession Session(string url) => new()
    {
        ApiUrl = url, CookieString = "session=synthetic-user", Uuid = "synthetic-uuid",
        TenantId = "85", OrgId = "123"
    };

    private static ReportItem Report(string target = "") => new()
    {
        ObjId = "456", TimeId = "202609", TargetOrgId = target, OrgName = "Fixture unit"
    };

    private static async Task UsesCurrentSession()
    {
        var rows = Enumerable.Range(1, 6).Select(i => new
        {
            TITLE = "Unit " + i, ORG_ID = 100 + i, STATUS = i, SND_DATE = "29/09/2026"
        }).ToArray();
        // IOC supports a JSON array encoded inside the result string.
        await using var server = new LocalRestServer(200, JsonSerializer.Serialize(new { result = JsonSerializer.Serialize(rows) }));
        var session = Session(server.Url);
        var service = new ReportOrganizationService();
        foreach (var target in new[] { "", "789" })
        {
            var units = await service.GetAssignedUnitsStatusAsync(session, Report(target)).WaitAsync(TimeSpan.FromSeconds(5));
            Check(units.Count == 6 && units.Select(u => u.StatusCode).SequenceEqual(Enumerable.Range(1, 6)), "Status codes changed");
            Check(units[0].StatusStr == "Đã giao" && units[3].IsApproved, "Status labels/approval mapping changed");
            Check(units[2].OrgId == "103" && units[2].Stt == 3 && units[2].SubmitDate == "29/09/2026", "Unit metadata changed");
            var request = server.Requests.Last();
            Check(request.Path == "POST /ioc/RestService HTTP/1.1" && request.Cookie == "session=synthetic-user", "Wrong endpoint/session cookie");
            using var json = JsonDocument.Parse(request.Body);
            var root = json.RootElement;
            Check(root.GetProperty("uuid").GetString() == session.Uuid && !root.TryGetProperty("access_token", out _), "Wrong authentication payload");
            Check(root.GetProperty("params")[1].GetString() == "FNC006_S200" && root.GetProperty("fcode").GetString() == "FNC006", "Wrong query");
            var options = root.GetProperty("options").EnumerateArray().ToDictionary(o => o.GetProperty("name").GetString()!, o => o.GetProperty("value").GetString());
            Check(options["[0]"] == "85" && options["[1]"] == "85" && options["[2]"] == "85", "Tenant scope changed");
            Check(options["[3]"] == ",456," && options["[5]"] == "202609", "Report/period scope changed");
            Check(options["[4]"] == (target.Length == 0 ? "123" : target), "Target organization scope changed");
        }
        Check(server.Requests.Count == 2, "Unexpected fallback query");
        Console.WriteLine("PASS: Unit status uses current RestService session and correct report/period/organization scope");
    }

    private static async Task EmptyStaysEmpty()
    {
        await using var server = new LocalRestServer(200, "{\"result\":[]}");
        var units = await new ReportOrganizationService().GetAssignedUnitsStatusAsync(Session(server.Url), Report()).WaitAsync(TimeSpan.FromSeconds(5));
        Check(units.Count == 0 && server.Requests.Count == 1, "Empty result triggered fallback or fabricated assigned units");
        Console.WriteLine("PASS: Empty internal unit list stays empty without legacy fallback or fabricated statuses");
    }

    private static async Task FailuresAreReported()
    {
        foreach (var status in new[] { 401, 403, 500, 503, 200 })
        {
            await using var server = new LocalRestServer(status, status == 200 ? "invalid-json" : "server failure");
            Exception? failure = null;
            try
            {
                await new ReportOrganizationService().GetAssignedUnitsStatusAsync(Session(server.Url), Report()).WaitAsync(TimeSpan.FromSeconds(5));
            }
            catch (Exception ex) { failure = ex; }
            Check(failure is HttpRequestException or JsonException, "Load failure was swallowed or tried a legacy fallback");
            Check(server.Requests.Count == 1, "Load failure triggered another query");
        }
        Console.WriteLine("PASS: Unit-list HTTP/session/JSON failures propagate without legacy API retry");
    }

    private static async Task InvalidInputDoesNotQuery()
    {
        await using var server = new LocalRestServer(200, "[]");
        var valid = Session(server.Url);
        var service = new ReportOrganizationService();
        foreach (var (session, report) in new[]
        {
            (new AuthSession { ApiUrl = server.Url }, Report()),
            (valid, new ReportItem { TimeId = "202609" }),
            (valid, new ReportItem { ObjId = "456" })
        })
        {
            bool rejected = false;
            try { await service.GetAssignedUnitsStatusAsync(session, report); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected, "Incomplete session/report was accepted");
        }
        Check(server.Requests.Count == 0, "Incomplete session/report made a query");
        Console.WriteLine("PASS: Unit lookup rejects missing session/report/period before sending a request");
    }

    internal sealed class LocalRestServer : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new(TimeSpan.FromSeconds(15));
        private readonly Task _server;
        public List<(string Path, string Cookie, string Body)> Requests { get; } = new();
        public string Url { get; }

        public LocalRestServer(int status, string response)
        {
            _listener.Start();
            Url = $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/ioc/RestService";
            _server = Serve(status, response);
        }

        private async Task Serve(int status, string response)
        {
            try
            {
                while (true)
                {
                    using var socket = await _listener.AcceptTcpClientAsync(_stop.Token);
                    using var stream = socket.GetStream();
                    using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
                    var path = await reader.ReadLineAsync(_stop.Token) ?? "";
                    var cookie = "";
                    var length = 0;
                    while (await reader.ReadLineAsync(_stop.Token) is { Length: > 0 } line)
                    {
                        if (line.StartsWith("Cookie:", StringComparison.OrdinalIgnoreCase)) cookie = line[7..].Trim();
                        if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) length = int.Parse(line[15..].Trim());
                    }
                    // Fixture IDs and System.Text.Json's default escaping keep request bodies ASCII.
                    var body = new char[length];
                    if (await reader.ReadBlockAsync(body.AsMemory(), _stop.Token) != length)
                        throw new EndOfStreamException("Incomplete fixture request");
                    Requests.Add((path, cookie, new string(body)));
                    var bytes = Encoding.UTF8.GetBytes(response);
                    var header = Encoding.ASCII.GetBytes($"HTTP/1.1 {status} Test\r\nContent-Type: application/json\r\nContent-Length: {bytes.Length}\r\nConnection: close\r\n\r\n");
                    await stream.WriteAsync(header, _stop.Token);
                    await stream.WriteAsync(bytes, _stop.Token);
                }
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
        }

        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();
            await _server;
            _listener.Stop();
            _stop.Dispose();
        }
    }
}
