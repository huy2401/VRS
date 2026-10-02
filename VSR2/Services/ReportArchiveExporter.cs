using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using VSR.Models;

namespace VSR.Services;

internal sealed class ReportArchiveExporter : IDisposable
{
    private readonly string _directory;
    public string ZipPath { get; }
    public int ExportedCount { get; private set; }
    public List<string> Errors { get; } = new();

    private ReportArchiveExporter()
    {
        _directory = Path.Combine(Path.GetTempPath(), "VSR-export-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        ZipPath = Path.Combine(_directory, "reports.zip");
    }

    public static async Task<ReportArchiveExporter> CreateAsync(IReadOnlyList<ReportItem> reports,
        Func<ReportItem, string, Task> writeExcel, Action<int, ReportItem>? progress = null)
    {
        var result = new ReportArchiveExporter();
        try
        {
            using var archive = ZipFile.Open(result.ZipPath, ZipArchiveMode.Create);
            for (int i = 0; i < reports.Count; i++)
            {
                var report = reports[i];
                progress?.Invoke(i + 1, report);
                try
                {
                    var name = $"{i + 1:000} - {report.ObjName} - {report.TimeName}";
                    name = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
                    if (name.Length > 150) name = name[..150];
                    name = name.TrimEnd(' ', '.') + ".xlsx";
                    var path = Path.Combine(result._directory, name);
                    await writeExcel(report, path);
                    await Task.Run(() => archive.CreateEntryFromFile(path, name, CompressionLevel.Optimal));
                    result.ExportedCount++;
                }
                catch (Exception ex) { result.Errors.Add($"{report.ObjName} - {report.TimeName}: {ex.Message}"); }
            }
            return result;
        }
        catch { result.Dispose(); throw; }
    }

    // The caller obtains overwrite consent. Stage on the destination volume so a failed
    // write cannot truncate the existing archive; the built ZIP can be retried elsewhere.
    public async Task SaveAsync(string destination, bool overwrite)
    {
        var stagingPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(destination))!, ".vsr-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            if (overwrite)
            {
                using var check = new FileStream(destination, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            }
            await Task.Run(() => File.Copy(ZipPath, stagingPath, overwrite: false));
            if (overwrite) File.Replace(stagingPath, destination, null);
            else File.Move(stagingPath, destination, overwrite: false);
        }
        finally
        {
            try { if (File.Exists(stagingPath)) File.Delete(stagingPath); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    public void Dispose()
    {
        try
        {
            foreach (var file in Directory.GetFiles(_directory)) File.Delete(file);
            Directory.Delete(_directory);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
