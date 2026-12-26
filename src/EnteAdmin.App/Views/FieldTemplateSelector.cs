using System.Windows;
using System.Windows.Controls;
using EnteAdmin.Core.Presentation;
using EnteAdmin.Core.Tasks;

namespace EnteAdmin.App.Views;

/// <summary>Elige el control adecuado para cada tipo de dato.</summary>
public sealed class FieldTemplateSelector : DataTemplateSelector
{
    public override DataTemplate? SelectTemplate(object? item, DependencyObject container) =>
        item is FieldViewModel field
            ? (DataTemplate)((FrameworkElement)container).FindResource(field.Spec.Kind switch
            {
                FieldKind.Lines => "LinesField",
                FieldKind.Size => "SizeField",
                FieldKind.Choice => "ChoiceField",
                FieldKind.Toggle => "ToggleField",
                FieldKind.Folder or FieldKind.SaveFile => "PathField",
                _ => "TextField",
            })
            : null;
}
