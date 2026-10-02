using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace VSR.Services;

public sealed class VersionHighlightItem
{
    public string Icon { get; set; } = "✨";
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
}

public sealed class VersionIntroduction
{
    public string Version { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public List<VersionHighlightItem> Features { get; set; } = new();
}

public sealed class VersionIntroductionService
{
    private const string HighlightsResourceName = "VSR.version_highlights.json";
    private const string StateDirectoryName = "VSR";
    private const string StateFileName = "version-introduction.state";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public string CurrentBuildIdentity
    {
        get
        {
            var moduleId = typeof(VersionIntroductionService).Assembly.ManifestModule.ModuleVersionId;
            return $"{UpdateService.AppVersion}:{moduleId:N}";
        }
    }

    public bool ShouldShowOnStartup()
    {
        try
        {
            var statePath = GetStatePath();
            if (!File.Exists(statePath))
                return true;

            var lastShownBuild = File.ReadAllText(statePath).Trim();
            return !string.Equals(lastShownBuild, CurrentBuildIdentity, StringComparison.Ordinal);
        }
        catch
        {
            return true;
        }
    }

    public void MarkCurrentBuildShown()
    {
        try
        {
            var statePath = GetStatePath();
            var directory = Path.GetDirectoryName(statePath);
            if (!string.IsNullOrWhiteSpace(directory))
                Directory.CreateDirectory(directory);

            File.WriteAllText(statePath, CurrentBuildIdentity);
        }
        catch
        {
            // Không chặn ứng dụng nếu máy người dùng không cho phép ghi LocalAppData.
        }
    }

    public VersionIntroduction LoadCurrentIntroduction()
    {
        try
        {
            var assembly = typeof(VersionIntroductionService).Assembly;
            using var stream = assembly.GetManifestResourceStream(HighlightsResourceName);
            if (stream != null)
            {
                using var reader = new StreamReader(stream);
                var json = reader.ReadToEnd();
                var introduction = JsonSerializer.Deserialize<VersionIntroduction>(json, JsonOptions);
                if (introduction != null)
                {
                    introduction.Version = UpdateService.AppVersion;
                    if (string.IsNullOrWhiteSpace(introduction.Title))
                        introduction.Title = $"Có gì mới trong phiên bản {UpdateService.AppVersion}";
                    return introduction;
                }
            }
        }
        catch
        {
            // Dùng nội dung dự phòng bên dưới nếu file giới thiệu bị thiếu hoặc sai định dạng.
        }

        return CreateFallbackIntroduction();
    }

    private static string GetStatePath()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localAppData, StateDirectoryName, StateFileName);
    }

    private static VersionIntroduction CreateFallbackIntroduction() => new()
    {
        Version = UpdateService.AppVersion,
        Title = $"Có gì mới trong phiên bản {UpdateService.AppVersion}",
        Summary = "Phiên bản này bổ sung các cải tiến giúp theo dõi trạng thái và thao tác báo cáo thuận tiện hơn.",
        Features = new List<VersionHighlightItem>
        {
            new() { Icon = "⏰", Title = "Theo dõi báo cáo hết hạn", Description = "Nhận diện báo cáo hết hạn theo đúng thời điểm kết thúc của hệ thống IOC." },
            new() { Icon = "🔔", Title = "Trung tâm thông báo", Description = "Theo dõi thông báo chưa đọc, đã đọc và đồng bộ trực tiếp từ hệ thống." },
            new() { Icon = "📁", Title = "Danh sách báo cáo rõ ràng hơn", Description = "Nhóm các kỳ báo cáo theo biểu mẫu và hiển thị huy hiệu trạng thái trực quan." }
        }
    };
}
