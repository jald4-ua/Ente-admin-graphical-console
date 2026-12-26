using EnteAdmin.Core.Domain;

namespace EnteAdmin.Core.Cli;

/// <summary>
/// Construye las listas de argumentos para ente.exe. Cada elemento viaja por separado hasta el proceso:
/// aquí nunca se forma una línea de shell.
/// </summary>
public sealed class EnteArguments
{
    // --no-input evita que la CLI se quede esperando una respuesta que la app no puede dar.
    private static readonly string[] MachineReadable = ["--json", "--no-input"];

    private readonly string _account;
    private readonly string _host;

    public EnteArguments(string account, Uri apiUrl)
    {
        if (!IsValidAlias(account))
        {
            throw new ArgumentException("El alias de la cuenta no es válido.", nameof(account));
        }

        _account = account;
        _host = apiUrl.GetLeftPart(UriPartial.Authority);
    }

    public static bool IsValidAlias(string? alias) =>
        !string.IsNullOrWhiteSpace(alias) && alias[0] != '-' && !alias.Any(char.IsControl);

    public static IReadOnlyList<string> Version() => ["--version"];

    public static IReadOnlyList<string> AccountList() => ["account", "list", .. MachineReadable];

    public static IReadOnlyList<string> UserListHelp() => ["admin", "user", "list", "--help"];

    public static IReadOnlyList<string> UserViewHelp() => ["admin", "user", "view", "--help"];

    public static IReadOnlyList<string> UpdateSubscriptionHelp() =>
        ["admin", "user", "update-subscription", "--help"];

    public IReadOnlyList<string> UserList() =>
        ["admin", "user", "list", "--account", _account, "--all", .. MachineReadable];

    public IReadOnlyList<string> UserView(EmailAddress email) =>
        ["admin", "user", "view", email.Value, "--account", _account, .. MachineReadable];

    /// <summary>
    /// Solo incluye el dato que se editó. La CLI conserva los valores que no se envían.
    /// --yes es seguro aquí porque la confirmación ya se pidió en la ventana de la app.
    /// </summary>
    public IReadOnlyList<string> UpdateSubscription(EmailAddress email, SubscriptionChange change)
    {
        string[] edited = change switch
        {
            QuotaChange quota => ["--storage", quota.NewQuota.CliValue],
            ExpiryChange expiry => ["--expires", expiry.NewExpiry.CliValue],
            _ => throw new ArgumentOutOfRangeException(nameof(change)),
        };
        return
        [
            "admin", "user", "update-subscription", email.Value,
            .. edited,
            "--account", _account,
            "--yes",
            .. MachineReadable,
        ];
    }

    public IReadOnlyList<string> DisableTotp(EmailAddress email) => UserAction("disable-totp", email);

    public IReadOnlyList<string> RemovePasskeys(EmailAddress email) => UserAction("remove-passkeys", email);

    public IReadOnlyList<string> DeleteUser(EmailAddress email) => UserAction("delete", email);

    /// <summary>
    /// Sin --json ni --no-input: la persona responde en la ventana de la CLI.
    /// SEGURIDAD: --host va siempre. Si el alias no existiera, la CLI usaría por defecto el servidor público
    /// de Ente y la contraseña acabaría allí. Si el alias apunta a otro servidor, la CLI se niega a continuar.
    /// </summary>
    public IReadOnlyList<string> Login(CliApp app = CliApp.Photos) =>
        ["account", "login", "--account", _account, "--app", app.CliName(), "--host", _host];

    /// <summary>Crea una cuenta con otro alias, siempre en el servidor configurado.</summary>
    public IReadOnlyList<string> CreateAccount(string alias, EmailAddress email) =>
        ["account", "create", $"--account={alias}", "--email", email.Value, "--app", "photos", "--host", _host];

    /// <summary>
    /// Orden sobre la cuenta configurada con respuesta en JSON. Los <paramref name="operands"/> van detrás de "--",
    /// así la CLI nunca los confunde con opciones aunque empiecen por guion.
    /// </summary>
    public IReadOnlyList<string> ForAccount(IEnumerable<string> command, IReadOnlyList<string> operands) =>
        [.. command, "--account", _account, .. MachineReadable, .. AfterSeparator(operands)];

    /// <summary>Orden que no depende de una cuenta, con respuesta en JSON.</summary>
    public static IReadOnlyList<string> WithoutAccount(IEnumerable<string> command, IReadOnlyList<string> operands) =>
        [.. command, .. MachineReadable, .. AfterSeparator(operands)];

    /// <summary>Orden sobre la cuenta configurada para la ventana de la CLI.</summary>
    public IReadOnlyList<string> ForAccountWindow(IEnumerable<string> command, IReadOnlyList<string> operands) =>
        [.. command, "--account", _account, .. AfterSeparator(operands)];

    /// <summary>Orden sin cuenta para la ventana de la CLI.</summary>
    public static IReadOnlyList<string> WithoutAccountWindow(IEnumerable<string> command, IReadOnlyList<string> operands) =>
        [.. command, .. AfterSeparator(operands)];

    // --yes: la confirmación ya se pidió en la ventana de la app.
    private IReadOnlyList<string> UserAction(string action, EmailAddress email) =>
        ["admin", "user", action, email.Value, "--account", _account, "--yes", .. MachineReadable];

    private static IEnumerable<string> AfterSeparator(IReadOnlyList<string> operands) =>
        operands.Count == 0 ? [] : ["--", .. operands];
}

/// <summary>Apps de Ente en las que la CLI puede iniciar sesión.</summary>
public enum CliApp
{
    Photos,
    Auth,
    Locker,
}

public static class CliAppNames
{
    public static string CliName(this CliApp app) => app switch
    {
        CliApp.Photos => "photos",
        CliApp.Auth => "auth",
        CliApp.Locker => "locker",
        _ => throw new ArgumentOutOfRangeException(nameof(app)),
    };

    public static string DisplayName(this CliApp app) => $"Ente {app}";
}
