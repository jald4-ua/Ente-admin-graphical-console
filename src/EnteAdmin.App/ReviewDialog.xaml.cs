using System.Windows;
using EnteAdmin.Core.Presentation;

namespace EnteAdmin.App;

public partial class ReviewDialog : Window
{
    public ReviewDialog(ReviewViewModel review)
    {
        InitializeComponent();
        DataContext = review;
        Loaded += (_, _) => CancelButton.Focus();
    }

    private void Apply(object sender, RoutedEventArgs e) => DialogResult = true;
}
