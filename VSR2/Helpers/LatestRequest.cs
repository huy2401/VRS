using System.Threading;

namespace VSR.Helpers;

internal sealed class LatestRequest
{
    private long _version;
    public long Begin() => Interlocked.Increment(ref _version);
    public bool IsCurrent(long version) => Interlocked.Read(ref _version) == version;
    public void Invalidate() => Begin();
}
