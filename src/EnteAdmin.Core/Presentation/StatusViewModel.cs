using EnteAdmin.Core.Admin;
using EnteAdmin.Core.Cli;
using EnteAdmin.Core.Health;
using EnteAdmin.Core.Settings;

namespace EnteAdmin.Core.Presentation;

public enum CheckState
{
    NotChecked,
    Checking,
    Good,
    Warning,
    Bad,
}

public sealed class CheckItem(string title, string value) : ObservableObject
{
    private string _value = value;
    private string? _note;
    private CheckState _state = CheckState.NotChecked;

    public string Title { get; } = title;

    public string Value
    {
        get => _value;
        private set => Set(ref _value, value);
    }

    public string? Note
    {
        get => _note;
        private set => Set(ref _note, value);
    }

    public CheckState State
    {
        get => _state;
        private set
        {
            if (Set(ref _state, value))
            {
                Raise(nameof(StateText));
            }
        }
    }

    // El estado siempre va también en texto: no depende solo del color.
    public string StateText => State switch
    {
        CheckState.Checking => "Comprobando…",
        CheckState.Good => "Correcto",
        CheckState.Warning => "Atención",
        CheckState.Bad => "Problema",
        _ => "Sin comprobar",
    };

    public void Update(CheckState state, string? value = null, string? note = null)
    {
        Value = value ?? Value;
        Note = note;
        State = state;
    }
}

public sealed class StatusViewModel : ObservableObject
{
    private readonly ICliRunner _runner;
    private readonly IAdminService _service;
    private readonly IHealthChecker _healthChecker;
    private readonly AppSettings _settings;
    private readonly IReadOnlyList<(CheckItem Item, Uri Url)> _serverTargets;
    private Notice? _notice;
    private bool _supportsCommands;
    private string? _accountEmail;
    private string? _accountUserId;
    private Task? _latestCheck;

    public StatusViewModel(ICliRunner runner, IAdminService service, IHealthChecker healthChecker, AppSettings settings)
    {
        _runner = runner;
        _service = service;
        _healthChecker = healthChecker;
        _settings = settings;

        Cli = new CheckItem("Ente CLI", "—");
        Account = new CheckItem("Cuenta en la CLI", settings.AccountAlias);
        Server = new CheckItem("Servidor de la cuenta", "—");
        _serverTargets =
        [
            (new CheckItem("Web", Display(settings.WebUrl)), settings.WebUrl),
            (new CheckItem("API", Display(settings.ApiUrl)), new Uri(settings.ApiUrl, "/ping")),
            (new CheckItem("Almacenamiento (Silo)", Display(settings.SiloHealthUrl)), settings.SiloHealthUrl),
        ];
        RefreshCommand = new AsyncCommand(() => _latestCheck = RefreshAsync());
        CheckServersCommand = new AsyncCommand(CheckServersAsync);
    }

    public CheckItem Cli { get; }

    public CheckItem Account { get; }

    public CheckItem Server { get; }

    public IEnumerable<CheckItem> LocalChecks => [Cli, Account, Server];

    public IEnumerable<CheckItem> ServerChecks => _serverTargets.Select(target => target.Item);

    public AsyncCommand RefreshCommand { get; }

    public AsyncCommand CheckServersCommand { get; }

    /// <summary>La CLI instalada tiene las opciones que esta app necesita para modificar usuarios.</summary>
    public bool SupportsCommands
    {
        get => _supportsCommands;
        private set => Set(ref _supportsCommands, value);
    }

    /// <summary>Correo de la cuenta administradora, si la CLI lo conoce.</summary>
    public string? AccountEmail
    {
        get => _accountEmail;
        private set => Set(ref _accountEmail, value);
    }

    /// <summary>ID de la cuenta administradora. Sirve para no permitir que se borre a sí misma.</summary>
    public string? AccountUserId
    {
        get => _accountUserId;
        private set => Set(ref _accountUserId, value);
    }

    public Notice? Notice
    {
        get => _notice;
        private set => Set(ref _notice, value);
    }

    /// <summary>Espera a la comprobación en curso o hace la primera.</summary>
    public Task EnsureCheckedAsync() => _latestCheck ?? RefreshCommand.ExecuteAsync();

    private async Task RefreshAsync()
    {
        Notice = null;
        foreach (var item in LocalChecks)
        {
            item.Update(CheckState.Checking);
        }

        if (await RefreshCliAsync())
        {
            await RefreshAccountAsync();
        }
        else
        {
            Account.Update(CheckState.NotChecked);
            Server.Update(CheckState.NotChecked);
        }
    }

    private async Task<bool> RefreshCliAsync()
    {
        try
        {
            var status = await _service.GetCliStatusAsync();
            SupportsCommands = status.SupportsRequiredCommands;
            Cli.Update(
                status.SupportsRequiredCommands ? CheckState.Good : CheckState.Warning,
                $"Versión {status.Version}",
                status.SupportsRequiredCommands
                    ? _runner.ExecutablePath
                    : "Esta versión no tiene las opciones que la app necesita. Los cambios quedan desactivados.");
            return true;
        }
        catch (CliFailureException exception)
        {
            SupportsCommands = false;
            Cli.Update(
                CheckState.Bad,
                exception.Failure.Kind == CliFailureKind.NotInstalled ? "No instalada" : "No responde",
                exception.Failure.TechnicalDetail);
            return false;
        }
    }

    private async Task RefreshAccountAsync()
    {
        try
        {
            var accounts = await _service.GetAccountsAsync();
            var account = accounts.FirstOrDefault(candidate => candidate.Name == _settings.AccountAlias);
            AccountEmail = account?.Email;
            AccountUserId = account?.UserId;
            if (account is null)
            {
                Account.Update(CheckState.Bad, _settings.AccountAlias, "La CLI no tiene guardada ninguna cuenta con este alias.");
                Server.Update(CheckState.NotChecked, "—");
                return;
            }

            Account.Update(CheckState.Good, account.Name, account.Email);
            var matches = Uri.TryCreate(account.Host, UriKind.Absolute, out var host)
                && Uri.Compare(host, _settings.ApiUrl, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;
            Server.Update(
                matches ? CheckState.Good : CheckState.Warning,
                account.Host,
                matches ? null : $"No coincide con el servidor configurado en la app ({Display(_settings.ApiUrl)}).");
        }
        catch (CliFailureException exception)
        {
            Account.Update(CheckState.Bad);
            Server.Update(CheckState.NotChecked, "—");
            Notice = Notice.FromFailure(exception.Failure);
        }
    }

    private Task CheckServersAsync() => Task.WhenAll(_serverTargets.Select(async target =>
    {
        target.Item.Update(CheckState.Checking);
        var result = await _healthChecker.CheckAsync(target.Url);
        target.Item.Update(
            result.State switch
            {
                HealthState.Healthy => CheckState.Good,
                HealthState.UnexpectedStatus => CheckState.Warning,
                _ => CheckState.Bad,
            },
            note: result.Message);
    }));

    private static string Display(Uri url) => url.ToString().TrimEnd('/');
}
