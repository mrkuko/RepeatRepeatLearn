using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using RepeatRepeatLearn.UI.ViewModels;

namespace RepeatRepeatLearn.UI.Views;

public partial class MainView : UserControl
{
    private TopLevel? _topLevel;

    /// <summary>Below this width the sidebar becomes a rail that opens over the page.</summary>
    private const double NarrowWidth = 700;

    public MainView()
    {
        InitializeComponent();
        Split.SizeChanged += (_, e) => UpdateLayout(e.NewSize.Width);
    }

    private void UpdateLayout(double width)
    {
        if (DataContext is not MainViewModel vm)
            return;

        var narrow = width < NarrowWidth;
        if (narrow == vm.IsPaneOverlay)
            return;

        vm.IsPaneOverlay = narrow;
        Split.DisplayMode = narrow ? SplitViewDisplayMode.CompactOverlay : SplitViewDisplayMode.CompactInline;
        vm.IsPaneOpen = !narrow;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        if (_topLevel is null)
            return;

        if (DataContext is MainViewModel vm)
            vm.Home.StorageProvider = _topLevel.StorageProvider;
        _topLevel.BackRequested += OnBackRequested;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_topLevel is not null)
            _topLevel.BackRequested -= OnBackRequested;
        _topLevel = null;
        base.OnDetachedFromVisualTree(e);
    }

    // Android back button / browser back: step back towards the start page instead of closing.
    private void OnBackRequested(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm && vm.GoBack())
            e.Handled = true;
    }
}
