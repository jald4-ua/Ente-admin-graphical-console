using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using EnteAdmin.Core.Admin;
using EnteAdmin.Core.Cli;
using EnteAdmin.Core.Domain;
using EnteAdmin.Core.Health;
using EnteAdmin.Core.Photos;
using EnteAdmin.Core.Presentation;
using EnteAdmin.Core.Settings;
using EnteAdmin.Core.Tasks;

namespace EnteAdmin.App;

public partial class App : Application
{
    private const string Title = "Ente Admin";

    private HealthChecker? _healthChecker;
    private PhotoLoader? _photos;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (CliWindow.RunAsConsoleHost(e.Args) is { } exitCode)
        {
            Shutdown(exitCode);
            return;
        }

        DispatcherUnhandledException += ShowUnexpectedError;
        CultureInfo.CurrentCulture = SpanishFormat.Culture;
        CultureInfo.CurrentUICulture = SpanishFormat.Culture;
        FrameworkElement.LanguageProperty.OverrideMetadata(
            typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(SpanishFormat.Culture.Name)));

        AppSettings settings;
        try
        {
            settings = AppSettings.Load(AppContext.BaseDirectory);
        }
        catch (SettingsException exception)
        {
        MessageBox.Show(exception.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        var runner = new ProcessCliRunner(ProcessCliRunner.DefaultExecutablePath);
        var client = new CliClient(runner);
        var arguments = new EnteArguments(settings.AccountAlias, settings.ApiUrl);
        var service = new AdminService(client, arguments);
        var window = new CliWindow();
        var dialog = new DialogService();
        _healthChecker = new HealthChecker();
        var status = new StatusViewModel(runner, service, _healthChecker, settings);
        var users = new UsersViewModel(service, window, dialog, arguments, status, TimeZoneInfo.Local, TimeProvider.System);
        var context = new TaskContext(
            arguments,
            settings.AccountAlias,
            settings.ApiUrl.GetLeftPart(UriPartial.Authority),
            TimeZoneInfo.Local);
        var library = new LibraryGate();
        _photos = new PhotoLoader(client, context, library, new PhotoDecoder(), Path.GetTempPath());
        var host = new TaskHost(
            client,
            window,
            dialog,
            new FilePicker(),
            context,
            library,
            _photos,
            new PhotoViewerService(),
            status.RefreshCommand.ExecuteAsync);

        MainWindow = new MainWindow(new MainViewModel(status, users, host));
        MainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _photos?.DeleteOwnFiles();
        _healthChecker?.Dispose();
        base.OnExit(e);
    }

    // No se escribe ningún registro en disco: el error se enseña y la app sigue abierta.
    private static void ShowUnexpectedError(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(
            $"Ha ocurrido un error inesperado. Si estabas aplicando un cambio, vuelve a abrir el usuario para comprobar cómo quedó.\n\n{e.Exception.Message}",
            Title,
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}
