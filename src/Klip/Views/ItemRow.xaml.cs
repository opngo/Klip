using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.Foundation;

namespace Klip.Views;

/// <summary>
/// One row of the history. When its item lights up, the gradient grows from right to left while the large icon
/// turns into place.
/// </summary>
public sealed partial class ItemRow : UserControl
{
    private const double IconRest = 50, IconTilt = -14, IconSmall = 0.55;

    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(
        nameof(Item), typeof(ClipItem), typeof(ItemRow), new PropertyMetadata(null, (d, e) => ((ItemRow)d).OnItemChanged(e.OldValue as ClipItem, e.NewValue as ClipItem)));

    private Storyboard? _running;
    private bool _lit;

    public ItemRow() => InitializeComponent();

    public event RoutedEventHandler? PinClick;
    public event RoutedEventHandler? DeleteClick;

    public ClipItem? Item
    {
        get => (ClipItem?)GetValue(ItemProperty);
        set => SetValue(ItemProperty, value);
    }

    private void OnItemChanged(ClipItem? old, ClipItem? item)
    {
        if (old is not null) old.PropertyChanged -= OnItemPropertyChanged;
        if (item is not null) item.PropertyChanged += OnItemPropertyChanged;
        Bindings.Update();
        Light(item?.IsLit == true, animate: false); // Rows are reused, so this one may still show the state of another entry.
    }

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ClipItem.IsLit) && Item is { } item && item.IsLit != _lit) Light(item.IsLit, animate: true);
    }

    /// <summary>Runs the effect from the start, to show what it looks like.</summary>
    public void Replay()
    {
        if (Item?.IsLit != true) return;
        Light(false, animate: false);
        Light(true, animate: true);
    }

    private void Light(bool on, bool animate)
    {
        // A running animation is left from where it is. Stopping it goes back to the values set below.
        double[] now = [Glow.Opacity, GlowScale.ScaleX, LargeIcon.Opacity, LargeIconTurn.Rotation, LargeIconTurn.ScaleX];
        _running?.Stop();
        _running = null;
        _lit = on;
        Glow.Opacity = GlowScale.ScaleX = LargeIcon.Opacity = on ? 1 : 0;
        LargeIconTurn.Rotation = on ? IconTilt : IconRest;
        LargeIconTurn.ScaleX = LargeIconTurn.ScaleY = on ? 1 : IconSmall;
        if (!animate || Item is not { Style.Pace: > 0 and var pace }) return;

        var board = new Storyboard();
        EasingFunctionBase soft = new CubicEase { EasingMode = on ? EasingMode.EaseOut : EasingMode.EaseInOut };
        var turn = on ? new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 } : soft;
        Add(Glow, "Opacity", now[0], Glow.Opacity, on ? 160 : 220, soft);
        Add(GlowScale, "ScaleX", now[1], GlowScale.ScaleX, on ? 320 : 220, soft);
        Add(LargeIcon, "Opacity", now[2], LargeIcon.Opacity, on ? 180 : 160, soft);
        Add(LargeIconTurn, "Rotation", now[3], LargeIconTurn.Rotation, on ? 420 : 220, turn);
        Add(LargeIconTurn, "ScaleX", now[4], LargeIconTurn.ScaleX, on ? 420 : 220, turn);
        Add(LargeIconTurn, "ScaleY", now[4], LargeIconTurn.ScaleX, on ? 420 : 220, turn);
        _running = board;
        board.Begin();

        void Add(DependencyObject target, string property, double from, double to, double milliseconds, EasingFunctionBase easing)
        {
            var animation = new DoubleAnimation { From = from, To = to, Duration = TimeSpan.FromMilliseconds(milliseconds * pace), EasingFunction = easing };
            Storyboard.SetTarget(animation, target);
            Storyboard.SetTargetProperty(animation, property);
            board.Children.Add(animation);
        }
    }

    private void OnPin(object sender, RoutedEventArgs e) => PinClick?.Invoke(this, e);

    private void OnDelete(object sender, RoutedEventArgs e) => DeleteClick?.Invoke(this, e);

    /// <summary>Cuts the large icon off at the edges of the row.</summary>
    private void OnSizeChanged(object sender, SizeChangedEventArgs e) =>
        ((FrameworkElement)sender).Clip = new RectangleGeometry { Rect = new Rect(new Point(), e.NewSize) };
}
