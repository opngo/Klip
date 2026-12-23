using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;

namespace Klip.Views;

/// <summary>
/// Shows a vertical scroll bar only while scrolling or while the pointer is at its edge. WinUI alone keeps
/// it visible when "Always show scrollbars" is on in Windows, or whenever the pointer is somewhere over the list.
/// </summary>
public static class AutoHideScrollBar
{
    private const double Edge = 20;
    private static readonly TimeSpan Linger = TimeSpan.FromMilliseconds(900);

    /// <param name="owner">A <see cref="ScrollViewer"/>, or a control with one inside, such as a list.</param>
    public static void Attach(FrameworkElement owner)
    {
        if (owner.IsLoaded) Hook(owner);
        else owner.Loaded += OnLoaded;

        static void OnLoaded(object sender, RoutedEventArgs e)
        {
            var element = (FrameworkElement)sender;
            element.Loaded -= OnLoaded;
            Hook(element);
        }
    }

    private static void Hook(FrameworkElement owner)
    {
        if (Find<ScrollViewer>(owner) is not { } viewer) return;
        ScrollBar? bar = null;
        var shown = false;
        var atEdge = false;
        var timer = viewer.DispatcherQueue.CreateTimer();
        timer.Interval = Linger;
        timer.IsRepeating = false;
        timer.Tick += (_, _) => { if (!atEdge) Show(false); };
        viewer.LayoutUpdated += HideOnce; // The bar may be created later than the viewer.

        viewer.ViewChanged += (_, _) => { Show(true); timer.Start(); };
        viewer.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler((_, e) =>
        {
            var near = viewer.ScrollableHeight > 0 && e.GetCurrentPoint(viewer).Position.X >= viewer.ActualWidth - Edge;
            if (near == atEdge) return;
            atEdge = near;
            if (near) Show(true);
            else timer.Start();
        }), true);
        viewer.AddHandler(UIElement.PointerExitedEvent, new PointerEventHandler((_, _) => { atEdge = false; timer.Start(); }), true);

        void HideOnce(object? sender, object e)
        {
            if (Bar() is not { } created) return;
            viewer.LayoutUpdated -= HideOnce;
            if (!shown) created.Opacity = 0;
        }

        ScrollBar? Bar() => bar ??= Find<ScrollBar>(viewer, b => b.Orientation == Orientation.Vertical);

        void Show(bool show)
        {
            if (shown == show || Bar() is not { } target) return;
            shown = show;
            var animation = new DoubleAnimation { From = target.Opacity, To = show ? 1 : 0, Duration = TimeSpan.FromMilliseconds(show ? 80 : 200) };
            Storyboard.SetTarget(animation, target);
            Storyboard.SetTargetProperty(animation, "Opacity");
            new Storyboard { Children = { animation } }.Begin();
        }
    }

    private static T? Find<T>(DependencyObject root, Func<T, bool>? match = null) where T : DependencyObject
    {
        if (root is T self && (match is null || match(self))) return self;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (Find(VisualTreeHelper.GetChild(root, i), match) is { } found) return found;
        return default;
    }
}
