using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using RepeatRepeatLearn.UI.ViewModels;

namespace RepeatRepeatLearn.UI.Views;

public partial class MainView : UserControl
{
    private TopLevel? _topLevel;

    /// <summary>Below this width the sidebar is hidden and is swiped in over the page.</summary>
    private const double NarrowWidth = 700;

    // ---- Swipe to open / close the sidebar on narrow windows ----------------------------
    /// <summary>An opening swipe must start in this part of the window, measured from the left edge.</summary>
    private const double SwipeStartZone = 0.33;

    /// <summary>How far (in pixels) a finger must move sideways before it counts as a swipe.</summary>
    private const double SwipeDistance = 56;

    private Point? _swipeStart;
    private bool _swiped;

    public MainView()
    {
        InitializeComponent();
        Split.SizeChanged += (_, e) => UpdateLayout(e.NewSize.Width);

        // Tunnel + handled events too: the page's buttons and scroll viewers must not hide the swipe from us.
        AddHandler(PointerPressedEvent, OnSwipePressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerMovedEvent, OnSwipeMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, OnSwipeReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerCaptureLostEvent, (_, _) => _swipeStart = null, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    private void OnSwipePressed(object? sender, PointerPressedEventArgs e)
    {
        _swiped = false;
        _swipeStart = null;
        if (DataContext is not MainViewModel { IsPaneOverlay: true } vm)
            return;

        var point = e.GetPosition(this);
        // Opening: the finger starts near the left edge. Closing: anywhere while the sidebar is open.
        if (vm.IsPaneOpen || point.X <= Bounds.Width * SwipeStartZone)
            _swipeStart = point;
    }

    private void OnSwipeMoved(object? sender, PointerEventArgs e)
    {
        if (_swipeStart is not { } start || DataContext is not MainViewModel vm)
            return;

        var delta = e.GetPosition(this) - start;
        if (Math.Abs(delta.Y) > SwipeDistance && Math.Abs(delta.Y) > Math.Abs(delta.X))
        {
            _swipeStart = null; // scrolling the page, not a swipe
            return;
        }
        if (Math.Abs(delta.X) < SwipeDistance || Math.Abs(delta.X) < 2 * Math.Abs(delta.Y))
            return;

        // Right = roll the sidebar out, left = roll it back in.
        vm.IsPaneOpen = delta.X > 0;
        _swiped = true;
        _swipeStart = null;
        e.Handled = true;
    }

    private void OnSwipeReleased(object? sender, PointerReleasedEventArgs e)
    {
        _swipeStart = null;
        if (_swiped)
        {
            // The finger was swiping, not tapping: don't let the button under it fire.
            _swiped = false;
            e.Handled = true;
        }
    }

    private void UpdateLayout(double width)
    {
        if (DataContext is not MainViewModel vm)
            return;

        var narrow = width < NarrowWidth;
        if (narrow == vm.IsPaneOverlay)
            return;

        vm.IsPaneOverlay = narrow;
        // Narrow: no rail at all, the sidebar is swiped in over the page. Wide: a rail that expands in place.
        Split.DisplayMode = narrow ? SplitViewDisplayMode.Overlay : SplitViewDisplayMode.CompactInline;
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
