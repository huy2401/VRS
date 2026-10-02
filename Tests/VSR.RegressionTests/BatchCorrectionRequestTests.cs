using VSR.Models;
using VSR.Services;

internal static class BatchCorrectionRequestTests
{
    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }

    private static void Pass(string text) => Console.WriteLine("PASS: " + text);

    private static ReportItem Tracking(string id, int state = 3, int correctionReq = 0) => new()
    {
        ObjId = id,
        ObjName = "Report " + id,
        TimeName = "Quý 1/2026",
        InputGrantId = "grant-" + id,
        Category = ReportCategoryType.Tracking,
        StateId = state,
        Status = state.ToString(),
        CorrectionReq = correctionReq
    };

    public static async Task RunAsync()
    {
        await NoEligibleRowsDoNotCallApi();
        await OneApiCallPerEligibleReport();
        await PartialFailuresAreAggregated();
        await ConcurrencyIsBounded();
    }

    private static async Task NoEligibleRowsDoNotCallApi()
    {
        var calls = 0;
        var rows = new[]
        {
            Tracking("already-requested", correctionReq: 1),
            new ReportItem { ObjId = "input", Category = ReportCategoryType.Input, StateId = 3, Status = "3" }
        };

        var result = await BatchCorrectionRequestService.ExecuteAsync(rows, _ =>
        {
            calls++;
            return Task.FromResult((true, "ok"));
        });

        Check(calls == 0, "Ineligible correction rows invoked the API");
        Check(result.SuccessCount == 0 && result.FailureCount == 0 && result.SkippedCount == 2,
            "Ineligible correction rows were not counted as skipped");
        Pass("Bulk correction ignores ineligible selections without calling IOC");
    }

    private static async Task OneApiCallPerEligibleReport()
    {
        var rows = new[] { Tracking("1"), Tracking("2"), Tracking("3") };
        var called = new List<string>();
        var sync = new object();

        var result = await BatchCorrectionRequestService.ExecuteAsync(rows, report =>
        {
            lock (sync) called.Add(report.ObjId);
            return Task.FromResult((true, "ok"));
        });

        Check(result.SuccessCount == 3 && result.FailureCount == 0 && result.SkippedCount == 0,
            "Eligible correction batch returned wrong counts");
        Check(called.Count == 3 && called.Distinct().Count() == 3,
            "Bulk correction did not invoke exactly one request per eligible report");
        Pass("Bulk correction fans out one single-report request per eligible report");
    }

    private static async Task PartialFailuresAreAggregated()
    {
        var rows = new[] { Tracking("ok"), Tracking("bad"), Tracking("skip", correctionReq: 1) };
        var result = await BatchCorrectionRequestService.ExecuteAsync(rows, report =>
            Task.FromResult(report.ObjId == "bad" ? (false, "server rejected") : (true, "ok")));

        Check(result.SuccessCount == 1 && result.FailureCount == 1 && result.SkippedCount == 1,
            "Partial correction result lost success/failure/skipped counts");
        Check(result.SuccessfulReports.Single().ObjId == "ok" &&
              result.Failures.Single().Report.ObjId == "bad" &&
              result.Failures.Single().Message == "server rejected",
            "Partial correction result lost per-report outcome");
        Pass("Bulk correction keeps successful requests when another report fails");
    }

    private static async Task ConcurrencyIsBounded()
    {
        var rows = Enumerable.Range(1, 8).Select(i => Tracking(i.ToString())).ToArray();
        var active = 0;
        var maxObserved = 0;

        var result = await BatchCorrectionRequestService.ExecuteAsync(rows, async _ =>
        {
            var now = Interlocked.Increment(ref active);
            int snapshot;
            do
            {
                snapshot = maxObserved;
                if (now <= snapshot) break;
            } while (Interlocked.CompareExchange(ref maxObserved, now, snapshot) != snapshot);

            await Task.Delay(20);
            Interlocked.Decrement(ref active);
            return (true, "ok");
        }, maxConcurrency: 3);

        Check(result.SuccessCount == 8 && maxObserved <= 3 && maxObserved > 1,
            $"Correction request concurrency limit was not respected (observed {maxObserved})");
        Pass("Bulk correction limits concurrent IOC requests");
    }
}
