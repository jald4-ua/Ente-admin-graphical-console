using System.Windows;
using System.Windows.Controls;
using EnteAdmin.Core.Presentation;
using EnteAdmin.Core.Tasks;

namespace EnteAdmin.App;

public partial class ConfirmDialog : Window
{
    private readonly Confirmation _confirmation;

    public ConfirmDialog(Confirmation confirmation)
    {
        _confirmation = confirmation;
        InitializeComponent();
        DataContext = confirmation;
        if (confirmation.IsDestructive)
        {
            ApplyButton.Style = (Style)FindResource("DangerButton");
        }

        ApplyButton.IsEnabled = confirmation.RequiredText is null;
        Loaded += (_, _) => CancelButton.Focus();
    }

    private void CheckTypedText(object sender, TextChangedEventArgs e) =>
        ApplyButton.IsEnabled = string.Equals(TypedText.Text.Trim(), _confirmation.RequiredText, StringComparison.OrdinalIgnoreCase);

    private void Apply(object sender, RoutedEventArgs e) => DialogResult = true;
}

public sealed class DialogService : IConfirmationDialog
{
    public bool Confirm(ReviewViewModel review) => Show(new ReviewDialog(review));

    public bool Confirm(Confirmation confirmation) => Show(new ConfirmDialog(confirmation));

    private static bool Show(Window dialog)
    {
        dialog.Owner = Application.Current.MainWindow;
        return dialog.ShowDialog() == true;
    }
}
