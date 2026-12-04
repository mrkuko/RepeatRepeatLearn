using Avalonia.Platform;
using Avalonia.Platform.Storage;
using RepeatRepeatLearn.Core.Loading;
using RepeatRepeatLearn.Core.Model;

namespace RepeatRepeatLearn.UI.Services;

/// <summary>
/// Somewhere a question file can be read from: a picked file, a path or a bundled asset.
/// Kept after loading so the file can be read again ("Reload") when its author updates it.
/// </summary>
public sealed class PackSource(string name, Func<Task<Stream>> open)
{
    public string Name { get; } = name;

    public async Task<QuestionPack> LoadAsync(CancellationToken cancellationToken = default)
    {
        await using var stream = await open().ConfigureAwait(false);
        return await PackLoader.LoadAsync(stream, Name, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A file chosen in the system file picker (works on desktop and mobile).</summary>
    public static PackSource FromStorageFile(IStorageFile file) => new(file.Name, file.OpenReadAsync);

    public static PackSource FromPath(string path) =>
        new(Path.GetFileName(path), () => Task.FromResult<Stream>(File.OpenRead(path)));

    /// <summary>The demo pack bundled with the app.</summary>
    public static PackSource Demo { get; } = new("demo.yaml",
        () => Task.FromResult(AssetLoader.Open(new Uri("avares://RepeatRepeatLearn.UI/Assets/demo.yaml"))));
}
