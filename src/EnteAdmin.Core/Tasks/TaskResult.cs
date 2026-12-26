using System.Text.Json;
using EnteAdmin.Core.Cli;
using EnteAdmin.Core.Photos;

namespace EnteAdmin.Core.Tasks;

public sealed record Fact(string Label, string Value);

/// <summary>Fila de una tabla. Conserva el JSON original para que las acciones usen los datos de la CLI y no el texto en pantalla.</summary>
public sealed record ResultRow(IReadOnlyList<string> Cells, JsonElement Source)
{
    public string Id => Source.RequiredText("id");

    /// <summary>Fotos que representan esta fila en la galería.</summary>
    public IReadOnlyList<PhotoRef> Photos { get; init; } = [];

    /// <summary>Título bajo el que se agrupa en la galería.</summary>
    public string? Group { get; init; }
}

public sealed record ResultColumn(string Title, double Width);

public sealed record ResultTable(IReadOnlyList<ResultColumn> Columns, IReadOnlyList<ResultRow> Rows, string Summary);

/// <summary>Lo que se enseña al terminar una tarea: datos sueltos, una tabla o ambos.</summary>
public sealed record TaskResult
{
    public string? Headline { get; init; }

    public IReadOnlyList<Fact> Facts { get; init; } = [];

    public ResultTable? Table { get; init; }

    /// <summary>JSON completo, para acciones que dependen del resultado y no de una fila.</summary>
    public JsonElement Source { get; init; }
}
