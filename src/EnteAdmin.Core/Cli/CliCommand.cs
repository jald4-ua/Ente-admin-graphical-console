namespace EnteAdmin.Core.Cli;

/// <summary>Una orden completa para ente.exe: sus argumentos, separados, y cómo ejecutarla.</summary>
public sealed record CliCommand(IReadOnlyList<string> Arguments)
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(60);

    /// <summary>Texto para la entrada estándar. Así no aparece en la lista de procesos de Windows.</summary>
    public string? StandardInput { get; init; }

    public TimeSpan Timeout { get; init; } = DefaultTimeout;

    /// <summary>Solo para enseñarla en pantalla. Nunca se ejecuta este texto.</summary>
    public string DisplayText => "ente " + string.Join(' ', Arguments.Select(argument =>
        argument.Length == 0 || argument.Any(char.IsWhiteSpace) ? $"\"{argument}\"" : argument));
}
