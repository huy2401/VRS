using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using VSR.Models;

namespace VSR.Services;

public class AuthService
{
    private static readonly string SavedCredentialFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VNPT");
    private static readonly string SavedCredentialFile = Path.Combine(SavedCredentialFolder, "saved_account.json");

    public static string ComputeRealPersonHash(string text)
    {
        unchecked
        {
            int h = 1324;
            foreach (char ch in text)
            {
                h = ((h << 5) + h) + (int)ch;
            }
            return h.ToString();
        }
    }

    public async Task<(AuthSession? Session, string ErrorMessage)> LoginAsync(string username, string password, string apiUrl = "https://baocao.hatinh.gov.vn/ioc/RestService")
    {
        if (string.IsNullOrWhiteSpace(username))
            return (null, "Vui lòng nhập tên tài khoản");
        if (string.IsNullOrWhiteSpace(password))
            return (null, "Vui lòng nhập mật khẩu");

        try
        {
            var uri = new Uri(apiUrl);
            var baseUrl = $"{uri.Scheme}://{uri.Authority}";

            var cookieContainer = new CookieContainer();
            var handler = new HttpClientHandler
            {
                CookieContainer = cookieContainer,
                AllowAutoRedirect = true
            };

            using var client = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(20)
            };
            client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");

            // 1. Visit login page to initialize cookie session
            var loginPageUrl = $"{baseUrl}/ioc/login/login.jsp";
            string csrfSalt;
            try
            {
                using var loginPage = await client.GetAsync(loginPageUrl);
                loginPage.EnsureSuccessStatusCode();
                csrfSalt = ReadCsrfSalt(await loginPage.Content.ReadAsStringAsync());
                if (string.IsNullOrWhiteSpace(csrfSalt))
                    return (null, "Không khởi tạo được phiên đăng nhập IOC. Vui lòng thử lại.");
            }
            catch (Exception ex)
            {
                return (null, $"Không thể kết nối đến máy chủ IOC ({ex.Message})");
            }

            // 2. Bypass captcha with RealPerson algorithm & validate credentials
            const string captchaText = "ABCDEF";
            var captchaHash = ComputeRealPersonHash(captchaText);

            var postData = new Dictionary<string, string>
            {
                { "txtName", username },
                { "txtPass", password },
                { "defaultReal", captchaText },
                { "defaultRealHash", captchaHash },
                { "csrfPreventionSalt", csrfSalt }
            };

            var loginValidateUrl = $"{baseUrl}/ioc/servlet/login.ValidateUser";
            using var content = new FormUrlEncodedContent(postData);
            using var response = await client.PostAsync(loginValidateUrl, content);
            response.EnsureSuccessStatusCode();

            var finalUrl = response.RequestMessage?.RequestUri?.ToString() ?? string.Empty;
            if (finalUrl.Contains("invalid="))
            {
                var match = Regex.Match(finalUrl, @"invalid=(\d+)");
                var code = match.Success ? match.Groups[1].Value : "0";
                return (null, GetLoginErrorMessage(code));
            }

            // 3. Visit manager.jsp to extract server variables (UUID, USER_ID, ORG_ID, TENANT_ID)
            var mgrUrl = $"{baseUrl}/ioc/main/manager.jsp?func=page/olap/FNC002&mode=input&obj_type=1";
            using var mgrResponse = await client.GetAsync(mgrUrl);
            mgrResponse.EnsureSuccessStatusCode();
            var html = await mgrResponse.Content.ReadAsStringAsync();

            var mUuid = Regex.Match(html, @"var\s+uuid\s*=\s*'([^']+)'");
            var mUser = Regex.Match(html, @"var\s+user_id\s*=\s*'([^']+)'");
            var mOrg = Regex.Match(html, @"var\s+org_id\s*=\s*'([^']+)'");
            var mOrgType = Regex.Match(html, @"var\s+org_type\s*=\s*'([^']+)'");
            var mTenant = Regex.Match(html, @"var\s+tenant_id\s*=\s*'([^']+)'");

            if (!mUuid.Success || !mUser.Success || !mOrg.Success)
                return (null, "Máy chủ chưa xác nhận phiên đăng nhập. Vui lòng thử lại.");

            var serverUuid = mUuid.Groups[1].Value;
            var serverUserId = mUser.Success ? mUser.Groups[1].Value : string.Empty;
            var serverOrgId = mOrg.Success ? mOrg.Groups[1].Value : string.Empty;
            var serverOrgType = mOrgType.Success ? mOrgType.Groups[1].Value : "7";
            var serverTenantId = mTenant.Success ? mTenant.Groups[1].Value : "85";

            var cookies = cookieContainer.GetCookies(uri);
            var cookieList = new List<string>();
            foreach (Cookie c in cookies)
            {
                cookieList.Add($"{c.Name}={c.Value}");
            }
            var cookieString = string.Join("; ", cookieList);

            if (!cookieString.Contains("JSESSIONID"))
            {
                return (null, "Không nhận được phiên đăng nhập JSESSIONID từ máy chủ");
            }

            var session = new AuthSession
            {
                Username = username,
                CookieString = cookieString,
                Uuid = serverUuid,
                UserId = serverUserId,
                OrgId = serverOrgId,
                OrgType = serverOrgType,
                TenantId = serverTenantId,
                ApiUrl = apiUrl
            };

            return (session, string.Empty);
        }
        catch (Exception ex)
        {
            return (null, $"Lỗi đăng nhập: {ex.Message}");
        }
    }

    internal static string ReadCsrfSalt(string html)
    {
        foreach (Match input in Regex.Matches(html, @"<input\b[^>]*>", RegexOptions.IgnoreCase))
        {
            var attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match attribute in Regex.Matches(input.Value,
                "([\\w-]+)\\s*=\\s*(?:\"([^\"]*)\"|'([^']*)'|([^\\s>]+))"))
                attributes[attribute.Groups[1].Value] = WebUtility.HtmlDecode(
                    attribute.Groups[2].Success ? attribute.Groups[2].Value :
                    attribute.Groups[3].Success ? attribute.Groups[3].Value : attribute.Groups[4].Value);
            if (attributes.TryGetValue("name", out var name) && name == "csrfPreventionSalt" &&
                attributes.TryGetValue("value", out var value))
                return value;
        }
        return string.Empty;
    }

    private static string GetLoginErrorMessage(string code) => code switch
    {
        "1" => "Tên đăng nhập hoặc mật khẩu không chính xác (Mã 1)",
        "3" => "Mã kiểm tra Captcha không hợp lệ (Mã 3)",
        "4" => "Tài khoản đang bị tạm khóa (Mã 4)",
        "9" => "Sai mật khẩu đăng nhập (Mã 9)",
        "10" => "Tài khoản bị vô hiệu hóa do đăng nhập sai nhiều lần (Mã 10)",
        _ => $"Đăng nhập không thành công (Mã lỗi: {code})"
    };

    private static readonly System.Threading.SemaphoreSlim CredentialLock = new(1, 1);

    private static async Task WriteCredentialsAsync(List<AccountCredential> accounts)
    {
        Directory.CreateDirectory(SavedCredentialFolder);
        var json = CredentialFileCodec.Serialize(accounts);
        var temporary = SavedCredentialFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, json);
            File.Move(temporary, SavedCredentialFile, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private static async Task<List<AccountCredential>> ReadCredentialsAsync()
    {
        if (!File.Exists(SavedCredentialFile)) return new();
        var (accounts, migrate) = CredentialFileCodec.Deserialize(await File.ReadAllTextAsync(SavedCredentialFile));
        if (migrate) await WriteCredentialsAsync(accounts);
        return accounts;
    }

    public async Task SaveCredentialsAsync(AccountCredential credential)
    {
        await CredentialLock.WaitAsync();
        try
        {
            var list = await ReadCredentialsAsync();
            list.RemoveAll(x => string.Equals(x.Username, credential.Username, StringComparison.OrdinalIgnoreCase));
            list.Insert(0, credential);
            await WriteCredentialsAsync(list);
        }
        finally { CredentialLock.Release(); }
    }

    public async Task<List<AccountCredential>> LoadAllCredentialsAsync()
    {
        await CredentialLock.WaitAsync();
        try { return await ReadCredentialsAsync(); }
        finally { CredentialLock.Release(); }
    }


    public async Task DeleteCredentialAsync(string username)
    {
        await CredentialLock.WaitAsync();
        try
        {
            var list = await ReadCredentialsAsync();
            list.RemoveAll(x => string.Equals(x.Username, username, StringComparison.OrdinalIgnoreCase));
            await WriteCredentialsAsync(list);
        }
        finally { CredentialLock.Release(); }
    }

}
