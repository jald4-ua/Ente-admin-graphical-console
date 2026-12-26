using System.Windows;
using EnteAdmin.Core.Presentation;

namespace EnteAdmin.App;

public partial class PhotoViewer : Window
{
    public PhotoViewer(PhotoViewerViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        Closed += (_, _) => viewModel.Close();
    }

    private void CloseClick(object sender, RoutedEventArgs e) => Close();
}

public sealed class PhotoViewerService : IPhotoViewer
{
    public void Show(PhotoViewerViewModel viewer) =>
        new PhotoViewer(viewer) { Owner = Application.Current.MainWindow }.ShowDialog();
}
