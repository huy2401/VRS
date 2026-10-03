using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using VSR.Models;

namespace VSR.Services;

internal static class CredentialFileCodec
{
    private const string AesPrefix = "aes:v1:";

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
        return JsonSerializer.Serialize(accounts.Select(a => new StoredCredential
        {
            Username = a.Username,
            ApiUrl = a.ApiUrl,
            RememberMe = a.RememberMe,
            AutoLogin = a.AutoLogin,
            UnitName = a.UnitName,
            ProtectedPassword = string.IsNullOrEmpty(a.Password)
                ? a.ProtectedPassword
                : ProtectPassword(a.Password)
        }), new JsonSerializerOptions { WriteIndented = true });
    }

    private static string ProtectPassword(string password)
    {
        if (OperatingSystem.IsWindows())
        {
            return Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(password), null, DataProtectionScope.CurrentUser));
        }

        return ProtectPasswordAes(password);
    }

    private static string UnprotectPassword(string protectedPassword)
    {
        if (protectedPassword.StartsWith(AesPrefix, StringComparison.Ordinal))
        {
            return UnprotectPasswordAes(protectedPassword);
        }

        if (OperatingSystem.IsWindows())
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(protectedPassword), null, DataProtectionScope.CurrentUser));
        }

        throw new PlatformNotSupportedException("Không thể giải mã dữ liệu DPAPI của Windows trên hệ điều hành này.");
    }

    private static string ProtectPasswordAes(string password)
    {
        byte[] key = GetOrCreateDeviceKey();
        byte[] plaintext = Encoding.UTF8.GetBytes(password);
        byte[] nonce = new byte[AesGcm.NonceByteSizes.MaxSize];
        RandomNumberGenerator.Fill(nonce);
        byte[] tag = new byte[AesGcm.TagByteSizes.MaxSize];
        byte[] ciphertext = new byte[plaintext.Length];

        using var aesGcm = new AesGcm(key, AesGcm.TagByteSizes.MaxSize);
        aesGcm.Encrypt(nonce, plaintext, ciphertext, tag);

        byte[] payload = new byte[nonce.Length + tag.Length + ciphertext.Length];
        Buffer.BlockCopy(nonce, 0, payload, 0, nonce.Length);
        Buffer.BlockCopy(tag, 0, payload, nonce.Length, tag.Length);
        Buffer.BlockCopy(ciphertext, 0, payload, nonce.Length + tag.Length, ciphertext.Length);

        return AesPrefix + Convert.ToBase64String(payload);
    }

    private static string UnprotectPasswordAes(string protectedPassword)
    {
        string base64 = protectedPassword.Substring(AesPrefix.Length);
        byte[] payload = Convert.FromBase64String(base64);

        int nonceSize = AesGcm.NonceByteSizes.MaxSize;
        int tagSize = AesGcm.TagByteSizes.MaxSize;
        if (payload.Length < nonceSize + tagSize)
            throw new CryptographicException("Dữ liệu mã hóa AES không hợp lệ.");

        byte[] nonce = new byte[nonceSize];
        byte[] tag = new byte[tagSize];
        int ciphertextSize = payload.Length - nonceSize - tagSize;
        byte[] ciphertext = new byte[ciphertextSize];

        Buffer.BlockCopy(payload, 0, nonce, 0, nonceSize);
        Buffer.BlockCopy(payload, nonceSize, tag, 0, tagSize);
        Buffer.BlockCopy(payload, nonceSize + tagSize, ciphertext, 0, ciphertextSize);

        byte[] key = GetOrCreateDeviceKey();
        byte[] plaintext = new byte[ciphertextSize];

        using var aesGcm = new AesGcm(key, tagSize);
        aesGcm.Decrypt(nonce, ciphertext, tag, plaintext);

        return Encoding.UTF8.GetString(plaintext);
    }

    private static byte[]? _cachedDeviceKey;
    private static readonly object _keyLock = new();

    private static byte[] GetOrCreateDeviceKey()
    {
        lock (_keyLock)
        {
            if (_cachedDeviceKey != null) return _cachedDeviceKey;

            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VNPT");
            Directory.CreateDirectory(folder);
            string keyPath = Path.Combine(folder, ".device_key");

            byte[] rawKey;
            if (File.Exists(keyPath))
            {
                try
                {
                    rawKey = File.ReadAllBytes(keyPath);
                    if (rawKey.Length != 32) rawKey = GenerateAndSaveKey(keyPath);
                }
                catch
                {
                    rawKey = GenerateAndSaveKey(keyPath);
                }
            }
            else
            {
                rawKey = GenerateAndSaveKey(keyPath);
            }

            _cachedDeviceKey = rawKey;
            return _cachedDeviceKey;
        }
    }

    private static byte[] GenerateAndSaveKey(string keyPath)
    {
        byte[] key = new byte[32];
        RandomNumberGenerator.Fill(key);
        try
        {
            File.WriteAllBytes(keyPath, key);
            if (OperatingSystem.IsWindows())
            {
                File.SetAttributes(keyPath, FileAttributes.Hidden);
            }
        }
        catch
        {
            // Bỏ qua nếu không gán được thuộc tính Hidden
        }
        return key;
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
                    password = UnprotectPassword(entry.ProtectedPassword);
                }
                catch (Exception ex) when (ex is CryptographicException or FormatException or PlatformNotSupportedException)
                {
                    password = "";
                    autoLogin = false; // Giữ lại ciphertext; cho phép người dùng nhập mật khẩu lại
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
