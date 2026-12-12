using System.Text.Json;
using System.Text.Json.Serialization;

namespace FovCorrection;

/// <summary>User settings, saved next to the other local data of the project.</summary>
internal sealed class FovSettings
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MotionSicknessDetector", "fov-settings.json");

    /// <summary>Largest share of the view the vignette may cover during fast motion, in percent.</summary>
    public int MaxRestrictionPercent { get; set; } = 35;

    /// <summary>Physical mouse speed (counts/s) at which the vignette reaches its maximum.</summary>
    public int FullEffectSpeed { get; set; } = 1800;

    /// <summary>Vignette that stays on even when the view is still, in percent.</summary>
    public int BaseRestrictionPercent { get; set; } = 0;

    /// <summary>Whether held movement keys also narrow the view.</summary>
    public bool ReactToMovementKeys { get; set; } = true;

    public bool UseWarp { get; set; }

    public bool UseVignette { get; set; } = true;

    [JsonIgnore]
    public bool UseStabilizationDemo { get; set; }

    public int Zoom { get; set; } = FovView.NeutralZoom;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? WarpStrength { get; set; }

    public int WarpSharpness { get; set; } = 30;

    public decimal MonitorInches { get; set; } = 27;

    public decimal ViewingDistanceCm { get; set; } = 60;

    public static FovSettings Load()
    {
        try
        {
            if (File.Exists(FilePath) && JsonSerializer.Deserialize<FovSettings>(File.ReadAllText(FilePath)) is { } settings)
            {
                if (settings.WarpStrength is int legacyStrength)
                {
                    settings.Zoom = FovView.ZoomFromLegacyStrength(legacyStrength);
                    settings.WarpStrength = null;
                }
                return settings;
            }
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            // Fall back to defaults when the file is missing or damaged.
        }
        return new FovSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Settings are a convenience; failing to save must not break the correction.
        }
    }
}
