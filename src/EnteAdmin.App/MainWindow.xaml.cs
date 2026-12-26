using System.ComponentModel;
using System.Windows;
using EnteAdmin.Core.Presentation;

namespace EnteAdmin.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private bool _isStopping;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        Loaded += async (_, _) => await viewModel.InitializeAsync();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_isStopping)
        {
            return;
        }

        switch (_viewModel.Closing)
        {
            case ClosingAdvice.Wait:
                e.Cancel = true;
                MessageBox.Show(
                    this,
                    "Se está aplicando un cambio. Espera a que termine para saber cómo queda.",
                    Title,
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                break;

            case ClosingAdvice.StopQuietly:
                e.Cancel = true;
                Dispatcher.InvokeAsync(StopAndClose);
                break;

            case ClosingAdvice.AskToStop:
                e.Cancel = true;
                var answer = MessageBox.Show(
                    this,
                    "Hay una tarea en marcha. Si cierras ahora se detendrá. Una copia de fotos puede continuar otro día donde se quedó.\n\n¿Detener y cerrar?",
                    Title,
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question,
                    MessageBoxResult.No);
                if (answer == MessageBoxResult.Yes)
                {
                    // Se aplaza: WPF no permite volver a cerrar la ventana mientras atiende este mismo cierre.
                    Dispatcher.InvokeAsync(StopAndClose);
                }

                break;
        }
    }

    private async void StopAndClose()
    {
        await _viewModel.StopEverythingAsync();
        _isStopping = true;
        Close();
    }
}
