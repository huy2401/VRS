using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using VSR.Models;

namespace VSR.Services;

internal static class CredentialFileCodec
{
    private sealed class StoredCredential
    {
        public string Username { get; set; } = "";
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Password { get; set; } // Read-only migration input; never populated when saving.
        public string ProtectedPassword { get; set; } = "";
        public string ApiUrl { get; set; } = "https://baocao.hatinh.gov.vn/ioc/RestService";
        public bool RememberMe { get; set; } = true;
        public bool AutoLogin { get; set; } = true;
        public string UnitName { get; set; } = "";
    }

    public static string Serialize(IEnumerable<AccountCredential> accounts)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Lưu mật khẩu yêu cầu Windows DPAPI.");
        return JsonSerializer.Serialize(accounts.Select(a => new StoredCredential
        {
            Username = a.Username, ApiUrl = a.ApiUrl, RememberMe = a.RememberMe,
            AutoLogin = a.AutoLogin, UnitName = a.UnitName,
            ProtectedPassword = string.IsNullOrEmpty(a.Password) ? a.ProtectedPassword
                : ProtectPassword(a.Password)
        }), new JsonSerializerOptions { WriteIndented = true });
    }

    private static string ProtectPassword(string password)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        return Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(password), null, DataProtectionScope.CurrentUser));
    }

    public static (List<AccountCredential> Accounts, bool NeedsMigration) Deserialize(string json)
    {
        var entries = json.TrimStart().StartsWith("[")
            ? JsonSerializer.Deserialize<List<StoredCredential>>(json) ?? new()
            : new List<StoredCredential> { JsonSerializer.Deserialize<StoredCredential>(json) ?? new() };
        var accounts = new List<AccountCredential>();
        foreach (var entry in entries.Where(e => !string.IsNullOrWhiteSpace(e.Username)))
        {
            string password = entry.Password ?? "";
            bool autoLogin = entry.AutoLogin;
            if (!string.IsNullOrEmpty(entry.ProtectedPassword))
            {
                try
                {
                    if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
                    password = Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(entry.ProtectedPassword), null, DataProtectionScope.CurrentUser));
                }
                catch (Exception ex) when (ex is CryptographicException or FormatException or PlatformNotSupportedException)
                {
                    password = "";
                    autoLogin = false; // Keep ciphertext; let the user enter a password on another Windows account.
                }
            }
            accounts.Add(new AccountCredential
            {
                Username = entry.Username, Password = password, ProtectedPassword = entry.ProtectedPassword,
                ApiUrl = entry.ApiUrl, RememberMe = entry.RememberMe, AutoLogin = autoLogin, UnitName = entry.UnitName
            });
        }
        return (accounts, entries.Any(e => e.Password != null));
    }
}
