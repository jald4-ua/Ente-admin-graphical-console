using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace EnteAdmin.App.Views;

/// <summary>Cuando una lista llega al final, la rueda sigue moviendo la pantalla. WPF no lo hace por sí solo.</summary>
public static class NestedScrolling
{
    public static readonly DependencyProperty PassesWheelProperty = DependencyProperty.RegisterAttached(
        "PassesWheel",
        typeof(bool),
        typeof(NestedScrolling),
        new PropertyMetadata(false, OnChanged));

    public static bool GetPassesWheel(DependencyObject element) => (bool)element.GetValue(PassesWheelProperty);

    public static void SetPassesWheel(DependencyObject element, bool value) => element.SetValue(PassesWheelProperty, value);

    private static void OnChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        var list = (ItemsControl)element;
        list.PreviewMouseWheel -= PassWheel;
        if (e.NewValue is true)
        {
            list.PreviewMouseWheel += PassWheel;
        }
    }

    private static void PassWheel(object sender, MouseWheelEventArgs e)
    {
        var list = (ItemsControl)sender;
        if (FindScrollViewer(list) is not { } viewer)
        {
            return;
        }

        var canMove = e.Delta > 0 ? viewer.VerticalOffset > 0 : viewer.VerticalOffset < viewer.ScrollableHeight;
        if (!canMove && VisualTreeHelper.GetParent(list) is UIElement parent)
        {
            e.Handled = true;
            parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent, Source = list });
        }
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject element)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(element); index++)
        {
            var child = VisualTreeHelper.GetChild(element, index);
            if ((child as ScrollViewer ?? FindScrollViewer(child)) is { } viewer)
            {
                return viewer;
            }
        }

        return null;
    }
}
