using RepeatRepeatLearn.Core.Model;

namespace RepeatRepeatLearn.Core.Progress;

/// <summary>What the learner knows of one question, kept between runs (see <see cref="ProgressBook"/>).</summary>
public sealed class QuestionProgress
{
    /// <summary>How many times the question was answered (first attempts only).</summary>
    public int Seen { get; set; }

    public int Right { get; set; }

    /// <summary>Wrong answers and "I don't know".</summary>
    public int Wrong { get; set; }

    /// <summary>Leitner box: 0 = never answered, 1 = just learned or got wrong … 5 = known for a long time.</summary>
    public int Box { get; set; }

    /// <summary>The day the question should be reviewed again.</summary>
    public DateOnly? Due { get; set; }

    /// <summary>When it was last answered (UTC).</summary>
    public DateTime? LastAnswered { get; set; }

    /// <summary>When this record last changed (UTC), also by a reset. Between devices the newer record wins.</summary>
    public DateTime UpdatedAt { get; set; }
}

/// <summary>What the learner did with a topic beyond its questions.</summary>
public sealed class TopicProgress
{
    /// <summary>The notes were scrolled to their end at least once.</summary>
    public bool NotesRead { get; set; }

    /// <summary>When this record last changed (UTC). Between devices the newer record wins.</summary>
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Everything that is saved: progress per question (by <see cref="Question.Key"/>) and per topic.</summary>
public sealed class ProgressData
{
    public int Version { get; set; } = 1;

    public Dictionary<string, QuestionProgress> Questions { get; set; } = new(StringComparer.Ordinal);

    /// <summary>By "subjectId/topicId".</summary>
    public Dictionary<string, TopicProgress> Topics { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Questions changed on this device and not yet sent to the account (by key).</summary>
    public HashSet<string> PendingQuestions { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Topics changed on this device and not yet sent to the account (by key).</summary>
    public HashSet<string> PendingTopics { get; set; } = new(StringComparer.Ordinal);

    /// <summary>The server's time of the newest question row downloaded; the next download starts after it.</summary>
    public DateTimeOffset? QuestionsPulledUpTo { get; set; }

    /// <summary>The server's time of the newest topic row downloaded.</summary>
    public DateTimeOffset? TopicsPulledUpTo { get; set; }
}

/// <summary>Counts for a set of questions, e.g. a topic or a whole subject.</summary>
/// <param name="Seen">Answered at least once.</param>
/// <param name="Mastered">In box <see cref="ProgressBook.MasteredBox"/> or higher.</param>
/// <param name="Due">Due for review today (or overdue).</param>
public readonly record struct ProgressSummary(int Total, int Seen, int Mastered, int Due)
{
    /// <summary>Mastered questions as a share of all, 0–1.</summary>
    public double MasteredShare => Total == 0 ? 0 : (double)Mastered / Total;
}

/// <summary>
/// Learning progress with spaced repetition (Leitner boxes). A right answer moves a question up one box and schedules it
/// further away (1, 2, 4, 8, 16 days); a wrong one puts it back into box 1. Answering a question again before it is due
/// counts as practice but does not move it up, so repeating an exam on the same day cannot "master" it.
/// </summary>
public sealed class ProgressBook
{
    /// <summary>Days until the next review, for boxes 1 to 5.</summary>
    public static IReadOnlyList<int> IntervalDays { get; } = [1, 2, 4, 8, 16];

    public const int MaxBox = 5;

    /// <summary>A question counts as mastered from this box on: right three times in a row, days apart.</summary>
    public const int MasteredBox = 3;

    private readonly Func<DateTime> _now;

    /// <param name="clock">The current local time; tests pass their own.</param>
    public ProgressBook(ProgressData? data = null, Func<DateTime>? clock = null)
    {
        Data = data ?? new ProgressData();
        _now = clock ?? (() => DateTime.Now);
        // Progress saved before syncing existed has no change time: its last answer is the best guess.
        foreach (var p in Data.Questions.Values.Where(p => p.UpdatedAt == default))
            p.UpdatedAt = p.LastAnswered ?? DateTime.UnixEpoch;
    }

    /// <summary>Now in UTC, to the microsecond: the database keeps no finer times, and a record must look the same after a round trip.</summary>
    private DateTime UtcNow
    {
        get
        {
            var now = _now().ToUniversalTime();
            return new DateTime(now.Ticks - now.Ticks % 10, DateTimeKind.Utc);
        }
    }

    public ProgressData Data { get; }

    public DateOnly Today => DateOnly.FromDateTime(_now());

    /// <summary>The question's progress; null when it was never answered (or was reset).</summary>
    public QuestionProgress? Get(Question question) =>
        Data.Questions.GetValueOrDefault(question.Key) is { Seen: > 0 } p ? p : null;

    /// <summary>Records the first answer of a question in an exam.</summary>
    public void Record(Question question, bool correct)
    {
        ArgumentNullException.ThrowIfNull(question);
        if (!Data.Questions.TryGetValue(question.Key, out var p))
            Data.Questions[question.Key] = p = new QuestionProgress();

        var due = p.Box == 0 || p.Due is not { } d || d <= Today;
        p.Seen++;
        if (correct)
        {
            p.Right++;
            if (due)
            {
                p.Box = Math.Min(MaxBox, p.Box + 1);
                p.Due = Today.AddDays(IntervalDays[p.Box - 1]);
            }
        }
        else
        {
            p.Wrong++;
            p.Box = 1;
            p.Due = Today.AddDays(IntervalDays[0]);
        }
        p.LastAnswered = p.UpdatedAt = UtcNow;
        Data.PendingQuestions.Add(question.Key);
    }

    public bool IsDue(Question question) => Get(question) is { Box: > 0, Due: { } due } && due <= Today;

    public bool IsMastered(Question question) => Get(question)?.Box >= MasteredBox;

    public ProgressSummary Summarize(IEnumerable<Question> questions)
    {
        int total = 0, seen = 0, mastered = 0, due = 0;
        foreach (var q in Distinct(questions))
        {
            total++;
            if (Get(q) is not { Seen: > 0 } p)
                continue;
            seen++;
            if (p.Box >= MasteredBox)
                mastered++;
            if (p.Due is { } d && d <= Today)
                due++;
        }
        return new ProgressSummary(total, seen, mastered, due);
    }

    /// <summary>The questions due for review today, the longest overdue first.</summary>
    public IReadOnlyList<Question> DueQuestions(IEnumerable<Question> questions) =>
        Distinct(questions).Where(IsDue).OrderBy(q => Get(q)!.Due).ThenBy(q => Get(q)!.Box).ToList();

    /// <summary>The questions answered wrong most often (at least once), worst first, at most <paramref name="max"/>.</summary>
    public IReadOnlyList<Question> WeakSpots(IEnumerable<Question> questions, int max) =>
        Distinct(questions)
            .Select(q => (Question: q, Progress: Get(q)))
            .Where(x => x.Progress is { Wrong: > 0 })
            .OrderByDescending(x => (double)x.Progress!.Wrong / x.Progress.Seen)
            .ThenByDescending(x => x.Progress!.Wrong)
            .ThenBy(x => x.Progress!.Box)
            .Take(max)
            .Select(x => x.Question)
            .ToList();

    /// <summary>
    /// Forgets everything about these questions (and, with <paramref name="topicKeys"/>, about those topics). What was
    /// known is replaced by an empty record rather than removed, so the reset reaches the learner's other devices too.
    /// </summary>
    public void Reset(IEnumerable<Question> questions, IEnumerable<string>? topicKeys = null)
    {
        var now = UtcNow;
        foreach (var key in questions.Select(q => q.Key).Where(Data.Questions.ContainsKey))
        {
            Data.Questions[key] = new QuestionProgress { UpdatedAt = now };
            Data.PendingQuestions.Add(key);
        }
        foreach (var key in (topicKeys ?? []).Where(Data.Topics.ContainsKey))
        {
            Data.Topics[key] = new TopicProgress { UpdatedAt = now };
            Data.PendingTopics.Add(key);
        }
    }

    public bool NotesRead(string topicKey) => Data.Topics.GetValueOrDefault(topicKey)?.NotesRead == true;

    /// <summary>Marks a topic's notes as read; false when they already were (nothing to save).</summary>
    public bool MarkNotesRead(string topicKey)
    {
        if (NotesRead(topicKey))
            return false;
        if (!Data.Topics.TryGetValue(topicKey, out var t))
            Data.Topics[topicKey] = t = new TopicProgress();
        t.NotesRead = true;
        t.UpdatedAt = UtcNow;
        Data.PendingTopics.Add(topicKey);
        return true;
    }

    // ---- Syncing with the account -------------------------------------------------------------

    /// <summary>
    /// Takes in a question record from the account: it replaces the local one when it is newer. A local record that is
    /// newer stays and is marked to be sent. Returns true when something changed here.
    /// </summary>
    public bool MergeRemote(string key, QuestionProgress remote)
    {
        if (Data.Questions.TryGetValue(key, out var local) && local.UpdatedAt >= remote.UpdatedAt)
        {
            if (local.UpdatedAt > remote.UpdatedAt)
                Data.PendingQuestions.Add(key);
            return false;
        }
        Data.Questions[key] = remote;
        Data.PendingQuestions.Remove(key);
        return true;
    }

    /// <summary>Like <see cref="MergeRemote(string, QuestionProgress)"/>, for a topic record.</summary>
    public bool MergeRemote(string key, TopicProgress remote)
    {
        if (Data.Topics.TryGetValue(key, out var local) && local.UpdatedAt >= remote.UpdatedAt)
        {
            if (local.UpdatedAt > remote.UpdatedAt)
                Data.PendingTopics.Add(key);
            return false;
        }
        Data.Topics[key] = remote;
        Data.PendingTopics.Remove(key);
        return true;
    }

    /// <summary>Marks everything as not yet sent, e.g. a guest's progress that is moved into an account.</summary>
    public void MarkAllPending()
    {
        Data.PendingQuestions.UnionWith(Data.Questions.Keys);
        Data.PendingTopics.UnionWith(Data.Topics.Keys);
        Data.QuestionsPulledUpTo = Data.TopicsPulledUpTo = null;
    }

    /// <summary>A question that appears twice (e.g. a quiz listed in two places) is counted once.</summary>
    private static IEnumerable<Question> Distinct(IEnumerable<Question> questions) => questions.DistinctBy(q => q.Key);
}
