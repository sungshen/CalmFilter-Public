using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace WindowRecorder;

internal sealed class VideoAnalysisCache(string directory, string reportDirectory)
{
    // Bump when analysis changes in a way that invalidates earlier results.
    private const int AnalysisVersion = 8;
    private const int MaxEntries = 100;
    private const string CacheExtension = ".analysis.json";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    internal static string DefaultDirectory => Path.Combine(VideoAnalysisFile.StorageDirectory, "cache");

    internal async Task<(VideoAnalysis Analysis, bool CacheHit)> GetOrAnalyzeAsync(string path,
        Func<string, Task<(VideoAnalysis Analysis, bool CanCache)>> analyze, bool useCache = true)
    {
        string fullPath = Path.GetFullPath(path);
        CacheEntry? entry = ReadEntry(fullPath);
        if (useCache && entry is not null)
        {
            var (cached, needsReference) = TryLoad(entry);
            if (cached is not null && entry == ReadEntry(fullPath))
            {
                if (needsReference) TrySave(entry, cached);
                return (cached, true);
            }
        }

        var (analysis, canCache) = await analyze(fullPath).ConfigureAwait(false);
        if (entry is not null && entry == ReadEntry(fullPath))
        {
            if (useCache && canCache)
                TrySave(entry, analysis);
            else
                TrySaveUncachedReport(entry, analysis);
        }
        return (analysis, false);
    }

    private CacheEntry? ReadEntry(string fullPath)
    {
        try
        {
            string? videoStamp = FileStamp(fullPath);
            if (videoStamp is null) return null;

            string pathId = Hash(fullPath);
            string moduleStamps = Directory.Exists(FovClassifierPlugin.PackagePath)
                ? string.Join('\n', Directory.EnumerateFiles(FovClassifierPlugin.PackagePath, "*.py")
                    .Order(StringComparer.Ordinal).Select(PluginFileStamp))
                : "";
            string key = Hash(FormattableString.Invariant($"{AnalysisVersion}\n{pathId}\n{videoStamp}\n") +
                string.Join('\n', FileStamp(RecordingSidecars.InputEventsPath(fullPath)),
                    FileStamp(RecordingSidecars.MouseSpeedPath(fullPath)), FovPrediction.VideoModelVersion,
                    PluginFileStamp(FovClassifierPlugin.PythonPath), moduleStamps,
                    PluginFileStamp(FovClassifierPlugin.DefaultSettingsPath), PluginFileStamp(FovClassifierPlugin.ConfigPath),
                    PluginFileStamp(FovClassifierPlugin.GpModelPath)));
            string stem = Path.GetFileNameWithoutExtension(fullPath);
            if (stem.Length > 80) stem = stem[..80];
            if (stem.Length > 0 && char.IsHighSurrogate(stem[^1])) stem = stem[..^1];
            string reportName = $"{stem}.{key[..16]}{CacheExtension}";
            return new CacheEntry(Path.Combine(directory, pathId + CacheExtension), key, reportName,
                Path.Combine(reportDirectory, reportName));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string? PluginFileStamp(string? path) =>
        path is not null && File.Exists(path) ? $"{path}:{FileStamp(path)}" : path;

    private static string? FileStamp(string path)
    {
        var file = new FileInfo(path);
        try { return FormattableString.Invariant($"{file.Length}:{file.LastWriteTimeUtc.Ticks}:{file.CreationTimeUtc.Ticks}"); }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }

    private static (VideoAnalysis? Analysis, bool NeedsReference) TryLoad(CacheEntry entry)
    {
        CacheReference? reference = null;
        try
        {
            using var stream = new FileStream(entry.Path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            reference = JsonSerializer.Deserialize<CacheReference>(stream, JsonOptions);
        }
        catch (Exception error) when (IsStorageError(error)) { }

        if (reference is { ReportPath: not null })
        {
            if (reference.CacheKey == entry.Key && reference.ReportName == entry.ReportName && reference.ReportPath == entry.ReportPath)
                return (TryLoadReport(entry.ReportPath), false);
        }
        else if (reference?.CacheKey == entry.Key)
        {
            // Older cache entries contain the full report. Convert one when its video is reopened.
            try { return (VideoAnalysisFile.LoadCached(entry.Path, entry.Key), true); }
            catch (Exception error) when (IsStorageError(error)) { }
        }

        // The result can outlive an evicted cache entry or an interrupted index write.
        return (TryLoadReport(entry.ReportPath), true);
    }

    private static VideoAnalysis? TryLoadReport(string path)
    {
        try { return VideoAnalysisFile.Load(path); }
        catch (Exception error) when (IsStorageError(error)) { return null; }
    }

    private void TrySave(CacheEntry entry, VideoAnalysis analysis)
    {
        try
        {
            Directory.CreateDirectory(reportDirectory);
            if (TryLoadReport(entry.ReportPath) is null)
                VideoAnalysisFile.Save(entry.ReportPath, analysis);

            Directory.CreateDirectory(directory);
            string temporaryPath = Path.Combine(directory, $"{Guid.NewGuid():N}.tmp");
            try
            {
                using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    JsonSerializer.Serialize(stream, new CacheReference(entry.Key, entry.ReportName, entry.ReportPath), JsonOptions);
                File.Move(temporaryPath, entry.Path, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            }
            TrimCache();
        }
        catch (Exception error) when (IsStorageError(error) || error is ArgumentException)
        {
            // An unavailable cache must not prevent displaying a fresh analysis.
        }
    }

    private void TrySaveUncachedReport(CacheEntry entry, VideoAnalysis analysis)
    {
        // Preserve the usable risk report while allowing the next analysis to retry FOV or sidecar reads.
        string fileName = entry.ReportName[..^CacheExtension.Length] + ".uncached" + CacheExtension;
        try
        {
            Directory.CreateDirectory(reportDirectory);
            VideoAnalysisFile.Save(Path.Combine(reportDirectory, fileName), analysis);
        }
        catch (Exception error) when (IsStorageError(error) || error is ArgumentException) { }
    }

    private void TrimCache()
    {
        var expired = new DirectoryInfo(directory).EnumerateFiles("*" + CacheExtension)
            .Where(file => file.Name.Length == 64 + CacheExtension.Length && file.Name.Take(64).All(char.IsAsciiHexDigit))
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .ThenBy(file => file.Name, StringComparer.Ordinal)
            .Skip(MaxEntries);
        foreach (var file in expired)
        {
            try
            {
                if (File.GetLastWriteTimeUtc(file.FullName) == file.LastWriteTimeUtc)
                    File.Delete(file.FullName);
            }
            catch (Exception error) when (IsStorageError(error)) { }
        }
    }

    private static bool IsStorageError(Exception error) =>
        error is IOException or UnauthorizedAccessException or InvalidDataException or JsonException;

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private sealed record CacheEntry(string Path, string Key, string ReportName, string ReportPath);

    private sealed record CacheReference(string? CacheKey, string? ReportName, string? ReportPath);
}
