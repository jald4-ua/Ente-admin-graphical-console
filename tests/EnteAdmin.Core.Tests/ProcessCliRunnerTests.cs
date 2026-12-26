using System.Text.Json;
using EnteAdmin.Core.Cli;

namespace EnteAdmin.Core.Tests;

/// <summary>Lanza un proceso real de prueba para comprobar el paso de argumentos.</summary>
public class ProcessCliRunnerTests
{
    private static readonly ProcessCliRunner Runner = new(Path.Combine(
        AppContext.BaseDirectory,
        OperatingSystem.IsWindows() ? "FakeEnteCli.exe" : "FakeEnteCli"));

    private static CliCommand Command(params string[] arguments) => new(arguments);

    [Fact]
    public async Task Every_argument_arrives_intact_and_separate()
    {
        string[] arguments =
        [
            "con espacios", "comillas \" dobles", "barra final\\", "a&b|c>d<e^f", "%PATH%", "$(calc)", "`calc`", "ñandú €", "", "--opción=valor",
        ];

        var result = await Runner.RunAsync(Command(arguments));

        Assert.True(result.Succeeded, result.StandardError);
        Assert.Equal(arguments, JsonSerializer.Deserialize<string[]>(result.StandardOutput));
    }

    [Fact]
    public async Task Reports_the_exit_code_and_the_error_text()
    {
        var result = await Runner.RunAsync(Command("fail"));

        Assert.False(result.Succeeded);
        Assert.Equal(1, result.ExitCode);
        Assert.Contains("fallo de prueba", result.StandardError);
    }

    [Fact]
    public async Task Never_leaves_the_cli_waiting_for_input() =>
        Assert.Equal("stdin vacío", (await Runner.RunAsync(Command("read-stdin"))).StandardOutput);

    [Fact]
    public async Task Stops_a_process_that_does_not_answer()
    {
        var result = await Runner.RunAsync(new CliCommand(["hang"]) { Timeout = TimeSpan.FromMilliseconds(500) });

        Assert.True(result.TimedOut);
        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task Sends_text_through_standard_input() => Assert.Equal(
        "ñandú\nsegunda línea",
        (await Runner.RunAsync(new CliCommand(["echo-stdin"]) { StandardInput = "ñandú\nsegunda línea" })).StandardOutput);

    [Fact]
    public async Task Reports_progress_line_by_line()
    {
        var progress = new Collector();

        var result = await Runner.RunAsync(Command("progress"), progress);

        Assert.Equal(["Refreshing album metadata.", "Completed 1/2 selected copies."], progress.Lines);
        Assert.Contains("Completed 1/2", result.StandardError);
    }

    [Fact]
    public async Task Cancelling_stops_the_process()
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Runner.RunAsync(Command("hang"), cancellationToken: stop.Token));
    }

    [Fact]
    public void Knows_when_the_cli_is_not_installed() =>
        Assert.False(new ProcessCliRunner(Path.Combine(AppContext.BaseDirectory, "no-existe.exe")).IsInstalled);

    private sealed class Collector : IProgress<string>
    {
        public List<string> Lines { get; } = [];

        public void Report(string value) => Lines.Add(value);
    }
}
