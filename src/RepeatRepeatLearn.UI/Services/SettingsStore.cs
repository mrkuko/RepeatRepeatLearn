using System.Text.Json;
using System.Text.Json.Serialization;
using RepeatRepeatLearn.Core.Study;

namespace RepeatRepeatLearn.UI.Services;

/// <summary>Remembers the study settings between runs (a small JSON file in the user's app-data folder).</summary>
public static class SettingsStore
{
    /// <summary>Where the settings live; can be pointed elsewhere, e.g. by tests.</summary>
    public static string FilePath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RepeatRepeatLearn", "settings.json");

    public static StudyOptions Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize(File.ReadAllText(FilePath), SettingsJson.Default.StudyOptions) ?? new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Unreadable settings are not worth bothering the learner about: start with defaults.
        }
        return new StudyOptions();
    }

    public static void Save(StudyOptions options)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(options, SettingsJson.Default.StudyOptions));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Not being able to save settings (read-only or sandboxed storage) must not stop studying.
        }
    }
}

[JsonSerializable(typeof(StudyOptions))]
[JsonSourceGenerationOptions(WriteIndented = true)]
internal sealed partial class SettingsJson : JsonSerializerContext;
