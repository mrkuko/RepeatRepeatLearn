using System.Text.Json;
using System.Text.Json.Serialization;
using RepeatRepeatLearn.Core.Progress;

namespace RepeatRepeatLearn.UI.Services;

/// <summary>
/// Keeps the learning progress (<see cref="ProgressBook"/>) next to the settings: progress.json for a guest and
/// progress-&lt;account&gt;.json for each account signed in on this device, so learners sharing a device stay apart.
/// Tells the pages when it changed so their numbers stay current.
/// </summary>
public sealed class ProgressStore
{
    private string _filePath;

    private ProgressStore(string filePath, ProgressBook book)
    {
        _filePath = filePath;
        Book = book;
    }

    /// <summary>The progress of whoever is studying now; replaced when someone signs in or out.</summary>
    public ProgressBook Book { get; private set; }

    /// <summary>The signed-in account whose progress <see cref="Book"/> is; null for a guest.</summary>
    public string? AccountId { get; private set; }

    /// <summary>Raised after anything was recorded, reset, synced, or the learner changed.</summary>
    public event Action? Changed;

    /// <summary>Raised after a change made on this device (not by syncing): there is something to send.</summary>
    public event Action? ChangedHere;

    private static string Folder => Path.GetDirectoryName(SettingsStore.FilePath)!;

    private static string GuestPath => Path.Combine(Folder, "progress.json");

    private static string AccountPath(string accountId) =>
        Path.Combine(Folder, $"progress-{string.Concat(accountId.Where(c => char.IsAsciiLetterOrDigit(c) || c == '-'))}.json");

    /// <summary>Starts with the guest's progress; <see cref="SwitchAccount"/> follows a sign-in.</summary>
    public static ProgressStore Load() => new(GuestPath, Read(GuestPath));

    /// <summary>
    /// Shows the progress of <paramref name="accountId"/> (null: the guest). The first time an account is used on this
    /// device it takes over the guest's progress, which is then sent to the account and merged with what it already has.
    /// </summary>
    public void SwitchAccount(string? accountId)
    {
        if (accountId == AccountId)
            return;

        if (accountId is null)
        {
            _filePath = GuestPath;
            Book = Read(GuestPath);
        }
        else
        {
            var path = AccountPath(accountId);
            if (File.Exists(path))
            {
                Book = Read(path);
            }
            else
            {
                // First sign-in here: the guest's progress moves into the account (and is no longer the guest's).
                var guest = AccountId is null ? Book : Read(GuestPath);
                guest.MarkAllPending();
                Book = guest;
                Write(GuestPath, new ProgressData());
            }
            _filePath = path;
        }

        AccountId = accountId;
        Write(_filePath, Book.Data);
        Changed?.Invoke();
    }

    /// <summary>Saves after a change made on this device (an answer, a reset, notes read) and tells the pages.</summary>
    public void Save()
    {
        Write(_filePath, Book.Data);
        Changed?.Invoke();
        ChangedHere?.Invoke();
    }

    /// <summary>Saves after syncing with the account.</summary>
    public void SaveSynced()
    {
        Write(_filePath, Book.Data);
        Changed?.Invoke();
    }

    private static ProgressBook Read(string path)
    {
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
        return new ProgressBook(data);
    }

    private static void Write(string path, ProgressData data)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // Write a new file and swap it in, so a crash while writing cannot leave half a file behind.
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(data, ProgressJson.Default.ProgressData));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not being able to save (read-only storage) must not stop studying; the progress stays for this run.
        }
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
