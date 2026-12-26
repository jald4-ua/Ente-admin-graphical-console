using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using EnteAdmin.Core.Presentation;

namespace EnteAdmin.App.Views;

/// <summary>Crea las columnas de la tabla a partir del resultado, porque cada tarea tiene las suyas.</summary>
public static class ResultColumns
{
    public static readonly DependencyProperty LayoutProperty = DependencyProperty.RegisterAttached(
        "Layout",
        typeof(TableLayout),
        typeof(ResultColumns),
        new PropertyMetadata(null, Rebuild));

    public static TableLayout? GetLayout(DependencyObject element) => (TableLayout?)element.GetValue(LayoutProperty);

    public static void SetLayout(DependencyObject element, TableLayout? value) => element.SetValue(LayoutProperty, value);

    private static void Rebuild(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        var list = (ListView)element;
        var view = new GridView { AllowsColumnReorder = false, ColumnHeaderContainerStyle = (Style)list.FindResource("TableHeader") };
        if (e.NewValue is TableLayout layout)
        {
            if (layout.HasChecks)
            {
                view.Columns.Add(new GridViewColumn { Width = 40, CellTemplate = (DataTemplate)list.FindResource("CheckCell") });
            }

            for (var index = 0; index < layout.Columns.Count; index++)
            {
                view.Columns.Add(new GridViewColumn
                {
                    Header = layout.Columns[index].Title,
                    Width = layout.Columns[index].Width,
                    CellTemplate = CellTemplate(index),
                });
            }
        }

        list.View = view;
    }

    private static DataTemplate CellTemplate(int index)
    {
        var text = new FrameworkElementFactory(typeof(TextBlock));
        var cell = new Binding($"{nameof(ResultRowViewModel.Cells)}[{index}]") { Mode = BindingMode.OneTime };
        text.SetBinding(TextBlock.TextProperty, cell);
        text.SetBinding(FrameworkElement.ToolTipProperty, cell);
        text.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        text.SetValue(FrameworkElement.MarginProperty, new Thickness(2, 0, 2, 0));
        return new DataTemplate { VisualTree = text };
    }
}
