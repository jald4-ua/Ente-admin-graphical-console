using System.Diagnostics;
using System.Text.Json;
using EnteAdmin.Core.Cli;
using EnteAdmin.Core.Tasks;

namespace EnteAdmin.Core.Tests;

/// <summary>Solo se ejecuta si hay una CLI de Ente: la de ENTE_CLI_PATH o la instalada en su carpeta habitual.</summary>
public sealed class CliTheoryAttribute : TheoryAttribute
{
    public static string CliPath =>
        Environment.GetEnvironmentVariable("ENTE_CLI_PATH") ?? ProcessCliRunner.DefaultExecutablePath;

    public CliTheoryAttribute()
    {
        if (!File.Exists(CliPath))
        {
            Skip = "No hay una CLI de Ente en este equipo.";
        }
    }
}

/// <summary>
/// Comprueba con la CLI real que acepta los argumentos de cada tarea. Es inofensivo: usa una carpeta de datos vacía
/// y --offline, así que no ve ninguna sesión guardada ni se conecta a nada.
/// </summary>
public class CliContractTests
{
    private const int WrongCommandLine = 2;

    public static TheoryData<string, string> Commands
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (var (name, arguments) in AllCommands())
            {
                data.Add(name, JsonSerializer.Serialize(arguments));
            }

            return data;
        }
    }

    [CliTheory]
    [MemberData(nameof(Commands))]
    public async Task The_real_cli_accepts_the_arguments(string name, string serializedArguments)
    {
        var home = Directory.CreateTempSubdirectory("ente-admin-test");
        try
        {
            var startInfo = new ProcessStartInfo(CliTheoryAttribute.CliPath)
            {
                RedirectStandardInput = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                CreateNoWindow = true,
            };
            startInfo.Environment["ENTE_CLI_HOME"] = Path.Combine(home.FullName, "vacia");
            startInfo.ArgumentList.Add("--offline");
            foreach (var argument in JsonSerializer.Deserialize<string[]>(serializedArguments)!)
            {
                startInfo.ArgumentList.Add(argument);
            }

            using var process = Process.Start(startInfo)!;
            process.StandardInput.Close();
            var output = process.StandardOutput.ReadToEndAsync();
            var error = await process.StandardError.ReadToEndAsync();
            await output;
            await process.WaitForExitAsync();

            Assert.True(process.ExitCode != WrongCommandLine, $"{name}: {serializedArguments}\n{error}");
        }
        finally
        {
            home.Delete(recursive: true);
        }
    }

    private static IEnumerable<(string Name, IReadOnlyList<string> Arguments)> AllCommands()
    {
        var context = TestData.Context;
        foreach (var task in TaskCatalog.Create(context))
        {
            foreach (var (variant, values) in SampleValues.Variants(task))
            {
                yield return ($"{task.Id} ({variant})", ArgumentsOf(task.Operation, values, []));
            }

            var rows = SampleValues.Rows(task);
            var filled = SampleValues.Required(task);
            foreach (var action in task.Actions.Where(action => action.Operation is not null))
            {
                yield return ($"{task.Id} → {action.Label}", ArgumentsOf(action.Operation!, filled, rows));
                if (action.Operation is AppOperation { BuildPreview: { } preview })
                {
                    yield return ($"{task.Id} → {action.Label} (ensayo)", preview(context, filled, rows).Arguments);
                }
            }
        }

        var email = TestData.ValidEmail();
        var arguments = TestData.Arguments;
        yield return ("usuarios: lista", arguments.UserList());
        yield return ("usuarios: detalle", arguments.UserView(email));
        yield return ("usuarios: cuota", arguments.UpdateSubscription(email, TestData.Quota("50")));
        yield return ("usuarios: vencimiento", arguments.UpdateSubscription(email, TestData.ExpiresOn("31/12/2030")));
        yield return ("usuarios: quitar verificación", arguments.DisableTotp(email));
        yield return ("usuarios: quitar passkeys", arguments.RemovePasskeys(email));
        yield return ("usuarios: eliminar", arguments.DeleteUser(email));

        IReadOnlyList<string> ArgumentsOf(TaskOperation operation, TaskValues values, IReadOnlyList<ResultRow> rows) => operation switch
        {
            AppOperation app => app.Build(context, values, rows).Arguments,
            WindowOperation window => window.Build(context, values, rows),
            _ => throw new InvalidOperationException(),
        };
    }
}
