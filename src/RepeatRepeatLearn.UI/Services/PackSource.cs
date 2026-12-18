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

    /// <summary>A .rrl or .zip file: a subject to import, not a question file.</summary>
    public bool IsArchive => SubjectStore.IsArchive(Name);

    public Task<Stream> OpenAsync() => open();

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
    public static PackSource Demo { get; } = Asset("demo.yaml");

    /// <summary>
    /// Loose packs bundled from the top level of the git-ignored subjects/ folder, offered in the Library with one tap.
    /// Files in subfolders belong to subject folders and are not listed here.
    /// Found at run time, so a build without that folder simply has none. "analytic-math-1.yaml" is shown as "Analytic Math 1".
    /// </summary>
    public static IReadOnlyList<BundledPack> Subjects => _subjects ??= FindSubjects();

    private static List<BundledPack>? _subjects;

    private static List<BundledPack> FindSubjects() =>
        AssetSubjectFiles.Subjects.Paths
            .Where(file => !file.Contains('/') && PackLoader.FormatFromFileName(file) is not null)
            .OrderBy(Names.NaturalKey, StringComparer.OrdinalIgnoreCase)
            .Select(file => new BundledPack(Names.Readable(file), Asset($"Subjects/{file}")))
            .ToList();

    private static PackSource Asset(string file) => new(Path.GetFileName(file),
        () => Task.FromResult(AssetLoader.Open(new Uri($"avares://RepeatRepeatLearn.UI/Assets/{file}"))));
}

/// <summary>A question pack that ships with the app.</summary>
public sealed record BundledPack(string Name, PackSource Source);
