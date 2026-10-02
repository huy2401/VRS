using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VSR.Models;

namespace VSR.Services;

public sealed record CorrectionRequestFailure(ReportItem Report, string Message);

public sealed record BatchCorrectionRequestResult(
    IReadOnlyList<ReportItem> SuccessfulReports,
    IReadOnlyList<CorrectionRequestFailure> Failures,
    int SkippedCount)
{
    public int SuccessCount => SuccessfulReports.Count;
    public int FailureCount => Failures.Count;
}

/// <summary>
/// Chạy yêu cầu đính chính hàng loạt bằng các API đơn lẻ có giới hạn đồng thời.
/// Hệ thống IOC hiện chỉ có luồng đính chính theo từng INPUT_GRANT_ID.
/// </summary>
public static class BatchCorrectionRequestService
{
    public static async Task<BatchCorrectionRequestResult> ExecuteAsync(
        IEnumerable<ReportItem> reports,
        Func<ReportItem, Task<(bool Success, string Message)>> requestAsync,
        int maxConcurrency = 4)
    {
        ArgumentNullException.ThrowIfNull(reports);
        ArgumentNullException.ThrowIfNull(requestAsync);
        if (maxConcurrency < 1) throw new ArgumentOutOfRangeException(nameof(maxConcurrency));

        var selected = reports.Where(r => r != null).Distinct().ToList();
        var eligible = selected.Where(r => r.CanRequestCorrection).ToList();
        var skippedCount = selected.Count - eligible.Count;

        if (eligible.Count == 0)
            return new BatchCorrectionRequestResult(Array.Empty<ReportItem>(), Array.Empty<CorrectionRequestFailure>(), skippedCount);

        using var gate = new SemaphoreSlim(maxConcurrency, maxConcurrency);
        var tasks = eligible.Select(async report =>
        {
            await gate.WaitAsync().ConfigureAwait(false);
            try
            {
                var (success, message) = await requestAsync(report).ConfigureAwait(false);
                return (Report: report, Success: success, Message: message ?? string.Empty);
            }
            catch (Exception ex)
            {
                return (Report: report, Success: false, Message: ex.Message);
            }
            finally
            {
                gate.Release();
            }
        });

        var outcomes = await Task.WhenAll(tasks).ConfigureAwait(false);
        var successful = outcomes.Where(x => x.Success).Select(x => x.Report).ToList();
        var failures = outcomes.Where(x => !x.Success)
            .Select(x => new CorrectionRequestFailure(x.Report,
                string.IsNullOrWhiteSpace(x.Message) ? "Không xác định được nguyên nhân lỗi." : x.Message))
            .ToList();

        return new BatchCorrectionRequestResult(successful, failures, skippedCount);
    }
}
