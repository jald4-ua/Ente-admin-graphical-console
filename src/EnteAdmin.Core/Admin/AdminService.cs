using EnteAdmin.Core.Cli;
using EnteAdmin.Core.Domain;

namespace EnteAdmin.Core.Admin;

public enum ApplyStatus
{
    /// <summary>Aplicado, y la respuesta de la CLI coincide con lo aprobado.</summary>
    Applied,

    /// <summary>Los datos cambiaron en el servidor después de la revisión. No se escribió nada.</summary>
    ChangedSinceReview,

    /// <summary>La CLI falló y una segunda lectura confirma que todo sigue como estaba.</summary>
    FailedUnchanged,

    /// <summary>No se pudo comprobar cómo quedó el usuario, o no quedó como se esperaba.</summary>
    NeedsAttention,
}

public sealed record ApplyOutcome(ApplyStatus Status, UserDetails? Current, CliFailure? Failure = null);

/// <summary>Acciones sobre el acceso de otra persona. Todas exigen un inicio de sesión reciente.</summary>
public enum UserAction
{
    DisableTotp,
    RemovePasskeys,
    Delete,
}

/// <param name="Performed">La CLI confirmó la acción.</param>
/// <param name="Failure">Motivo si no se confirmó. Nulo con <paramref name="Performed"/> falso: el usuario ya no es el mismo.</param>
public sealed record UserActionOutcome(bool Performed, CliFailure? Failure = null);

public sealed record CliStatus(string Version, bool SupportsRequiredCommands);

public interface IAdminService
{
    Task<CliStatus> GetCliStatusAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CliAccount>> GetAccountsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<UserSummary>> GetUsersAsync(CancellationToken cancellationToken = default);

    Task<UserDetails> GetUserAsync(EmailAddress email, CancellationToken cancellationToken = default);

    Task<ApplyOutcome> ApplyAsync(ChangeReview review);

    /// <summary>Ejecuta una acción sobre el usuario revisado, tras comprobar que el correo sigue siendo suyo.</summary>
    Task<UserActionOutcome> PerformAsync(UserAction action, UserDetails user, EmailAddress email);

    /// <summary>Espacio usado por la cuenta propia.</summary>
    Task<StorageUsage> GetOwnUsageAsync(CancellationToken cancellationToken = default);
}

/// <summary>Todas las acciones administrativas pasan por aquí, y de aquí solo a la CLI oficial.</summary>
public sealed class AdminService(CliClient client, EnteArguments arguments) : IAdminService
{
    private static readonly TimeSpan LocalTimeout = TimeSpan.FromSeconds(20);

    // Una modificación hace dos peticiones al servidor. Interrumpirla antes de tiempo dejaría la duda de si se aplicó.
    private static readonly TimeSpan WriteTimeout = TimeSpan.FromSeconds(120);

    private static readonly string[] RequiredListOptions = ["--account", "--all", "--json", "--no-input"];
    private static readonly string[] RequiredViewOptions = ["--account", "--json", "--no-input"];
    private static readonly string[] RequiredUpdateOptions =
        ["--account", "--storage", "--expires", "--yes", "--json", "--no-input"];

    public async Task<CliStatus> GetCliStatusAsync(CancellationToken cancellationToken = default)
    {
        var version = await client.QueryAsync(
            new CliCommand(EnteArguments.Version()) { Timeout = LocalTimeout },
            CliResponseParser.ParseVersion,
            cancellationToken);
        var supported =
            await SupportsAsync(EnteArguments.UserListHelp(), RequiredListOptions, cancellationToken)
            && await SupportsAsync(EnteArguments.UserViewHelp(), RequiredViewOptions, cancellationToken)
            && await SupportsAsync(EnteArguments.UpdateSubscriptionHelp(), RequiredUpdateOptions, cancellationToken);
        return new CliStatus(version, supported);
    }

    public Task<IReadOnlyList<CliAccount>> GetAccountsAsync(CancellationToken cancellationToken = default) =>
        client.QueryAsync(
            new CliCommand(EnteArguments.AccountList()) { Timeout = LocalTimeout },
            CliResponseParser.ParseAccounts,
            cancellationToken);

    public Task<IReadOnlyList<UserSummary>> GetUsersAsync(CancellationToken cancellationToken = default) =>
        client.QueryAsync(new CliCommand(arguments.UserList()), CliResponseParser.ParseUsers, cancellationToken);

    public Task<UserDetails> GetUserAsync(EmailAddress email, CancellationToken cancellationToken = default) =>
        client.QueryAsync(new CliCommand(arguments.UserView(email)), CliResponseParser.ParseUser, cancellationToken);

    public Task<StorageUsage> GetOwnUsageAsync(CancellationToken cancellationToken = default) =>
        client.QueryAsync(
            new CliCommand(arguments.ForAccount(["photos", "usage"], [])),
            CliResponseParser.ParseUsage,
            cancellationToken);

    /// <summary>
    /// Vuelve a leer al usuario, escribe solo si sigue como en la revisión y comprueba el resultado.
    /// No admite cancelación: a mitad de una escritura no se sabría cómo quedó.
    /// </summary>
    public async Task<ApplyOutcome> ApplyAsync(ChangeReview review)
    {
        var current = await GetUserAsync(review.Email);
        if (current.Id != review.User.Id || current.Subscription != review.Before)
        {
            return new ApplyOutcome(ApplyStatus.ChangedSinceReview, current);
        }

        CliFailure failure;
        try
        {
            var updated = await client.QueryAsync(
                new CliCommand(arguments.UpdateSubscription(review.Email, review.Change)) { Timeout = WriteTimeout },
                CliResponseParser.ParseUser);
            return updated.Id == review.User.Id && updated.Subscription == review.After
                ? new ApplyOutcome(ApplyStatus.Applied, updated)
                : new ApplyOutcome(ApplyStatus.NeedsAttention, updated);
        }
        catch (CliFailureException exception)
        {
            failure = exception.Failure;
        }

        return await InspectAfterFailureAsync(review, failure);
    }

    public async Task<UserActionOutcome> PerformAsync(UserAction action, UserDetails user, EmailAddress email)
    {
        try
        {
            // El borrado solo admite el correo. Si entre tanto pasó a otra persona, no se toca nada.
            var current = await GetUserAsync(email);
            if (current.Id != user.Id)
            {
                return new UserActionOutcome(false);
            }

            var command = action switch
            {
                UserAction.DisableTotp => arguments.DisableTotp(email),
                UserAction.RemovePasskeys => arguments.RemovePasskeys(email),
                UserAction.Delete => arguments.DeleteUser(email),
                _ => throw new ArgumentOutOfRangeException(nameof(action)),
            };
            await client.QueryAsync(new CliCommand(command) { Timeout = WriteTimeout }, CliResponseParser.ParseObject);
            return new UserActionOutcome(true);
        }
        catch (CliFailureException exception)
        {
            return new UserActionOutcome(false, exception.Failure);
        }
    }

    private async Task<ApplyOutcome> InspectAfterFailureAsync(ChangeReview review, CliFailure failure)
    {
        UserDetails current;
        try
        {
            current = await GetUserAsync(review.Email);
        }
        catch (CliFailureException)
        {
            // Se informa del fallo original, que es la causa. El estado queda como "sin comprobar".
            return new ApplyOutcome(ApplyStatus.NeedsAttention, null, failure);
        }

        if (current.Id == review.User.Id && current.Subscription == review.After)
        {
            return new ApplyOutcome(ApplyStatus.Applied, current, failure);
        }

        var unchanged = current.Id == review.User.Id && current.Subscription == review.Before;

        // Tras un corte por tiempo el servidor aún podría aplicar el cambio: no se promete que siga intacto.
        return unchanged && failure.Kind != CliFailureKind.TimedOut
            ? new ApplyOutcome(ApplyStatus.FailedUnchanged, current, failure)
            : new ApplyOutcome(ApplyStatus.NeedsAttention, current, failure);
    }

    private async Task<bool> SupportsAsync(
        IReadOnlyList<string> helpArguments,
        IEnumerable<string> requiredOptions,
        CancellationToken cancellationToken)
    {
        var help = await client.RunAsync(
            new CliCommand(helpArguments) { Timeout = LocalTimeout },
            cancellationToken: cancellationToken);
        return help.Succeeded && requiredOptions.All(option =>
            help.StandardOutput.Contains(option, StringComparison.Ordinal));
    }
}
