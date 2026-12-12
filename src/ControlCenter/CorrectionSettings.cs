using System.Text.Json;
using System.Text.Json.Serialization;
using CalmFilter;

namespace ControlCenter;

internal sealed record CorrectionSettings
{
    internal const int MinBrightness = 0;
    internal const int MaxBrightness = 255;
    internal const int MinMouseSensitivity = 10;
    internal const int MaxMouseSensitivity = 300;
    internal const int MinMouseSpeed = 50;
    internal const int MaxMouseSpeed = 20000;
    private const int FormatVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    [JsonRequired]
    public int Version { get; init; } = FormatVersion;
    public required int BrightnessStrength { get; init; }
    public required int DarkThreshold { get; init; }
    public int ColorStrength { get; init; }
    public required int ColorModeIndex { get; init; }
    public required bool ShowReferencePoint { get; init; }
    public required int MouseMaximumSpeed { get; init; }
    public required int MouseSensitivity { get; init; }
    public required int MouseSmoothing { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? FovWarpStrength { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? FovZoom { get; init; }

    internal static CorrectionSettings Load(string path) => Parse(File.ReadAllBytes(path));

    internal void Save(string path)
    {
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temporaryPath, JsonSerializer.SerializeToUtf8Bytes(this, JsonOptions));
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }

    internal string ExportHex() => Convert.ToHexString(JsonSerializer.SerializeToUtf8Bytes(this));

    internal static CorrectionSettings ImportHex(string text) =>
        Parse(Convert.FromHexString(string.Concat(text.Where(character => !char.IsWhiteSpace(character)))));

    private static CorrectionSettings Parse(byte[] data)
    {
        ReadOnlySpan<byte> json = data;
        if (json.StartsWith(new byte[] { 0xEF, 0xBB, 0xBF })) json = json[3..];
        return (JsonSerializer.Deserialize<CorrectionSettings>(json, JsonOptions)
            ?? throw new InvalidDataException("보정 설정이 비어 있습니다.")).Validate();
    }

    private CorrectionSettings Validate()
    {
        if (Version != FormatVersion)
            throw new InvalidDataException($"지원하지 않는 보정 설정 버전입니다. ({Version})");
        if (BrightnessStrength is < 0 or > 100 || ColorStrength is < 0 or > 100 || DarkThreshold is < MinBrightness or > MaxBrightness ||
            ColorModeIndex < 0 || ColorModeIndex >= ColorFilterModes.Names.Count ||
            MouseMaximumSpeed is < MinMouseSpeed or > MaxMouseSpeed ||
            MouseSensitivity is < MinMouseSensitivity or > MaxMouseSensitivity ||
            MouseSmoothing is < 0 or > 100 || FovWarpStrength is < 0 or > 100 || FovZoom is < 0 or > 100)
            throw new InvalidDataException("범위를 벗어난 보정 설정이 있습니다.");
        return this with
        {
            FovZoom = FovZoom ?? (FovWarpStrength is int strength ? FovCorrection.FovView.ZoomFromLegacyStrength(strength) : null),
            FovWarpStrength = null
        };
    }
}
