using Avalonia;

namespace RepeatRepeatLearn.UI.Services;

/// <summary>
/// The reading text size (Settings → Text size): font sizes of questions, answers and notes as app resources,
/// so every page that uses them (DynamicResource) follows the setting at once.
/// </summary>
public static class TextSize
{
    /// <summary>The sizes offered in Settings, as factors of the normal size.</summary>
    public static IReadOnlyList<double> Scales { get; } = [0.9, 1.0, 1.15, 1.3];

    public static IReadOnlyList<string> Names { get; } = ["Small", "Normal", "Large", "Larger"];

    public static double Scale { get; private set; } = 1.0;

    /// <summary>Raised after the size changed (the notes page draws its text again).</summary>
    public static event Action? Changed;

    /// <summary>Questions (20 at the normal size).</summary>
    public const string QuestionFontSize = nameof(QuestionFontSize);

    /// <summary>Options, hints and explanations (14, the theme's normal size).</summary>
    public const string BodyFontSize = nameof(BodyFontSize);

    /// <summary>Answers shown after checking and on flashcards (16).</summary>
    public const string AnswerFontSize = nameof(AnswerFontSize);

    /// <summary>The text of learning notes (15).</summary>
    public const string ReadingFontSize = nameof(ReadingFontSize);

    public static double Reading => 15 * Scale;

    public static void Apply(double scale)
    {
        Scale = Scales.Contains(scale) ? scale : 1.0;
        if (Application.Current is { } app)
        {
            app.Resources[QuestionFontSize] = 20 * Scale;
            app.Resources["QuestionLineHeight"] = 28 * Scale;
            app.Resources[BodyFontSize] = 14 * Scale;
            app.Resources[AnswerFontSize] = 16 * Scale;
            app.Resources[ReadingFontSize] = Reading;
        }
        Changed?.Invoke();
    }
}
