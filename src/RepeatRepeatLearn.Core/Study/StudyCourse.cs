using RepeatRepeatLearn.Core.Model;

namespace RepeatRepeatLearn.Core.Study;

/// <summary>
/// Walks through a question pool exam by exam. The pool is put in order once per round
/// (file order or shuffled) and cut into exams of <see cref="StudyOptions.QuestionsPerExam"/>;
/// "next exam" takes the next slice and starts a new round after the last one.
/// </summary>
public sealed class StudyCourse
{
    private readonly Random _random;
    private List<Question> _pool = [];
    private IReadOnlyList<Question> _currentQuestions = [];
    private string _sliceTitle = "";

    public StudyCourse(QuestionPack pack, StudyOptions options, Random? random = null)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(options);
        if (pack.Questions.Count == 0)
            throw new ArgumentException("The pack has no questions.", nameof(pack));

        Pack = pack;
        Options = options;
        _random = random ?? Random.Shared;
        StartRound();
        Current = BuildSliceExam();
    }

    public QuestionPack Pack { get; }

    public StudyOptions Options { get; }

    /// <summary>1 for the first pass through the pool, 2 after starting over, ...</summary>
    public int Round { get; private set; }

    /// <summary>Zero-based index of the current slice of the pool.</summary>
    public int ExamIndex { get; private set; }

    public int ExamCount => (_pool.Count + ExamSize - 1) / ExamSize;

    /// <summary>Questions per exam, after applying "0 = all".</summary>
    public int ExamSize => Options.QuestionsPerExam <= 0 ? _pool.Count : Math.Min(Options.QuestionsPerExam, _pool.Count);

    public Exam Current { get; private set; }

    /// <summary>The study setting, unless the pack asks to keep its own order.</summary>
    private bool ShuffleQuestions => Options.ShuffleQuestions && !Pack.KeepOrder;

    /// <summary>Whether another unseen slice of the pool remains in this round.</summary>
    public bool HasNextExam => ExamIndex + 1 < ExamCount;

    /// <summary>Takes the next slice of the pool, or starts a new round after the last slice.</summary>
    public Exam NextExam()
    {
        if (HasNextExam)
            ExamIndex++;
        else
            StartRound();
        return Current = BuildSliceExam();
    }

    /// <summary>The same questions again (in new random order when shuffling is on).</summary>
    public Exam RepeatExam() =>
        Current = BuildExam($"{_sliceTitle} · again", _currentQuestions);

    /// <summary>Only the questions of the current exam that were not answered right.</summary>
    public Exam RepeatMistakes()
    {
        var mistakes = Current.Mistakes;
        if (mistakes.Count == 0)
            throw new InvalidOperationException("The current exam has no mistakes to repeat.");
        _currentQuestions = mistakes;
        return Current = BuildExam($"{_sliceTitle} · mistakes", mistakes);
    }

    private void StartRound()
    {
        Round++;
        ExamIndex = 0;
        _pool = ShuffleQuestions ? Shuffled(Pack.Questions) : [.. Pack.Questions];
    }

    private Exam BuildSliceExam()
    {
        var size = ExamSize;
        var slice = _pool.Skip(ExamIndex * size).Take(size).ToList();
        _currentQuestions = slice;

        var first = ExamIndex * size + 1;
        var last = first + slice.Count - 1;
        _sliceTitle = ExamCount == 1
            ? "All questions"
            : $"Exam {ExamIndex + 1} of {ExamCount} (questions {first}–{last})";
        if (Round > 1)
            _sliceTitle += $" · round {Round}";

        return BuildExam(_sliceTitle, slice);
    }

    private Exam BuildExam(string title, IReadOnlyList<Question> questions)
    {
        var order = ShuffleQuestions ? Shuffled(questions) : [.. questions];
        return new Exam(title, order.Select(CreateItem).ToList());
    }

    private ExamItem CreateItem(Question q)
    {
        var optionIndexes = Enumerable.Range(0, q.Options.Count).ToList();
        var shuffleOptions = q.ShuffleOptions ?? Options.ShuffleOptions;
        var optionOrder = shuffleOptions ? Shuffled(optionIndexes) : optionIndexes;

        // The right-hand column of a match question is always mixed,
        // otherwise every left item would sit next to its answer.
        var rightOrder = Enumerable.Range(0, q.Pairs.Count).ToList();
        if (rightOrder.Count > 1)
        {
            var mixed = rightOrder;
            for (var attempt = 0; attempt < 10 && mixed.SequenceEqual(rightOrder); attempt++)
                mixed = Shuffled(rightOrder);
            rightOrder = mixed;
        }

        return new ExamItem(q, optionOrder, rightOrder);
    }

    private List<T> Shuffled<T>(IEnumerable<T> items)
    {
        var list = items.ToList();
        _random.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(list));
        return list;
    }
}
