using EnteAdmin.Core.Cli;

namespace EnteAdmin.Core.Tasks;

/// <summary>
/// Monta los argumentos de una tarea. Los textos libres van como <c>--opción=valor</c> en un solo argumento
/// o detrás de <c>--</c>, de modo que nunca se interpretan como otra opción.
/// </summary>
internal sealed class CommandBuilder(params string[] command)
{
    private readonly List<string> _options = [];
    private readonly List<string> _operands = [];

    public CommandBuilder Option(string name, string? value)
    {
        if (value is not null)
        {
            _options.Add($"--{name}={value}");
        }

        return this;
    }

    public CommandBuilder Options(string name, IEnumerable<string> values)
    {
        foreach (var value in values)
        {
            Option(name, value);
        }

        return this;
    }

    public CommandBuilder Flag(string name, bool isOn = true)
    {
        if (isOn)
        {
            _options.Add($"--{name}");
        }

        return this;
    }

    public CommandBuilder Operand(string value)
    {
        _operands.Add(value);
        return this;
    }

    public CommandBuilder Operands(IEnumerable<string> values)
    {
        _operands.AddRange(values);
        return this;
    }

    public CliCommand ForAccount(TaskContext context, TimeSpan? timeout = null) =>
        new(context.Arguments.ForAccount([.. command, .. _options], _operands)) { Timeout = timeout ?? CliCommand.DefaultTimeout };

    public CliCommand WithoutAccount(TimeSpan? timeout = null) =>
        new(EnteArguments.WithoutAccount([.. command, .. _options], _operands)) { Timeout = timeout ?? CliCommand.DefaultTimeout };

    public IReadOnlyList<string> ForAccountWindow(TaskContext context) =>
        context.Arguments.ForAccountWindow([.. command, .. _options], _operands);

    public IReadOnlyList<string> WithoutAccountWindow() =>
        EnteArguments.WithoutAccountWindow([.. command, .. _options], _operands);
}
