using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using RepeatRepeatLearn.UI.ViewModels;

namespace RepeatRepeatLearn.UI.Views;

public partial class QuizView : UserControl
{
    private TopLevel? _topLevel;

    public QuizView() => InitializeComponent();

    // Keys are taken from the whole window, so Enter keeps working after the focused
    // button (e.g. "Check answer") disappears. Keys a control already used are left alone.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        _topLevel?.AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _topLevel?.RemoveHandler(KeyDownEvent, OnKeyDown);
        _topLevel = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not QuizViewModel vm || e.KeyModifiers != KeyModifiers.None)
            return;

        if (e.Key is Key.Enter or Key.Return)
        {
            vm.PrimaryCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key is >= Key.D1 and <= Key.D9 or >= Key.NumPad1 and <= Key.NumPad9
                 && vm.Current is ChoiceQuestionViewModel
                 && e.Source is not TextBox)
        {
            var number = e.Key >= Key.NumPad1 ? e.Key - Key.NumPad1 + 1 : e.Key - Key.D1 + 1;
            vm.ChooseOptionCommand.Execute(number.ToString());
            e.Handled = true;
        }
    }

    /// <summary>Puts the cursor into the answer box of a typed-answer question.</summary>
    private void FocusWhenShown(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is TextBox box)
            Dispatcher.UIThread.Post(() => box.Focus(), DispatcherPriority.Background);
    }
}
