using System.Text.Json;
using EnteAdmin.Core.Cli;

namespace EnteAdmin.Core.Tasks;

public enum TaskSection
{
    Account,
    Photos,
    Backups,
    Codes,
    Tools,
}

/// <summary>Resumen que se aprueba antes de cambiar algo.</summary>
public sealed record Confirmation(string Title, string ApplyLabel)
{
    public IReadOnlyList<Fact> Details { get; init; } = [];

    public string? Warning { get; init; }

    public bool IsDestructive { get; init; }

    /// <summary>Texto que hay que escribir para poder continuar, en acciones que no se pueden deshacer.</summary>
    public string? RequiredText { get; init; }

    public string CommandText { get; init; } = string.Empty;
}

/// <summary>Datos comunes que necesitan las tareas para construir sus órdenes.</summary>
public sealed record TaskContext(EnteArguments Arguments, string AccountAlias, string Server, TimeZoneInfo Zone);

/// <summary>Cómo se ejecuta una orden de la CLI.</summary>
public abstract record TaskOperation
{
    /// <summary>Resumen previo. Obligatorio en todo lo que modifica algo.</summary>
    public Func<TaskContext, TaskValues, IReadOnlyList<ResultRow>, Confirmation>? Confirm { get; init; }

    /// <summary>La orden puede cambiar qué cuentas tiene guardadas la CLI.</summary>
    public bool AffectsAccounts { get; init; }
}

/// <summary>Se ejecuta sin ventana y la app enseña la respuesta.</summary>
public sealed record AppOperation(Func<TaskContext, TaskValues, IReadOnlyList<ResultRow>, CliCommand> Build) : TaskOperation
{
    /// <summary>
    /// Orden de ensayo (--dry-run). Su respuesta completa el resumen, y el resultado real se compara con ella.
    /// </summary>
    public Func<TaskContext, TaskValues, IReadOnlyList<ResultRow>, CliCommand>? BuildPreview { get; init; }

    public Func<JsonElement, IReadOnlyList<Fact>>? DescribePreview { get; init; }

    /// <summary>Datos que deben coincidir entre el ensayo y el resultado.</summary>
    public Func<JsonElement, IReadOnlyList<string>>? Fingerprint { get; init; }

    /// <summary>Mensaje de éxito a partir de la respuesta.</summary>
    public Func<JsonElement, string>? DescribeSuccess { get; init; }
}

/// <summary>
/// Se ejecuta en la ventana de la CLI porque pide o enseña secretos. La app no ve su contenido.
/// </summary>
public sealed record WindowOperation(Func<TaskContext, TaskValues, IReadOnlyList<ResultRow>, IReadOnlyList<string>> Build) : TaskOperation
{
    public WindowClosing Closing { get; init; } = WindowClosing.WhenSuccessful;

    public required string DoneMessage { get; init; }
}

public enum SelectionNeed
{
    None,
    One,
    Many,
}

/// <summary>Botón que aparece con el resultado: ejecuta algo o abre otra tarea con datos ya puestos.</summary>
public sealed record ResultAction(string Label, SelectionNeed Selection)
{
    public TaskOperation? Operation { get; init; }

    public string? OpensTask { get; init; }

    /// <summary>Valores para la tarea que se abre, a partir de la fila elegida o, si no hay filas, del resultado.</summary>
    public Func<JsonElement, IReadOnlyDictionary<string, string>>? Prefill { get; init; }

    public bool IsDestructive { get; init; }

    /// <summary>Motivo por el que no se puede usar con esa fila, o nulo.</summary>
    public Func<TaskContext, ResultRow, string?>? WhyNot { get; init; }

    /// <summary>Si depende del resultado (por ejemplo, «Activar» solo cuando está desactivado).</summary>
    public Func<JsonElement, bool>? IsVisible { get; init; }
}

/// <summary>Una cosa que la persona puede hacer, descrita sin código de interfaz.</summary>
public sealed record TaskDefinition(string Id, TaskSection Section, string Title, string Description, string RunLabel)
{
    public IReadOnlyList<FieldSpec> Fields { get; init; } = [];

    public required TaskOperation Operation { get; init; }

    public Func<JsonElement, TaskResult>? Present { get; init; }

    public IReadOnlyList<ResultAction> Actions { get; init; } = [];

    /// <summary>Tarea desde la que se llega. Las que tienen origen no salen en la lista.</summary>
    public string? ParentId { get; init; }

    /// <summary>App en la que hace falta tener sesión.</summary>
    public CliApp App { get; init; } = CliApp.Photos;

    /// <summary>Consulta sin riesgo que se lanza al abrir la tarea.</summary>
    public bool RunsOnOpen { get; init; }

    /// <summary>Usa la biblioteca local de fotos: la CLI solo permite una de estas a la vez.</summary>
    public bool UsesLibrary { get; init; }

    /// <summary>Se puede detener sin dejar nada a medias.</summary>
    public bool CanStop { get; init; }

    /// <summary>La CLI puede entregar un resultado válido y terminar con error.</summary>
    public bool AllowsPartialResult { get; init; }
}
