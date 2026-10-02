using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using VSR.Helpers;
using VSR.Models;

namespace VSR.Services;

internal static class IocResponse
{
    public const string SessionExpiredMessage = "Có thể đã hết phiên đăng nhập. Hãy thử đăng xuất và đăng nhập lại.";

    internal static string FormatExceptionError(Exception ex, string? prefix = null)
    {
        if (ex.Message.Contains("500") ||
            ex.Message.Contains("Internal Server Error", StringComparison.OrdinalIgnoreCase) ||
            ex.Message.Contains("hết phiên đăng nhập", StringComparison.OrdinalIgnoreCase) ||
            (ex is HttpRequestException hex && (int?)hex.StatusCode is 401 or 403 or 500))
        {
            return SessionExpiredMessage;
        }

        return string.IsNullOrWhiteSpace(prefix) ? ex.Message : $"{prefix}: {ex.Message}";
    }

    internal static async Task<List<JsonElement>> ExecuteRestServiceQueryAsync(AuthSession session, RestServicePayload payload)
    {
        var resultList = new List<JsonElement>();

        using var client = IocHttp.CreateClient(TimeSpan.FromSeconds(20));

        client.DefaultRequestHeaders.Add("Cookie", session.CookieString);
        client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");

        var jsonBody = JsonSerializer.Serialize(payload);
        using var content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

        using var response = await client.PostAsync(session.ApiUrl, content);
        IocHttp.EnsureQuerySuccess(response);

        var respText = await response.Content.ReadAsStringAsync();
        if (respText.Contains("Internal Server Error") || respText.Contains("HTTP Status 500") || respText.Contains("500 Internal Server Error"))
        {
            throw new HttpRequestException(SessionExpiredMessage, null, System.Net.HttpStatusCode.InternalServerError);
        }

        using var doc = JsonDocument.Parse(respText);

        JsonElement rowsElement;
        if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("result", out var resProp))
        {
            if (resProp.ValueKind == JsonValueKind.String)
            {
                var innerJson = resProp.GetString() ?? "[]";
                using var innerDoc = JsonDocument.Parse(innerJson);
                rowsElement = innerDoc.RootElement.Clone();
            }
            else
            {
                rowsElement = resProp.Clone();
            }
        }
        else if (doc.RootElement.ValueKind == JsonValueKind.Array)
        {
            rowsElement = doc.RootElement.Clone();
        }
        else
        {
            return resultList;
        }

        if (rowsElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var r in rowsElement.EnumerateArray())
            {
                resultList.Add(r.Clone());
            }
        }

        return resultList;
    }

    internal static string NormalizeIdString(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var s = raw.Trim();
        if (double.TryParse(s, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var d))
        {
            return ((long)Math.Round(d)).ToString();
        }
        return s;
    }

    internal static string GetFirstNonEmpty(JsonElement elem, params string[] propNames)
    {
        foreach (var name in propNames)
        {
            var val = GetString(elem, name);
            if (!string.IsNullOrWhiteSpace(val) && val != "null")
                return val;
        }
        return string.Empty;
    }

    internal static string GetString(JsonElement elem, string propName, string defaultVal = "")
    {
        if (elem.TryGetProperty(propName, out var prop))
        {
            if (prop.ValueKind == JsonValueKind.String)
                return prop.GetString()?.Trim() ?? defaultVal;
            if (prop.ValueKind == JsonValueKind.Number)
            {
                if (prop.TryGetInt64(out var longVal))
                    return longVal.ToString();
                if (prop.TryGetDouble(out var dblVal))
                    return ((long)Math.Round(dblVal)).ToString();
                return prop.ToString();
            }
        }
        return defaultVal;
    }

    internal static bool IsSessionExpiredResponse(HttpResponseMessage response, string responseText)
    {
        if ((int)response.StatusCode is 401 or 403 or 500)
            return true;

        var responseUrl = response.RequestMessage?.RequestUri?.AbsolutePath ?? string.Empty;
        if (responseUrl.Contains("login", StringComparison.OrdinalIgnoreCase))
            return true;

        var text = responseText.ToLowerInvariant();
        return text.Contains("login.jsp") ||
               text.Contains("j_username") ||
               text.Contains("session expired") ||
               text.Contains("phiên đăng nhập đã hết hạn") ||
               text.Contains("het phien dang nhap") ||
               text.Contains("500 internal server error") ||
               text.Contains("internal server error") ||
               text.Contains("http status 500");
    }
}
