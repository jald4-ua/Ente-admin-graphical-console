using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace EnteAdmin.Core.Cli;

/// <summary>Ejecuta ente.exe directamente, sin shell y sin ventana.</summary>
public sealed class ProcessCliRunner(string executablePath) : ICliRunner
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>
    /// Ruta fija de la instalación oficial en Windows. No se busca en el PATH para no ejecutar otro "ente".
    /// </summary>
    public static string DefaultExecutablePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Programs",
        "EnteCLI",
        "ente.exe");

    public string ExecutablePath { get; } = Path.GetFullPath(executablePath);

    public bool IsInstalled => File.Exists(ExecutablePath);

    public async Task<CliResult> RunAsync(
        CliCommand command,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = ExecutablePath,
            WorkingDirectory = Path.GetDirectoryName(ExecutablePath),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = Utf8,
            StandardOutputEncoding = Utf8,
            StandardErrorEncoding = Utf8,
        };
        foreach (var argument in command.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Start(startInfo);
        var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var error = ReadLinesAsync(process.StandardError, progress);
        await WriteInputAsync(process, command.StandardInput);

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(command.Timeout);
        try
        {
            await process.WaitForExitAsync(deadline.Token);
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            await process.WaitForExitAsync(CancellationToken.None);
            cancellationToken.ThrowIfCancellationRequested();
            return new CliResult(process.ExitCode, await output, await error, TimedOut: true);
        }

        return new CliResult(process.ExitCode, await output, await error);
    }

    private static async Task WriteInputAsync(Process process, string? text)
    {
        try
        {
            if (text is not null)
            {
                await process.StandardInput.WriteAsync(text);
            }

            process.StandardInput.Close();
        }
        catch (IOException)
        {
            // La CLI terminó sin leer la entrada: su código de salida y su mensaje explican el motivo.
        }
    }

    private static async Task<string> ReadLinesAsync(StreamReader reader, IProgress<string>? progress)
    {
        var text = new StringBuilder();
        while (await reader.ReadLineAsync(CancellationToken.None) is { } line)
        {
            text.Append(line).Append('\n');
            progress?.Report(line);
        }

        return text.ToString();
    }

    internal static Process Start(ProcessStartInfo startInfo)
    {
        try
        {
            return Process.Start(startInfo)
                ?? throw new CliStartException("Windows no pudo iniciar la CLI de Ente.", null);
        }
        catch (Win32Exception exception)
        {
            throw new CliStartException("Windows no pudo iniciar la CLI de Ente.", exception);
        }
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // Terminó por su cuenta justo antes: no queda nada que detener.
        }
    }
}

public sealed class CliStartException(string message, Exception? innerException) : Exception(message, innerException);
