using Avalonia.Platform;
using RepeatRepeatLearn.Core.Loading;

namespace RepeatRepeatLearn.UI.Services;

/// <summary>
/// Subject files bundled into the app (see RepeatRepeatLearn.UI.csproj): your own subjects/ folder and the demo subject.
/// Found at run time, so a build without subjects/ simply has none.
/// </summary>
public sealed class AssetSubjectFiles : ISubjectFiles
{
    private const string AssetRoot = "avares://RepeatRepeatLearn.UI/Assets/";

    private readonly string _base;

    private AssetSubjectFiles(string folder)
    {
        _base = $"{AssetRoot}{folder}/";
        var prefix = $"/Assets/{folder}/";
        Paths = AssetLoader.GetAssets(new Uri(_base), null)
            .Select(uri => Uri.UnescapeDataString(uri.AbsolutePath))
            .Where(path => path.StartsWith(prefix, StringComparison.Ordinal))
            .Select(path => path[prefix.Length..])
            .ToList();
    }

    /// <summary>Everything bundled from subjects/: loose packs on the top level, subject folders below it.</summary>
    public static AssetSubjectFiles Subjects => _subjects ??= new AssetSubjectFiles("Subjects");

    /// <summary>The demo subject from samples/demo-subject.</summary>
    public static AssetSubjectFiles Demo => _demo ??= new AssetSubjectFiles("DemoSubject");

    private static AssetSubjectFiles? _subjects;
    private static AssetSubjectFiles? _demo;

    public IReadOnlyList<string> Paths { get; }

    public Task<Stream> OpenAsync(string path, CancellationToken cancellationToken = default) =>
        Task.FromResult(AssetLoader.Open(new Uri(_base + path)));
}
