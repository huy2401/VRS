using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using VSR.Models;

namespace VSR.Services;

internal sealed class NotificationReadCache
{
    private readonly Func<DateTimeOffset> _now;
    private object? _session;
    private DateTimeOffset _expires;
    private Task<(List<NotificationItem> Items, string Error)>? _pending;

    public NotificationReadCache(Func<DateTimeOffset>? now = null) => _now = now ?? (() => DateTimeOffset.UtcNow);

    // Called on the UI thread; overlapping loads share the in-flight request.
    public Task<(List<NotificationItem> Items, string Error)> GetAsync(object session,
        Func<Task<(List<NotificationItem> Items, string Error)>> fetch)
    {
        if (ReferenceEquals(_session, session) && _pending != null &&
            (!_pending.IsCompleted || (_now() < _expires && _pending.IsCompletedSuccessfully && string.IsNullOrEmpty(_pending.Result.Error))))
            return _pending;
        _session = session;
        _expires = _now().AddMinutes(1);
        return _pending = fetch();
    }

    public void Invalidate()
    {
        _session = null;
        _pending = null;
    }
}
