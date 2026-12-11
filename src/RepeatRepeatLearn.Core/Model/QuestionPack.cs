namespace RepeatRepeatLearn.Core.Model;

/// <summary>A set of questions loaded from one or more files.</summary>
public sealed class QuestionPack
{
    public required string Title { get; init; }

    public string? Description { get; init; }

    public required IReadOnlyList<Question> Questions { get; init; }

    /// <summary>
    /// The pack's own "shuffle: false": its questions are always studied in file order, whatever the
    /// study setting says (e.g. a glossary where every term builds on the ones before it).
    /// </summary>
    public bool KeepOrder { get; init; }

    /// <summary>
    /// Problems that did not stop loading, such as a broken question that was skipped.
    /// Shown to the user so the file's author can fix them.
    /// </summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>Joins several packs into one pool; question ids are kept unique.</summary>
    public static QuestionPack Merge(IReadOnlyList<QuestionPack> packs)
    {
        ArgumentOutOfRangeException.ThrowIfZero(packs.Count);
        if (packs.Count == 1)
            return packs[0];

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var questions = new List<Question>();
        foreach (var pack in packs)
        {
            foreach (var q in pack.Questions)
            {
                var id = q.Id;
                if (!ids.Add(id))
                {
                    id = $"{q.Source}#{q.Id}";
                    for (var n = 2; !ids.Add(id); n++)
                        id = $"{q.Source}#{q.Id}~{n}";
                }

                questions.Add(id == q.Id ? q : q with { Id = id });
            }
        }

        return new QuestionPack
        {
            Title = string.Join(" + ", packs.Select(p => p.Title)),
            Description = string.Join("\n\n", packs.Select(p => p.Description).Where(d => !string.IsNullOrWhiteSpace(d))),
            Questions = questions,
            KeepOrder = packs.All(p => p.KeepOrder),
            Warnings = packs.SelectMany(p => p.Warnings).ToList(),
        };
    }
}
