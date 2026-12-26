using System.Text;
using System.Text.RegularExpressions;

namespace EnteAdmin.Core.Cli;

public enum CliFailureKind
{
    NotInstalled,
    LoginTooOld,
    LoginRejected,
    AccountMissing,
    UserNotFound,
    NotFound,
    MachineLearningOff,
    ForeignExportFolder,
    Incomplete,
    PaidPlan,
    SubscriptionMissing,
    Certificate,
    Network,
    VaultLocked,
    BadArguments,
    TimedOut,
    UnexpectedOutput,
    Unknown,
}

/// <summary>Un fallo explicado en lenguaje sencillo, junto con el mensaje original de la CLI.</summary>
public sealed record CliFailure(CliFailureKind Kind, string Message, string TechnicalDetail)
{
    public bool RequiresLogin => Kind is CliFailureKind.LoginTooOld or CliFailureKind.LoginRejected or CliFailureKind.AccountMissing;
}

public sealed class CliFailureException(CliFailure failure) : Exception(failure.Message)
{
    public CliFailure Failure { get; } = failure;
}

/// <summary>Traduce los errores de Ente CLI 0.4.x. Lo que no reconoce se muestra tal cual, nunca se oculta.</summary>
public static partial class CliFailureClassifier
{
    private const int WrongCommandLineExitCode = 2;
    private const int MaximumDetailLength = 4000;

    // El orden importa: los mensajes concretos van antes que los códigos HTTP genéricos.
    private static readonly (string Fragment, CliFailureKind Kind)[] KnownFragments =
    [
        ("administrator login is too old", CliFailureKind.LoginTooOld),
        ("Token is too old", CliFailureKind.LoginTooOld),
        ("user is not on a free plan", CliFailureKind.PaidPlan),
        ("server did not return a subscription", CliFailureKind.SubscriptionMissing),
        ("no account named", CliFailureKind.AccountMissing),
        ("no accounts;", CliFailureKind.AccountMissing),
        ("is not logged into", CliFailureKind.AccountMissing),
        ("this login has ended", CliFailureKind.LoginRejected),
        ("HTTP 401", CliFailureKind.LoginRejected),
        ("HTTP 403", CliFailureKind.LoginRejected),
        ("machine learning is off", CliFailureKind.MachineLearningOff),
        ("use --adopt", CliFailureKind.ForeignExportFolder),
        ("export is incomplete", CliFailureKind.Incomplete),
        ("list is incomplete", CliFailureKind.Incomplete),
        ("results are incomplete", CliFailureKind.Incomplete),
        ("uploads are incomplete", CliFailureKind.Incomplete),
        ("HTTP 404", CliFailureKind.NotFound),
        ("no saved vault key", CliFailureKind.VaultLocked),
        ("cannot unlock CLI vault", CliFailureKind.VaultLocked),
        ("system secret storage", CliFailureKind.VaultLocked),
        ("ENTE_CLI_VAULT_KEY", CliFailureKind.VaultLocked),
        ("certificate", CliFailureKind.Certificate),
        ("cannot reach the selected Ente server", CliFailureKind.Network),
        ("error sending request", CliFailureKind.Network),
        ("operation timed out", CliFailureKind.Network),
    ];

    public static CliFailure Classify(CliResult result)
    {
        // Se busca en el mensaje completo: la causa suele estar en la última línea.
        var message = CliNotices.Warnings(result.StandardError);
        var detail = Shorten(message);
        if (result.TimedOut)
        {
            return Create(CliFailureKind.TimedOut, detail);
        }

        if (UserNotFoundPattern().IsMatch(message))
        {
            return Create(CliFailureKind.UserNotFound, detail);
        }

        foreach (var (fragment, kind) in KnownFragments)
        {
            if (message.Contains(fragment, StringComparison.OrdinalIgnoreCase))
            {
                return Create(kind, detail);
            }
        }

        var fallback = result.ExitCode == WrongCommandLineExitCode ? CliFailureKind.BadArguments : CliFailureKind.Unknown;
        return Create(fallback, detail.Length > 0 ? detail : $"La CLI terminó con el código {result.ExitCode} y sin mensaje.");
    }

    public static CliFailure Create(CliFailureKind kind, string technicalDetail) =>
        new(kind, Describe(kind), technicalDetail);

    /// <summary>Quita códigos de color y caracteres de control.</summary>
    public static string Sanitize(string text)
    {
        var plain = AnsiSequencePattern().Replace(text, string.Empty);
        var builder = new StringBuilder(plain.Length);
        foreach (var character in plain)
        {
            if (!char.IsControl(character) || character == '\n')
            {
                builder.Append(character);
            }
        }

        return builder.ToString().Trim();
    }

    /// <summary>Acorta un mensaje largo conservando el principio y, sobre todo, el final, donde la CLI dice la causa.</summary>
    public static string Shorten(string text)
    {
        const int half = MaximumDetailLength / 2;
        return text.Length <= MaximumDetailLength ? text : $"{text[..half]}\n[…]\n{text[^half..]}";
    }

    private static string Describe(CliFailureKind kind) => kind switch
    {
        CliFailureKind.NotInstalled => "No se encuentra la CLI de Ente en este equipo.",
        CliFailureKind.LoginTooOld => "Ente pide un inicio de sesión de hace menos de 10 minutos para esta acción.",
        CliFailureKind.LoginRejected => "El servidor no aceptó la sesión. Puede haber caducado, o la cuenta no es administradora.",
        CliFailureKind.AccountMissing => "La cuenta configurada no tiene una sesión guardada en la CLI.",
        CliFailureKind.UserNotFound => "El servidor no encuentra ningún usuario con ese correo.",
        CliFailureKind.NotFound => "El servidor no encuentra lo pedido, o no ofrece esta función.",
        CliFailureKind.MachineLearningOff => "Esta función necesita el aprendizaje automático. Actívalo en la app Ente Photos: Ajustes → Aprendizaje automático.",
        CliFailureKind.ForeignExportFolder => "La carpeta ya contiene una copia que esta CLI no reconoce como suya. Si es tuya, marca «Continuar una copia existente».",
        CliFailureKind.Incomplete => "Algunos archivos o álbumes dieron problemas: están en el mensaje de la CLI. Puedes volver a lanzarlo y continuará con lo que falte.",
        CliFailureKind.PaidPlan => "Este usuario no tiene el plan gratuito y la CLI no permite modificarlo.",
        CliFailureKind.SubscriptionMissing => "El servidor no devolvió la suscripción de este usuario, así que no se puede modificar.",
        CliFailureKind.Certificate => "El certificado de seguridad del servidor no es válido. La conexión se ha detenido.",
        CliFailureKind.Network => "No se pudo conectar con el servidor. Comprueba tu conexión y que el servidor esté encendido.",
        CliFailureKind.VaultLocked => "La CLI no puede abrir su almacén de sesión en este equipo.",
        CliFailureKind.BadArguments => "La versión instalada de la CLI no reconoce esta orden.",
        CliFailureKind.TimedOut => "La CLI tardó demasiado en responder y se detuvo.",
        CliFailureKind.UnexpectedOutput => "La CLI respondió con un formato que esta app no reconoce.",
        _ => "La CLI devolvió un error.",
    };

    [GeneratedRegex(@"HTTP 404\b[^\n]* at /admin/user(\s|$)", RegexOptions.CultureInvariant)]
    private static partial Regex UserNotFoundPattern();

    [GeneratedRegex(@"\x1B(\[[0-?]*[ -/]*[@-~]|\][^\x07\x1B]*(\x07|\x1B\\)?)", RegexOptions.CultureInvariant)]
    private static partial Regex AnsiSequencePattern();
}
