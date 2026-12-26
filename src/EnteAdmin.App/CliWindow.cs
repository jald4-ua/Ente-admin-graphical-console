using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using EnteAdmin.Core.Cli;

namespace EnteAdmin.App;

/// <summary>
/// Ventana de consola para lo que pide o enseña secretos. La abre una segunda copia de esta app que solo crea la consola,
/// lanza ente.exe en ella y espera. SEGURIDAD: no se redirige nada, así que la app no lee contraseñas, códigos ni claves.
/// </summary>
public sealed partial class CliWindow : ICliWindow
{
    private const string AutoCloseSwitch = "--ventana-cli";
    private const string KeepOpenSwitch = "--ventana-cli-abierta";
    private const int StartFailedExitCode = -1;

    public async Task<int> RunAsync(IReadOnlyList<string> arguments, WindowClosing closing)
    {
        var startInfo = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        startInfo.ArgumentList.Add(closing == WindowClosing.WhenDismissed ? KeepOpenSwitch : AutoCloseSwitch);
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(startInfo) ?? throw new CliStartException("Windows no pudo abrir la ventana.", null);
            await process.WaitForExitAsync();
            return process.ExitCode;
        }
        catch (Win32Exception exception)
        {
            throw new CliStartException("Windows no pudo abrir la ventana.", exception);
        }
    }

    /// <summary>Si la app se abrió solo para mostrar la consola, lo hace y devuelve el código de salida. Si no, nulo.</summary>
    public static int? RunAsConsoleHost(string[] arguments)
    {
        if (arguments.Length == 0 || arguments[0] is not (AutoCloseSwitch or KeepOpenSwitch))
        {
            return null;
        }

        if (!AllocConsole())
        {
            return StartFailedExitCode;
        }

        Console.OutputEncoding = Encoding.UTF8;
        Console.Title = "Ente CLI";

        // Ctrl+C detiene la CLI, pero esta ventana sigue para que se pueda leer el resultado.
        Console.CancelKeyPress += (_, e) => e.Cancel = true;
        var exitCode = RunCli(arguments[1..]);
        if (exitCode != 0 || arguments[0] == KeepOpenSwitch)
        {
            Console.WriteLine();
            if (exitCode != 0)
            {
                Console.WriteLine($"La CLI terminó con el código {exitCode}. El motivo está encima de esta línea.");
            }

            Console.WriteLine("Pulsa una tecla para cerrar esta ventana.");
            Console.ReadKey(intercept: true);
        }

        return exitCode;
    }

    private static int RunCli(string[] arguments)
    {
        // Solo se ejecuta la CLI oficial: la ruta no viene en los argumentos.
        var startInfo = new ProcessStartInfo(ProcessCliRunner.DefaultExecutablePath) { UseShellExecute = false };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(startInfo)!;
            process.WaitForExit();
            return process.ExitCode;
        }
        catch (Win32Exception exception)
        {
            Console.WriteLine($"No se pudo iniciar la CLI de Ente: {exception.Message}");
            return StartFailedExitCode;
        }
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AllocConsole();
}
