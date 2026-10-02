using System;
using System.Net.Http;

namespace VSR.Services;

internal static class IocHttp
{
    // Connections are pooled, while each short-lived client has isolated request headers.
    // Never store cookies in the shared handler or accept an untrusted certificate.
    private static readonly SocketsHttpHandler Handler = new()
    {
        UseCookies = false,
        AllowAutoRedirect = false,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        PooledConnectionIdleTimeout = TimeSpan.FromMinutes(2),
        MaxConnectionsPerServer = 20
    };

    public static HttpClient CreateClient(TimeSpan timeout) => new(Handler, disposeHandler: false) { Timeout = timeout };

    internal static void EnsureQuerySuccess(HttpResponseMessage response)
    {
        if ((int)response.StatusCode is 401 or 403 or 500)
            throw new HttpRequestException(IocResponse.SessionExpiredMessage, null, response.StatusCode);
        response.EnsureSuccessStatusCode();
    }
}
