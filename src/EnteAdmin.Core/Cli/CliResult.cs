namespace EnteAdmin.Core.Cli;

/// <summary>Resultado de ejecutar ente.exe. <see cref="TimedOut"/> implica que no se conoce el resultado.</summary>
public sealed record CliResult(int ExitCode, string StandardOutput, string StandardError, bool TimedOut = false)
{
    public bool Succeeded => !TimedOut && ExitCode == 0;
}

public interface ICliRunner
{
    /// <summary>Ruta completa del ejecutable que se usa.</summary>
    string ExecutablePath { get; }

    bool IsInstalled { get; }

    /// <summary>
    /// Ejecuta la orden sin ventana. <paramref name="progress"/> recibe cada línea de estado que escribe la CLI.
    /// Al cancelar, el proceso se detiene y se lanza <see cref="OperationCanceledException"/>.
    /// </summary>
    Task<CliResult> RunAsync(
        CliCommand command,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default);
}

public enum WindowClosing
{
    /// <summary>Si termina bien se cierra sola; si falla, espera para que se pueda leer el mensaje.</summary>
    WhenSuccessful,

    /// <summary>Espera siempre: la CLI ha escrito algo que la persona tiene que leer o copiar.</summary>
    WhenDismissed,
}

public interface ICliWindow
{
    /// <summary>
    /// Ejecuta la CLI en su propia ventana de consola y devuelve su código de salida.
    /// La app no lee ni lo que se escribe ni lo que aparece en ella.
    /// </summary>
    Task<int> RunAsync(IReadOnlyList<string> arguments, WindowClosing closing);
}
