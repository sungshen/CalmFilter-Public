using System.Text.Json;
using System.Text.Json.Serialization;

namespace WindowRecorder;

public static class VideoAnalysisFile
{
    private const string Format = "window-recorder-analysis";
    private const int Version = 1;
    public const string DialogFilter = "영상 분석 결과 (*.analysis.json)|*.analysis.json|JSON 파일 (*.json)|*.json";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public static string DefaultDirectory => Path.Combine(StorageDirectory, "reports");

    public static string StorageDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MotionSicknessDetector", "analysis");

    public static void Save(string path, VideoAnalysis analysis) => Save(path, analysis, cacheKey: null);

    internal static void Save(string path, VideoAnalysis analysis, string? cacheKey)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        analysis = analysis with { Fov = analysis.Fov ?? FovPrediction.Default };
        analysis.Fov.Validate();
        string destination = Path.GetFullPath(path);
        string temporaryPath = Path.Combine(Path.GetDirectoryName(destination)!, $"{Guid.NewGuid():N}.tmp");
        try
        {
            using (var output = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(output, new Report(Format, Version, analysis, cacheKey), JsonOptions);
            File.Move(temporaryPath, destination, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }

    public static VideoAnalysis Load(string path)
    {
        Report? report = ReadReport(path);
        if (report?.CacheKey is not null)
            throw new InvalidDataException("분석 결과 폴더에 저장된 JSON 파일을 선택해 주세요.");
        return Validate(report);
    }

    internal static VideoAnalysis? LoadCached(string path, string cacheKey)
    {
        Report? report = ReadReport(path);
        return report?.CacheKey == cacheKey ? Validate(report) : null;
    }

    private static Report? ReadReport(string path)
    {
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        try { return JsonSerializer.Deserialize<Report>(input, JsonOptions); }
        catch (JsonException error) { throw new InvalidDataException("영상 분석 JSON의 형식이 올바르지 않습니다.", error); }
    }

    private static VideoAnalysis Validate(Report? report)
    {
        if (report?.Kind != Format || report.Analysis is not VideoAnalysis analysis)
            throw new InvalidDataException("영상 분석 결과 파일을 선택해 주세요.");
        if (report.Version != Version)
            throw new InvalidDataException($"지원하지 않는 영상 분석 결과 버전입니다 ({report.Version}).");
        if (string.IsNullOrWhiteSpace(analysis.FilePath) || analysis.Samples is null || analysis.RiskSegments is null ||
            !IsValidTime(analysis.DurationSeconds))
            throw new InvalidDataException("영상 분석 결과에 필수 항목이 빠져 있거나 값이 올바르지 않습니다.");

        analysis = analysis with { Fov = analysis.Fov ?? FovPrediction.Default };
        analysis.Fov.Validate();

        double previousTime = 0;
        foreach (AnalysisSample sample in analysis.Samples)
        {
            if (sample is null || !IsValidTime(sample.TimeSeconds) || sample.TimeSeconds < previousTime ||
                !IsValidRisk(sample.Risk) || (sample.ColorStimulation is double color && !IsValidRisk(color)))
                throw new InvalidDataException("영상 분석 결과의 타임라인 값이 올바르지 않습니다.");
            previousTime = sample.TimeSeconds;
        }

        if (analysis.RiskSegments.Any(segment => segment is null || !IsValidTime(segment.StartSeconds) ||
            !IsValidTime(segment.EndSeconds) || segment.EndSeconds < segment.StartSeconds || !IsValidRisk(segment.PeakRisk)))
            throw new InvalidDataException("영상 분석 결과의 위험 구간 값이 올바르지 않습니다.");

        return analysis;
    }

    private static bool IsValidTime(double value) => value >= 0 && value < TimeSpan.MaxValue.TotalSeconds;

    private static bool IsValidRisk(double value) => value is >= 0 and <= 100;

    private sealed record Report(
        [property: JsonRequired] string Kind,
        [property: JsonRequired] int Version,
        [property: JsonRequired] VideoAnalysis Analysis,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CacheKey);
}
