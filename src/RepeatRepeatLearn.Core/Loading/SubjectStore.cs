using System.IO.Compression;
using RepeatRepeatLearn.Core.Model;

namespace RepeatRepeatLearn.Core.Loading;

/// <summary>A subject could not be imported; <see cref="Exception.Message"/> is meant for the user.</summary>
public sealed class SubjectImportException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>A subject that was read and checked but is not in the library yet: commit or discard it.</summary>
/// <param name="Folder">Where its files wait.</param>
public sealed record StagedSubject(Subject Subject, string Folder);

/// <summary>
/// The subjects the learner imported: one folder per subject, named by the subject's id, in the app's data.
/// An import is two steps, so the app can ask before replacing: staging copies the files next to the library and checks
/// them, committing swaps them in. A failed or cancelled import therefore never touches a subject already there.
/// </summary>
public sealed class SubjectStore(string root)
{
    /// <summary>An archive with a subject folder inside: a zip under its own name.</summary>
    public const string ArchiveExtension = ".rrl";

    /// <summary>Far more than any course needs; stops a wrong folder or a malicious zip from filling the disk.</summary>
    public const int MaxFiles = 5000;

    private const string StagingPrefix = ".staging-";
    private const string ReplacedPrefix = ".replaced-";

    private static readonly string[] PictureExtensions = [".png", ".jpg", ".jpeg", ".gif", ".webp", ".svg"];

    public string Root { get; } = Path.GetFullPath(root);

    /// <summary>The most bytes one subject may have (unpacked).</summary>
    public long MaxBytes { get; init; } = 300L * 1024 * 1024;

    public static bool IsArchive(string fileName) =>
        Path.GetExtension(fileName).ToLowerInvariant() is ArchiveExtension or ".zip";

    /// <summary>The ids of the imported subjects.</summary>
    public IReadOnlyList<string> Ids => !Directory.Exists(Root)
        ? []
        : Directory.EnumerateDirectories(Root).Select(d => Path.GetFileName(d)).Where(name => !name.StartsWith('.')).ToList();

    public bool Contains(string id) => Ids.Contains(id);

    public Task<Subject> LoadAsync(string id, CancellationToken cancellationToken = default) =>
        SubjectLoader.LoadSubjectAsync(new FolderSubjectFiles(Path.Combine(Root, id)), id: id, cancellationToken: cancellationToken);

    // ---- Importing --------------------------------------------------------------------------

    /// <summary>Unpacks and checks a .rrl or .zip file.</summary>
    /// <param name="fileName">The archive's name: the subject's id when the archive has no folder around the subject.</param>
    /// <exception cref="SubjectImportException">It is not an archive, or there is no subject in it.</exception>
    public async Task<StagedSubject> StageArchiveAsync(Stream archive, string fileName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(archive);
        Directory.CreateDirectory(Root);
        // A zip is read from its end, which a stream from another Android app cannot do: work on a copy.
        await using var copy = new FileStream(Path.Combine(Root, StagingPrefix + Guid.NewGuid().ToString("N") + ".zip"), FileMode.CreateNew,
            FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.DeleteOnClose | FileOptions.Asynchronous);
        await CopyAsync(archive, copy, MaxBytes, cancellationToken).ConfigureAwait(false);
        copy.Position = 0;

        try
        {
            await using var zip = new ZipArchive(copy, ZipArchiveMode.Read);
            return await StageAsync(new ZipSubjectFiles(zip), fileName, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidDataException ex)
        {
            throw new SubjectImportException("This is not a .rrl or .zip file, or it is damaged.", ex);
        }
    }

    /// <summary>Copies and checks a subject folder.</summary>
    /// <exception cref="SubjectImportException">There is no subject in the folder.</exception>
    public Task<StagedSubject> StageFolderAsync(string folder, CancellationToken cancellationToken = default)
    {
        folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        return StageAsync(new FolderSubjectFiles(folder, MaxFiles), Path.GetFileName(folder), cancellationToken);
    }

    private async Task<StagedSubject> StageAsync(ISubjectFiles source, string name, CancellationToken cancellationToken)
    {
        // Only what a subject is made of: no PDFs, programs or other things that happen to lie next to it.
        var content = source.Paths.Where(IsSubjectFile).ToList();
        if (source.Paths.Count > MaxFiles)
            throw new SubjectImportException($"There are more than {MaxFiles} files here. Choose the folder of one subject.");

        var subjectRoot = FindSubjectRoot(content);
        var id = IdFrom(subjectRoot.Length > 0 ? subjectRoot.TrimEnd('/').Split('/')[^1] : name);

        var staging = Path.Combine(Root, StagingPrefix + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            var left = MaxBytes;
            foreach (var path in content.Where(p => p.StartsWith(subjectRoot, StringComparison.Ordinal)))
            {
                var target = Path.GetFullPath(Path.Combine(staging, path[subjectRoot.Length..]));
                if (!target.StartsWith(staging + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                    throw new SubjectImportException($"The file '{path}' points outside the subject, so nothing was imported.");

                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                await using var from = await source.OpenAsync(path, cancellationToken).ConfigureAwait(false);
                await using var to = File.Create(target);
                left -= await CopyAsync(from, to, left, cancellationToken).ConfigureAwait(false);
            }

            var subject = await SubjectLoader.LoadSubjectAsync(new FolderSubjectFiles(staging), id: id, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            if (subject.Topics.Count == 0)
                throw new SubjectImportException("No subject was found here: it needs folders with notes.md or question files in them." +
                    string.Concat(subject.Warnings.Take(3).Select(w => "\n" + w)));
            return new StagedSubject(subject, staging);
        }
        catch
        {
            TryDelete(staging);
            throw;
        }
    }

    /// <summary>Puts a staged subject into the library, in place of the one with the same id if there is one.</summary>
    public async Task<Subject> CommitAsync(StagedSubject staged, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(staged);
        var id = staged.Subject.Id;
        var target = Path.Combine(Root, id);
        var replaced = Path.Combine(Root, ReplacedPrefix + id);

        if (Directory.Exists(target))
        {
            if (Directory.Exists(replaced))
                Directory.Delete(replaced, recursive: true);
            Directory.Move(target, replaced);
        }
        try
        {
            Directory.Move(staged.Folder, target);
        }
        catch
        {
            if (Directory.Exists(replaced))
                Directory.Move(replaced, target);
            throw;
        }
        TryDelete(replaced);
        return await LoadAsync(id, cancellationToken).ConfigureAwait(false);
    }

    public static void Discard(StagedSubject staged)
    {
        ArgumentNullException.ThrowIfNull(staged);
        TryDelete(staged.Folder);
    }

    /// <summary>Deletes an imported subject's files. Its progress is kept elsewhere and stays.</summary>
    public void Remove(string id)
    {
        if (Contains(id))
            Directory.Delete(Path.Combine(Root, id), recursive: true);
    }

    /// <summary>At start-up: tidies up after an import that was interrupted (the app was closed or crashed).</summary>
    public void CleanUp()
    {
        try
        {
            if (!Directory.Exists(Root))
                return;
            foreach (var folder in Directory.EnumerateDirectories(Root, ReplacedPrefix + "*").ToList())
            {
                // Interrupted between the two moves of a commit: the old version is the only one, put it back.
                var target = Path.Combine(Root, Path.GetFileName(folder)[ReplacedPrefix.Length..]);
                if (Directory.Exists(target))
                    TryDelete(folder);
                else
                    Directory.Move(folder, target);
            }
            // Not the fresh ones: another window of the app may be importing right now.
            foreach (var folder in Directory.EnumerateDirectories(Root, StagingPrefix + "*").ToList())
                if (Directory.GetCreationTimeUtc(folder) < DateTime.UtcNow.AddDays(-1))
                    TryDelete(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Leftovers only cost disk space.
        }
    }

    // ---- Helpers ----------------------------------------------------------------------------

    private static bool IsSubjectFile(string path)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        return PackLoader.SupportedExtensions.Contains(extension) || extension == ".md" || PictureExtensions.Contains(extension);
    }

    /// <summary>
    /// Where the subject starts: "" or the folder(s) around it ("analytic-math/"), as zipping a folder usually puts the folder
    /// itself into the zip. A single folder is the subject if it has a subject file or topic folders in it; otherwise it is a topic.
    /// </summary>
    internal static string FindSubjectRoot(IReadOnlyList<string> paths)
    {
        var root = "";
        while (true)
        {
            var inner = paths.Where(p => p.StartsWith(root, StringComparison.Ordinal)).Select(p => p[root.Length..].Split('/')).ToList();
            if (inner.Any(p => p.Length == 1 && PackLoader.FormatFromFileName(p[0]) is not null))
                return root;
            var folders = inner.Where(p => p.Length > 1).Select(p => p[0]).Distinct().ToList();
            if (folders.Count != 1)
                return root;
            var isAround = inner.Any(p =>
                p.Length == 2 && SubjectManifests.IsManifest(p[1], SubjectManifests.SubjectFileStem)
                || p.Length > 2 && (PackLoader.FormatFromFileName(p[^1]) is not null || p[^1].EndsWith(".md", StringComparison.OrdinalIgnoreCase)));
            if (!isAround)
                return root;
            root += folders[0] + "/";
        }
    }

    /// <summary>
    /// A subject's id from a folder or archive name. "analytic-math (1).rrl", a second download of the same file, is still
    /// "analytic-math", so it updates the subject and finds its progress.
    /// </summary>
    internal static string IdFrom(string name)
    {
        var stem = IsArchive(name) ? Path.GetFileNameWithoutExtension(name) : name;
        stem = System.Text.RegularExpressions.Regex.Replace(stem, @"\s*\(\d+\)$", "");
        var id = string.Concat(stem.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.' or ' ' ? c : '-')).Trim(' ', '.');
        if (id.Length > 80)
            id = id[..80].Trim(' ', '.');
        return id.Length == 0 ? "subject" : id;
    }

    /// <summary>Copies at most <paramref name="limit"/> bytes; counts what really comes out, as a zip can lie about sizes.</summary>
    private async Task<long> CopyAsync(Stream from, Stream to, long limit, CancellationToken cancellationToken)
    {
        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = await from.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            total += read;
            if (total > limit)
                throw new SubjectImportException($"This is too big: a subject can have at most {MaxBytes / (1024 * 1024)} MB.");
            await to.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }
        return total;
    }

    private static void TryDelete(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Cleaned up at the next start.
        }
    }

    /// <summary>The files of a zip, without hidden ones and what macOS adds.</summary>
    private sealed class ZipSubjectFiles : ISubjectFiles
    {
        private readonly Dictionary<string, ZipArchiveEntry> _entries = new(StringComparer.Ordinal);

        public ZipSubjectFiles(ZipArchive zip)
        {
            foreach (var entry in zip.Entries)
            {
                // Some Windows programs write '\' between folders.
                var name = entry.FullName.Replace('\\', '/');
                var parts = name.Split('/', StringSplitOptions.RemoveEmptyEntries).Where(p => p != ".").ToList();
                if (name.EndsWith('/') || parts.Count == 0 || parts.Any(p => p == "__MACOSX" || p.StartsWith('.') && p != ".."))
                    continue;
                if (entry.IsEncrypted)
                    throw new SubjectImportException("This file is protected by a password, which is not supported.");
                _entries[string.Join('/', parts)] = entry;
            }
            Paths = _entries.Keys.ToList();
        }

        public IReadOnlyList<string> Paths { get; }

        public Task<Stream> OpenAsync(string path, CancellationToken cancellationToken = default) => _entries[path].OpenAsync(cancellationToken);
    }
}
