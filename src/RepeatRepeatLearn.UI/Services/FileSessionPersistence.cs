using System.Text.Json;
using Supabase.Gotrue;
using Supabase.Gotrue.Interfaces;

namespace RepeatRepeatLearn.UI.Services;

/// <summary>
/// Keeps the sign-in session in a file next to the settings, so the learner stays signed in between runs.
/// The file holds the refresh token, so on Linux and macOS only the user may read it.
/// </summary>
public sealed class FileSessionPersistence(string filePath) : IGotrueSessionPersistence<Session>
{
    public void SaveSession(Session session)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            File.WriteAllText(filePath, JsonSerializer.Serialize(session));
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(filePath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not being able to remember the session only means signing in again next time.
        }
    }

    public void DestroySession()
    {
        try
        {
            File.Delete(filePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    public Session? LoadSession()
    {
        try
        {
            return File.Exists(filePath) ? JsonSerializer.Deserialize<Session>(File.ReadAllText(filePath)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }
}
