using EnteAdmin.Core.Admin;
using EnteAdmin.Core.Cli;
using EnteAdmin.Core.Domain;
using EnteAdmin.Core.Tasks;

namespace EnteAdmin.Core.Presentation;

public sealed record UserRow(UserSummary User, string Email, string Id, string Created);

public sealed class UsersViewModel : ObservableObject
{
    private readonly IAdminService _service;
    private readonly ICliWindow _window;
    private readonly IConfirmationDialog _dialog;
    private readonly EnteArguments _arguments;
    private readonly StatusViewModel _status;
    private readonly TimeZoneInfo _zone;
    private readonly TimeProvider _clock;

    private IReadOnlyList<UserRow> _users = [];
    private UserRow? _selectedUser;
    private UserDetailViewModel? _detail;
    private string _emailQuery = string.Empty;
    private string? _emailError;
    private string _listSummary = "Todavía no se ha cargado la lista.";
    private Notice? _notice;
    private bool _needsLogin;
    private bool _isBusy;
    private bool _isApplying;
    private string? _busyText;

    public UsersViewModel(
        IAdminService service,
        ICliWindow window,
        IConfirmationDialog dialog,
        EnteArguments arguments,
        StatusViewModel status,
        TimeZoneInfo zone,
        TimeProvider clock)
    {
        _service = service;
        _window = window;
        _dialog = dialog;
        _arguments = arguments;
        _status = status;
        _zone = zone;
        _clock = clock;
        RefreshListCommand = new AsyncCommand(() => RunBusyAsync("Cargando usuarios…", LoadUsersAsync), () => !IsBusy);
        OpenEmailCommand = new AsyncCommand(() => OpenAsync(EmailQuery, fromSearch: true), () => !IsBusy);
        OpenSelectedCommand = new AsyncCommand(
            () => SelectedUser is { } row ? OpenAsync(row.Email, fromSearch: false) : Task.CompletedTask,
            () => !IsBusy);
        LoginCommand = new AsyncCommand(LoginAsync, () => !IsBusy);
    }

    public AsyncCommand RefreshListCommand { get; }

    public AsyncCommand OpenEmailCommand { get; }

    public AsyncCommand OpenSelectedCommand { get; }

    public AsyncCommand LoginCommand { get; }

    /// <summary>Orden para PowerShell, por si la persona prefiere iniciar sesión a mano.</summary>
    public string LoginCommandText =>
        "& \"$env:LOCALAPPDATA\\Programs\\EnteCLI\\ente.exe\" " + string.Join(' ', _arguments.Login());

    public IReadOnlyList<UserRow> Users
    {
        get => _users;
        private set
        {
            if (Set(ref _users, value))
            {
                Raise(nameof(HasUsers));
            }
        }
    }

    public bool HasUsers => Users.Count > 0;

    public UserRow? SelectedUser
    {
        get => _selectedUser;
        set
        {
            if (Set(ref _selectedUser, value) && value is not null)
            {
                OpenSelectedCommand.ExecuteAsync().Surface();
            }
        }
    }

    public UserDetailViewModel? Detail
    {
        get => _detail;
        private set => Set(ref _detail, value);
    }

    public string EmailQuery
    {
        get => _emailQuery;
        set
        {
            if (Set(ref _emailQuery, value))
            {
                EmailError = null;
            }
        }
    }

    public string? EmailError
    {
        get => _emailError;
        private set => Set(ref _emailError, value);
    }

    public string ListSummary
    {
        get => _listSummary;
        private set => Set(ref _listSummary, value);
    }

    public Notice? Notice
    {
        get => _notice;
        private set => Set(ref _notice, value);
    }

    public bool NeedsLogin
    {
        get => _needsLogin;
        private set => Set(ref _needsLogin, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!Set(ref _isBusy, value))
            {
                return;
            }

            RefreshListCommand.NotifyCanExecuteChanged();
            OpenEmailCommand.NotifyCanExecuteChanged();
            OpenSelectedCommand.NotifyCanExecuteChanged();
            LoginCommand.NotifyCanExecuteChanged();
            Detail?.NotifyCommands();
        }
    }

    /// <summary>Hay una escritura en curso: la ventana no debe cerrarse hasta saber cómo termina.</summary>
    public bool IsApplying
    {
        get => _isApplying;
        private set => Set(ref _isApplying, value);
    }

    public string? BusyText
    {
        get => _busyText;
        private set => Set(ref _busyText, value);
    }

    private async Task LoadUsersAsync()
    {
        try
        {
            var users = await _service.GetUsersAsync();
            SelectedUser = null;
            Users = [.. users.Select(user => new UserRow(
                user,
                user.Email.Length > 0 ? user.Email : "(sin correo)",
                user.Id,
                user.CreatedAt is { } created ? $"Alta: {SpanishFormat.ShortDate(created, _zone)}" : "Alta: sin indicar"))];
            ListSummary = CountUsers(Users.Count);
            NeedsLogin = false;
            Notice = null;
        }
        catch (CliFailureException exception)
        {
            NeedsLogin = exception.Failure.RequiresLogin;

            // El caso habitual (sesión de más de 10 minutos) ya lo explica el panel de inicio de sesión.
            Notice = exception.Failure.Kind == CliFailureKind.LoginTooOld
                ? null
                : Notice.FromFailure(exception.Failure, "No se pudo cargar la lista de usuarios");
        }
    }

    private async Task OpenAsync(string text, bool fromSearch)
    {
        if (!EmailAddress.TryCreate(text, out var email, out var error))
        {
            if (fromSearch)
            {
                EmailError = error;
            }
            else
            {
                Notice = new Notice(NoticeLevel.Warning, "No se puede abrir este usuario", error);
            }

            return;
        }

        await RunBusyAsync("Abriendo usuario…", async () =>
        {
            Notice = null;
            try
            {
                await _status.EnsureCheckedAsync();
                Show(await _service.GetUserAsync(email));
                await LoadOwnUsageAsync();
            }
            catch (CliFailureException exception)
            {
                Detail = null;
                NeedsLogin = NeedsLogin || exception.Failure.RequiresLogin;
                Notice = Notice.FromFailure(exception.Failure, $"No se pudo abrir {email}");
            }
        });
    }

    private void Show(UserDetails user) => Detail = new UserDetailViewModel(
        user,
        _zone,
        _clock,
        _status.SupportsCommands,
        _status.AccountUserId,
        ReviewAndApplyAsync,
        ReviewAndPerformAsync,
        () => !IsBusy);

    private async Task LoadOwnUsageAsync()
    {
        if (Detail is not { IsOwnAccount: true } detail)
        {
            return;
        }

        try
        {
            var usage = await _service.GetOwnUsageAsync();
            detail.UsedBytes = usage.UsedBytes;
            detail.Usage = usage.UsedBytes is { } bytes
                ? StorageQuota.FormatRounded(bytes) + (usage.FileCount is { } files ? $" en {files.ToString("N0", SpanishFormat.Culture)} archivos" : string.Empty)
                : UserDetailViewModel.NotProvided;
        }
        catch (CliFailureException exception)
        {
            // Es un dato de apoyo: se avisa en su sitio y el resto del detalle sigue sirviendo.
            detail.Usage = $"No se pudo consultar. {exception.Failure.Message}";
        }
    }

    private async Task ReviewAndApplyAsync(SubscriptionChange change)
    {
        if (Detail is not { } detail || !ChangeReview.TryCreate(detail.User, change, out var review, out _))
        {
            return;
        }

        var summary = new ReviewViewModel(review!, _arguments, _status.Server.Value, _zone, _clock.GetUtcNow(), detail.UsedBytes);
        if (!_dialog.Confirm(summary))
        {
            Notice = new Notice(NoticeLevel.Info, "Cambio cancelado", "No se ha modificado nada.");
            return;
        }

        IsApplying = true;
        try
        {
            await RunBusyAsync("Aplicando el cambio… No cierres la app.", () => ApplyAsync(review!, summary));
        }
        finally
        {
            IsApplying = false;
        }
    }

    private async Task ApplyAsync(ChangeReview review, ReviewViewModel summary)
    {
        ApplyOutcome outcome;
        try
        {
            outcome = await _service.ApplyAsync(review);
        }
        catch (CliFailureException exception)
        {
            // Solo puede fallar aquí la lectura previa: la orden de escritura no llegó a lanzarse.
            NeedsLogin = NeedsLogin || exception.Failure.RequiresLogin;
            Notice = Notice.FromFailure(exception.Failure, "No se ha modificado nada");
            return;
        }

        if (outcome.Current is { } current)
        {
            Show(current);
            await LoadOwnUsageAsync();
        }

        Notice = Describe(outcome, summary);
    }

    private async Task ReviewAndPerformAsync(UserAction action)
    {
        if (Detail is not { } detail)
        {
            return;
        }

        if (!EmailAddress.TryCreate(detail.User.Email, out var email, out var error))
        {
            Notice = new Notice(NoticeLevel.Warning, "No se puede usar este correo", error);
            return;
        }

        if (!_dialog.Confirm(DescribeAction(action, detail.User, email)))
        {
            Notice = new Notice(NoticeLevel.Info, "Cancelado", "No se ha modificado nada.");
            return;
        }

        IsApplying = true;
        try
        {
            await RunBusyAsync("Aplicando el cambio… No cierres la app.", () => PerformAsync(action, detail.User, email));
        }
        finally
        {
            IsApplying = false;
        }
    }

    private async Task PerformAsync(UserAction action, UserDetails user, EmailAddress email)
    {
        var outcome = await _service.PerformAsync(action, user, email);
        if (outcome.Performed)
        {
            if (action == UserAction.Delete)
            {
                Detail = null;
                SelectedUser = null;
                if (HasUsers)
                {
                    Users = [.. Users.Where(row => row.Id != user.Id)];
                    ListSummary = CountUsers(Users.Count);
                }
            }

            Notice = new Notice(NoticeLevel.Success, action switch
            {
                UserAction.DisableTotp => $"{email} ya puede entrar sin el código de su app de autenticación",
                UserAction.RemovePasskeys => $"Passkeys de {email} eliminadas",
                _ => $"Cuenta {email} eliminada",
            });
            return;
        }

        if (outcome.Failure is not { } failure)
        {
            Notice = new Notice(NoticeLevel.Warning, "No se ha modificado nada", "Ese correo pertenece ahora a otro usuario. Vuelve a abrirlo y revísalo.");
            return;
        }

        NeedsLogin = NeedsLogin || failure.RequiresLogin;
        Notice = failure.RequiresLogin
            ? Notice.FromFailure(failure, "No se ha modificado nada")
            : Notice.FromFailure(failure, "La CLI no confirmó el cambio. Vuelve a abrir el usuario antes de repetirlo");
    }

    private Confirmation DescribeAction(UserAction action, UserDetails user, EmailAddress email)
    {
        IReadOnlyList<Fact> details = [new("Usuario", email.Value), new("ID", user.Id), new("Servidor", _status.Server.Value)];
        var (confirmation, arguments) = action switch
        {
            UserAction.DisableTotp => (
                new Confirmation("¿Quitar la verificación en dos pasos?", "Quitar verificación")
                {
                    Warning = "Hazlo solo si esta persona ha perdido su app de autenticación y has comprobado que es ella. Sus passkeys no cambian.",
                },
                _arguments.DisableTotp(email)),
            UserAction.RemovePasskeys => (
                new Confirmation("¿Quitar todas las passkeys?", "Quitar passkeys")
                {
                    Warning = "Hazlo solo si esta persona ha perdido sus passkeys y has comprobado que es ella. Su app de autenticación no cambia.",
                },
                _arguments.RemovePasskeys(email)),
            _ => (
                new Confirmation("¿Eliminar esta cuenta para siempre?", "Eliminar cuenta")
                {
                    Warning = "Se borrarán la cuenta y todas sus fotos del servidor. No se puede deshacer ni recuperar desde la papelera.",
                    RequiredText = email.Value,
                },
                _arguments.DeleteUser(email)),
        };
        return confirmation with
        {
            Details = details,
            IsDestructive = true,
            CommandText = new CliCommand(arguments).DisplayText,
        };
    }

    private static Notice Describe(ApplyOutcome outcome, ReviewViewModel summary) => outcome.Status switch
    {
        ApplyStatus.Applied => new Notice(
            NoticeLevel.Success,
            $"{summary.ChangedField}: {summary.AfterText}",
            $"Cambio aplicado y comprobado. {summary.UnchangedField}: {summary.UnchangedText}."),
        ApplyStatus.ChangedSinceReview => new Notice(
            NoticeLevel.Warning,
            "No se ha modificado nada",
            "Los datos de este usuario cambiaron en el servidor después de que los revisaras. Ahora ves los actuales: repite el cambio si aún lo necesitas."),
        ApplyStatus.FailedUnchanged => new Notice(
            NoticeLevel.Error,
            "El cambio no se aplicó",
            $"{outcome.Failure!.Message} Se ha vuelto a leer el usuario y sus datos siguen igual que antes.",
            outcome.Failure.TechnicalDetail),
        _ => new Notice(
            NoticeLevel.Error,
            "Comprueba este usuario antes de repetir el cambio",
            DescribeUncertainty(outcome),
            outcome.Failure?.TechnicalDetail),
    };

    private static string DescribeUncertainty(ApplyOutcome outcome)
    {
        if (outcome.Current is null)
        {
            return "La CLI falló y tampoco se pudo volver a leer el usuario, así que no se sabe si el cambio se aplicó.";
        }

        return outcome.Failure?.Kind == CliFailureKind.TimedOut
            ? "La CLI tardó demasiado y se detuvo. El servidor aún podría aplicar el cambio: vuelve a abrir el usuario dentro de un minuto."
            : "El resultado no coincide con lo que aprobaste. Los datos que ves ahora son los que devuelve el servidor.";
    }

    private async Task LoginAsync()
    {
        var completed = false;
        await RunBusyAsync("Completa el inicio de sesión en la ventana de la CLI…", async () =>
        {
            Notice = null;
            try
            {
                var exitCode = await _window.RunAsync(_arguments.Login(), WindowClosing.WhenSuccessful);
                completed = exitCode == 0;
                if (!completed)
                {
                    Notice = new Notice(
                        NoticeLevel.Warning,
                        "No se completó el inicio de sesión",
                        $"La ventana de la CLI se cerró antes de terminar (código {exitCode}). Para leer su mensaje de error, copia la orden y ejecútala tú en PowerShell.");
                }
            }
            catch (CliStartException exception)
            {
                Notice = new Notice(
                    NoticeLevel.Error,
                    "No se pudo abrir la CLI",
                    $"{exception.Message} {exception.InnerException?.Message}".Trim());
            }
        });

        if (completed)
        {
            await _status.RefreshCommand.ExecuteAsync();
            await RefreshListCommand.ExecuteAsync();
        }
    }

    private static string CountUsers(int count) => count == 1 ? "1 usuario" : $"{count} usuarios";

    private async Task RunBusyAsync(string text, Func<Task> action)
    {
        BusyText = text;
        IsBusy = true;
        try
        {
            await action();
        }
        finally
        {
            IsBusy = false;
            BusyText = null;
        }
    }
}
