using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using RepeatRepeatLearn.UI.ViewModels;

namespace RepeatRepeatLearn.UI.Views;

public partial class TopicView : UserControl
{
    /// <summary>How far each topic was scrolled, so coming back continues where the learner stopped (while the app runs).</summary>
    private static readonly Dictionary<string, double> ScrollPositions = new(StringComparer.Ordinal);

    private TopicViewModel? _topic;

    public TopicView()
    {
        InitializeComponent();
        Notes.OpenImage = path => _topic?.OpenNotesFile(path);
        Scroller.ScrollChanged += (_, _) => CheckNotesRead();
    }

    /// <summary>The notes count as read once their end has been on screen.</summary>
    private void CheckNotesRead()
    {
        if (_topic is not { HasNotes: true } topic || topic.NotesRead || !Notes.IsVisible)
            return;
        if (Notes.TranslatePoint(new Point(0, Notes.Bounds.Height), Scroller) is { } end && end.Y <= Scroller.Bounds.Height + 4)
            topic.MarkNotesRead();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Remember();
        if (_topic is not null)
            _topic.ShowQuizzesRequested -= ShowQuizzes;
        _topic = DataContext as TopicViewModel;
        if (_topic is null)
            return;
        _topic.ShowQuizzesRequested += ShowQuizzes;

        // After layout: go to the heading asked for ("Read in notes"), or back to where this topic was left.
        var topic = _topic;
        Dispatcher.UIThread.Post(() =>
        {
            if (!ReferenceEquals(topic, _topic))
                return;
            if (topic.Anchor is not { } anchor || !Notes.ScrollTo(anchor))
                Scroller.Offset = new Vector(0, ScrollPositions.GetValueOrDefault(topic.Key));
            CheckNotesRead(); // short notes are read as soon as they are shown
        }, DispatcherPriority.Background);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Remember();
        base.OnDetachedFromVisualTree(e);
    }

    private void Remember()
    {
        if (_topic is not null)
            ScrollPositions[_topic.Key] = Scroller.Offset.Y;
    }

    private void OnContentsClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: string anchor })
            Notes.ScrollTo(anchor);
    }

    private void ShowQuizzes() => PractiseHeader.BringIntoView();
}
