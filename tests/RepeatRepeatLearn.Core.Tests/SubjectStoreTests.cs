using System.IO.Compression;
using System.Text;
using RepeatRepeatLearn.Core.Loading;
using RepeatRepeatLearn.Core.Model;

namespace RepeatRepeatLearn.Core.Tests;

/// <summary>Importing subjects from folders and .rrl files into the app's own library folder.</summary>
public sealed class SubjectStoreTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("rrl-store-").FullName;
    private readonly SubjectStore _store;

    public SubjectStoreTests() => _store = new SubjectStore(Path.Combine(_temp, "library"));

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string Demo => Path.Combine(AppContext.BaseDirectory, "samples", "demo-subject");

    private const string Quiz = "title: Quiz\nquestions:\n  - {id: a, question: q, answer: a}\n";

    private static MemoryStream Zip(params (string Path, string Content)[] files)
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (path, content) in files)
            {
                using var entry = zip.CreateEntry(path).Open();
                entry.Write(Encoding.UTF8.GetBytes(content));
            }
        stream.Position = 0;
        return stream;
    }

    private async Task<Subject> Import(Stream archive, string name) =>
        await _store.CommitAsync(await _store.StageArchiveAsync(archive, name, Token), Token);

    /// <summary>Everything in the library folder, also hidden leftovers of imports.</summary>
    private string[] Entries => Directory.Exists(_store.Root)
        ? Directory.EnumerateFileSystemEntries(_store.Root).Select(e => Path.GetFileName(e)!).ToArray()
        : [];

    [Fact]
    public async Task A_folder_is_copied_and_keeps_the_progress_keys()
    {
        var staged = await _store.StageFolderAsync(Demo + Path.DirectorySeparatorChar, Token);
        Assert.Empty(_store.Ids); // not in the library before it is committed

        var imported = await _store.CommitAsync(staged, Token);
        var original = await SubjectLoader.LoadSubjectAsync(new FolderSubjectFiles(Demo), id: "demo-subject", cancellationToken: Token);

        Assert.Equal(["demo-subject"], _store.Ids);
        Assert.Equal(["demo-subject"], Entries);
        Assert.Equal(original.Title, imported.Title);
        Assert.Empty(imported.Warnings);
        Assert.Equal(original.Questions.Select(q => q.Key), imported.Questions.Select(q => q.Key));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_archive_works_with_and_without_the_folder_around_it(bool folderInside)
    {
        var file = Path.Combine(_temp, "demo-subject.rrl");
        await ZipFile.CreateFromDirectoryAsync(Demo, file, CompressionLevel.Fastest, folderInside, Token);

        await using var stream = File.OpenRead(file);
        var subject = await Import(stream, folderInside ? "renamed.rrl" : "demo-subject.rrl");

        Assert.Equal("demo-subject", subject.Id);
        Assert.Equal(2, subject.Topics.Count);
        Assert.Equal("demo-subject/02-water/flashcards.yaml#boiling", subject.Topics[1].Quizzes[0].Pack.Questions[0].Key);
        Assert.Equal(["demo-subject"], Entries);
    }

    [Fact]
    public async Task Importing_again_replaces_the_subject_and_its_old_files()
    {
        await Import(Zip(("01-a/quiz.yaml", Quiz), ("02-b/quiz.yaml", Quiz)), "math.rrl");
        var staged = await _store.StageArchiveAsync(Zip(("01-a/quiz.yaml", Quiz), ("03-c/notes.md", "# C")), "math (1).rrl", Token);

        Assert.Equal("math", staged.Subject.Id);
        Assert.Equal(["01-a", "02-b"], (await _store.LoadAsync("math", Token)).Topics.Select(t => t.Id)); // untouched until committed

        var updated = await _store.CommitAsync(staged, Token);
        Assert.Equal(["01-a", "03-c"], updated.Topics.Select(t => t.Id));
        Assert.Equal(["math"], Entries);
    }

    [Fact]
    public async Task A_discarded_import_leaves_nothing_behind()
    {
        SubjectStore.Discard(await _store.StageArchiveAsync(Zip(("01-a/quiz.yaml", Quiz)), "math.rrl", Token));
        Assert.Empty(Entries);
    }

    [Fact]
    public async Task Only_files_a_subject_is_made_of_are_copied()
    {
        var subject = await Import(Zip(("01-a/notes.md", "![g](img/graf.png)"), ("01-a/img/graf.png", "png"), ("01-a/lecture.pdf", "pdf"),
            ("01-a/run.sh", "sh"), ("__MACOSX/01-a/._notes.md", "x"), (".git/config.yaml", "x")), "math.zip");

        Assert.Equal(["01-a/img/graf.png", "01-a/notes.md"], subject.Files!.Paths.Order(StringComparer.Ordinal));
        Assert.NotNull(subject.OpenNotesFile(subject.Topics[0].Notes!, "img/graf.png", Token));
    }

    [Fact]
    public async Task Windows_separators_in_a_zip_are_understood()
    {
        var subject = await Import(Zip((@"math\01-a\notes.md", "# A"), (@"math\01-a\quiz.yaml", Quiz)), "x.zip");
        Assert.Equal("math", subject.Id);
        Assert.Equal("01-a", Assert.Single(subject.Topics).Id);
    }

    [Fact]
    public async Task Files_pointing_outside_are_refused()
    {
        var error = await Assert.ThrowsAsync<SubjectImportException>(() =>
            _store.StageArchiveAsync(Zip(("01-a/quiz.yaml", Quiz), ("../../evil.yaml", Quiz)), "math.rrl", Token));
        Assert.Contains("outside", error.Message);
        Assert.False(File.Exists(Path.Combine(_temp, "evil.yaml")));
        Assert.Empty(Entries);
    }

    [Fact]
    public async Task What_is_not_a_subject_is_refused()
    {
        await Assert.ThrowsAsync<SubjectImportException>(() => _store.StageArchiveAsync(new MemoryStream("no zip"u8.ToArray()), "a.rrl", Token));
        await Assert.ThrowsAsync<SubjectImportException>(() => _store.StageArchiveAsync(Zip(("photo.png", "x")), "a.zip", Token));
        await Assert.ThrowsAsync<SubjectImportException>(() => _store.StageArchiveAsync(Zip(), "a.zip", Token));
        Assert.Empty(Entries);
    }

    [Fact]
    public async Task Too_big_is_refused_by_the_real_size()
    {
        var small = new SubjectStore(_store.Root) { MaxBytes = 20_000 };
        // Compresses to almost nothing, like a zip bomb.
        var bomb = Zip(("01-a/quiz.yaml", Quiz), ("01-a/notes.md", new string('a', 50_000)));
        Assert.True(bomb.Length < 20_000);
        var error = await Assert.ThrowsAsync<SubjectImportException>(() => small.StageArchiveAsync(bomb, "a.rrl", Token));
        Assert.Contains("too big", error.Message);
        Assert.Empty(Entries);
    }

    [Fact]
    public async Task Too_many_files_are_refused()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_temp, "home", "01-a")).FullName;
        for (var i = 0; i <= SubjectStore.MaxFiles; i++)
            File.WriteAllText(Path.Combine(folder, $"{i}.txt"), "");
        var error = await Assert.ThrowsAsync<SubjectImportException>(() => _store.StageFolderAsync(Path.Combine(_temp, "home"), Token));
        Assert.Contains("more than", error.Message);
    }

    [Fact]
    public async Task Remove_deletes_only_that_subject()
    {
        await Import(Zip(("01-a/quiz.yaml", Quiz)), "math.rrl");
        await Import(Zip(("01-a/quiz.yaml", Quiz)), "physics.rrl");
        _store.Remove("math");
        _store.Remove("..");
        _store.Remove("not-there");
        Assert.Equal(["physics"], _store.Ids);
    }

    [Fact]
    public async Task Clean_up_restores_a_subject_whose_replacement_was_interrupted()
    {
        await Import(Zip(("01-a/quiz.yaml", Quiz)), "math.rrl");
        Directory.Move(Path.Combine(_store.Root, "math"), Path.Combine(_store.Root, ".replaced-math"));
        Assert.Empty(_store.Ids);

        _store.CleanUp();
        Assert.Equal(["math"], _store.Ids);
        Assert.Single((await _store.LoadAsync("math", Token)).Topics);
    }

    [Theory]
    [InlineData("", "01-a/quiz.yaml", "02-b/notes.md")] // two topics: the subject itself
    [InlineData("", "01-a/quiz.yaml", "01-a/notes.md", "01-a/img/x.png")] // a single topic
    [InlineData("math/", "math/subject.yaml", "math/01-a/quiz.yaml")]
    [InlineData("math/", "math/01-a/quiz.yaml")]
    [InlineData("down/math/", "down/math/01-a/quiz.yaml", "down/math/02-b/quiz.yaml")]
    [InlineData("", "extra.yaml", "01-a/quiz.yaml")]
    public void The_subject_is_found_inside_the_folders_around_it(string expected, params string[] paths) =>
        Assert.Equal(expected, SubjectStore.FindSubjectRoot(paths));

    [Theory]
    [InlineData("analytic-math.rrl", "analytic-math")]
    [InlineData("analytic-math (2).zip", "analytic-math")]
    [InlineData("lecture.1", "lecture.1")]
    [InlineData("Základy štatistiky", "Základy štatistiky")]
    [InlineData("a:b,c?.rrl", "a-b-c-")]
    [InlineData("..", "subject")]
    public void Ids_come_from_names(string name, string id) => Assert.Equal(id, SubjectStore.IdFrom(name));
}
