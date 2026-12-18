using System.IO.Enumeration;

namespace RepeatRepeatLearn.Core.Loading;

/// <summary>
/// The files a subject (or a whole library of subjects) is read from. The same loader works on a real folder,
/// on assets bundled with the app or on a zip, depending on the implementation.
/// </summary>
public interface ISubjectFiles
{
    /// <summary>Every file, as a path relative to the root with '/' between folders (e.g. "01-intro/notes.md").</summary>
    IReadOnlyList<string> Paths { get; }

    Task<Stream> OpenAsync(string path, CancellationToken cancellationToken = default);
}

/// <summary>Files in a folder on disk, including its subfolders. Hidden files and folders (".git") are left out.</summary>
public sealed class FolderSubjectFiles : ISubjectFiles
{
    private readonly string _root;

    /// <param name="maxFiles">Stop looking once there are more files than this (someone may pick their whole home folder).</param>
    public FolderSubjectFiles(string root, int maxFiles = int.MaxValue)
    {
        _root = Path.GetFullPath(root);
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false };
        var files = new FileSystemEnumerable<string>(_root, (ref FileSystemEntry entry) => entry.ToFullPath(), options)
        {
            ShouldIncludePredicate = (ref FileSystemEntry entry) => !entry.IsDirectory && !entry.FileName.StartsWith('.'),
            ShouldRecursePredicate = (ref FileSystemEntry entry) => !entry.FileName.StartsWith('.'),
        };
        Paths = files.Take(maxFiles < int.MaxValue ? maxFiles + 1 : maxFiles)
            .Select(f => Path.GetRelativePath(_root, f).Replace('\\', '/'))
            .ToList();
    }

    public IReadOnlyList<string> Paths { get; }

    public Task<Stream> OpenAsync(string path, CancellationToken cancellationToken = default) =>
        Task.FromResult<Stream>(File.OpenRead(Path.Combine(_root, path)));
}

/// <summary>Turning file and folder names into titles and sorting them the way people expect.</summary>
public static class Names
{
    /// <summary>A key that sorts "pack-2" before "pack-10" (every run of digits is padded). Compare it ignoring case.</summary>
    public static string NaturalKey(string name) =>
        System.Text.RegularExpressions.Regex.Replace(name, @"\d+", m => m.Value.PadLeft(10, '0'));

    /// <summary>"analytic-math-1.yaml" → "Analytic Math 1". With <paramref name="dropNumber"/>, "01-basic-terms" → "Basic Terms".</summary>
    public static string Readable(string name, bool dropNumber = false)
    {
        // Only known extensions are cut off, so a folder such as "lecture.1" keeps its name.
        var knownExtension = PackLoader.FormatFromFileName(name) is not null
            || Path.GetExtension(name).Equals(".md", StringComparison.OrdinalIgnoreCase);
        var stem = knownExtension ? Path.GetFileNameWithoutExtension(name) : name;
        if (dropNumber)
        {
            var rest = System.Text.RegularExpressions.Regex.Replace(stem, @"^\d+[-_. ]+", "");
            if (rest.Length > 0)
                stem = rest;
        }

        var words = stem.Split(['-', '_', ' '], StringSplitOptions.RemoveEmptyEntries);
        return words.Length == 0 ? name : string.Join(' ', words.Select(w => char.ToUpperInvariant(w[0]) + w[1..]));
    }
}
