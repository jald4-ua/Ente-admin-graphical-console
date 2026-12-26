using System.Text.Json;

namespace EnteAdmin.Core.Cli;

/// <summary>Respuesta correcta de la CLI ya interpretada, con los avisos que dejó por el camino.</summary>
public sealed record CliAnswer<T>(T Value, string Warnings);

/// <summary>
/// Único punto por el que la app ejecuta la CLI y lee su respuesta. Cualquier problema se convierte en
/// <see cref="CliFailureException"/> con una explicación y el mensaje original.
/// </summary>
public sealed class CliClient(ICliRunner runner)
{
    public async Task<T> QueryAsync<T>(CliCommand command, Func<string, T> parse, CancellationToken cancellationToken = default) =>
        (await SendAsync(command, parse, progress: null, cancellationToken)).Value;

    public async Task<CliAnswer<T>> SendAsync<T>(
        CliCommand command,
        Func<string, T> parse,
        IProgress<string>? progress,
        CancellationToken cancellationToken = default)
    {
        var result = await RunAsync(command, progress, cancellationToken);
        if (!result.Succeeded)
        {
            throw new CliFailureException(CliFailureClassifier.Classify(result));
        }

        return new CliAnswer<T>(Parse(result.StandardOutput, parse), CliNotices.Warnings(result.StandardError));
    }

    /// <summary>
    /// Para las órdenes que, aunque terminen con error, entregan un resultado parcial válido
    /// (una copia incompleta, por ejemplo). Devuelve también el fallo.
    /// </summary>
    public async Task<(CliAnswer<T>? Answer, CliFailure? Failure)> SendAllowingPartialAsync<T>(
        CliCommand command,
        Func<string, T> parse,
        IProgress<string>? progress,
        CancellationToken cancellationToken = default)
    {
        var result = await RunAsync(command, progress, cancellationToken);
        if (result.Succeeded)
        {
            return (new CliAnswer<T>(Parse(result.StandardOutput, parse), CliNotices.Warnings(result.StandardError)), null);
        }

        var failure = CliFailureClassifier.Classify(result);
        if (string.IsNullOrWhiteSpace(result.StandardOutput) || result.TimedOut)
        {
            return (null, failure);
        }

        try
        {
            return (new CliAnswer<T>(parse(result.StandardOutput), string.Empty), failure);
        }
        catch (CliFormatException)
        {
            // La salida quedó a medias: se informa del fallo de la CLI, que es la causa.
            return (null, failure);
        }
    }

    /// <summary>Ejecuta sin interpretar la salida. Solo falla si la CLI no se puede iniciar.</summary>
    public async Task<CliResult> RunAsync(
        CliCommand command,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!runner.IsInstalled)
        {
            throw new CliFailureException(CliFailureClassifier.Create(
                CliFailureKind.NotInstalled,
                $"No existe el archivo {runner.ExecutablePath}"));
        }

        try
        {
            return await runner.RunAsync(command, progress, cancellationToken);
        }
        catch (CliStartException exception)
        {
            throw new CliFailureException(CliFailureClassifier.Create(
                CliFailureKind.Unknown,
                $"{exception.Message} {exception.InnerException?.Message}".Trim()));
        }
    }

    private static T Parse<T>(string output, Func<string, T> parse)
    {
        try
        {
            return parse(output);
        }
        catch (CliFormatException exception)
        {
            throw new CliFailureException(CliFailureClassifier.Create(CliFailureKind.UnexpectedOutput, exception.Message));
        }
    }
}
