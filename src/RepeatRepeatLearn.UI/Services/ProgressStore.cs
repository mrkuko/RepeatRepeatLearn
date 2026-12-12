using System.Text.Json;
using System.Text.Json.Serialization;
using RepeatRepeatLearn.Core.Progress;

namespace RepeatRepeatLearn.UI.Services;

/// <summary>
/// Keeps the learning progress (<see cref="ProgressBook"/>) in progress.json next to the settings, and tells the pages
/// when it changed so their numbers stay current.
/// </summary>
public sealed class ProgressStore
{
    private readonly string _filePath;

    private ProgressStore(string filePath, ProgressBook book)
    {
        _filePath = filePath;
        Book = book;
    }

    public ProgressBook Book { get; }

    /// <summary>Raised after anything was recorded or reset.</summary>
    public event Action? Changed;

    /// <summary>Reads progress.json from the settings folder; an unreadable file means starting without progress.</summary>
    public static ProgressStore Load()
    {
        var path = Path.Combine(Path.GetDirectoryName(SettingsStore.FilePath)!, "progress.json");
        ProgressData? data = null;
        try
        {
            if (File.Exists(path))
                data = JsonSerializer.Deserialize(File.ReadAllText(path), ProgressJson.Default.ProgressData);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Keep the broken file for a human to look at instead of overwriting it with nothing.
            TryCopy(path, path + ".broken");
        }
        return new ProgressStore(path, new ProgressBook(data));
    }

    /// <summary>Saves and tells the pages. Call after changing <see cref="Book"/>.</summary>
    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
            // Write a new file and swap it in, so a crash while writing cannot leave half a file behind.
            var temp = _filePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(Book.Data, ProgressJson.Default.ProgressData));
            File.Move(temp, _filePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not being able to save (read-only storage) must not stop studying; the progress stays for this run.
        }
        Changed?.Invoke();
    }

    private static void TryCopy(string from, string to)
    {
        try
        {
            File.Copy(from, to, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}

[JsonSourceGenerationOptions(WriteIndented = false, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(ProgressData))]
internal sealed partial class ProgressJson : JsonSerializerContext;
