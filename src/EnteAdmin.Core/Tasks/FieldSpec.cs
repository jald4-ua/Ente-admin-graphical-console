using System.Globalization;
using EnteAdmin.Core.Domain;

namespace EnteAdmin.Core.Tasks;

public enum FieldKind
{
    Text,
    Lines,
    Email,
    Number,
    Size,
    Date,
    Choice,
    Toggle,
    Folder,
    SaveFile,
}

public sealed record FieldChoice(string Value, string Label);

/// <summary>Un dato del formulario de una tarea y las reglas para darlo por bueno.</summary>
public sealed record FieldSpec(string Key, string Label, FieldKind Kind)
{
    public string? Hint { get; init; }

    public string? Placeholder { get; init; }

    public bool IsRequired { get; init; }

    /// <summary>Se enseña bajo «Más opciones».</summary>
    public bool IsAdvanced { get; init; }

    public int MaxLength { get; init; } = 260;

    public IReadOnlyList<FieldChoice> Choices { get; init; } = [];

    public IReadOnlyList<string> Units { get; init; } = [];

    public int Minimum { get; init; }

    public int Maximum { get; init; } = int.MaxValue;

    /// <summary>Regla extra. Devuelve el mensaje de error o nulo.</summary>
    public Func<string, string?>? ExtraRule { get; init; }

    /// <summary>
    /// Comprueba lo escrito y lo convierte al formato de la CLI. Valor nulo sin error significa "sin rellenar".
    /// </summary>
    public (string? Value, string? Error) Validate(string? raw, string? unit = null)
    {
        var text = Kind == FieldKind.Lines ? raw ?? string.Empty : raw?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            return (null, IsRequired ? RequiredMessage : null);
        }

        if (text.Length > MaxLength)
        {
            return (null, $"El texto no puede superar los {MaxLength} caracteres.");
        }

        if (text.Any(c => char.IsControl(c) && !(Kind == FieldKind.Lines && c is '\n' or '\r' or '\t')))
        {
            return (null, "El texto contiene caracteres que no se pueden usar.");
        }

        var (value, error) = Convert(text, unit);
        return error is null && value is not null && ExtraRule?.Invoke(value) is { } broken ? (null, broken) : (value, error);
    }

    private string RequiredMessage => Kind switch
    {
        FieldKind.Folder => "Elige una carpeta.",
        FieldKind.SaveFile => "Elige dónde guardar el archivo.",
        FieldKind.Email => "Escribe un correo.",
        _ => "Rellena este campo.",
    };

    private (string? Value, string? Error) Convert(string text, string? unit)
    {
        switch (Kind)
        {
            case FieldKind.Email:
                return EmailAddress.TryCreate(text, out var email, out var emailError) ? (email.Value, null) : (null, emailError);

            case FieldKind.Number:
                return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                    && number >= Minimum
                    && number <= Maximum
                        ? (number.ToString(CultureInfo.InvariantCulture), null)
                        : (null, $"Escribe un número entre {Minimum} y {Maximum}.");

            case FieldKind.Size:
                if (!DecimalAmount.TryNormalize(text, RequiredMessage, out var amount, out var sizeError))
                {
                    return (null, sizeError);
                }

                return amount == "0" ? (null, "El tamaño debe ser mayor que cero.") : (amount + (unit ?? Units[0]), null);

            case FieldKind.Date:
                return DateOnly.TryParseExact(text, ["dd/MM/yyyy", "d/M/yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                    ? (date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), null)
                    : (null, "La fecha no existe o no tiene el formato día/mes/año. Ejemplo: 31/12/2025.");

            case FieldKind.Folder:
            case FieldKind.SaveFile:
                if (!Path.IsPathFullyQualified(text))
                {
                    return (null, "Usa el botón Elegir o escribe la ruta completa. Ejemplo: D:\\Copias\\Ente.");
                }

                return Kind == FieldKind.SaveFile && File.Exists(text)
                    ? (null, "Ya existe un archivo con ese nombre. Elige otro.")
                    : (text, null);

            case FieldKind.Choice:
                return Choices.Any(choice => choice.Value == text) ? (text, null) : (null, "Elige una de las opciones.");

            default:
                return (text, null);
        }
    }
}

/// <summary>Datos ya validados de un formulario.</summary>
public sealed class TaskValues(IReadOnlyDictionary<string, string> values)
{
    public static readonly TaskValues Empty = new(new Dictionary<string, string>());

    public string? this[string key] => values.GetValueOrDefault(key);

    public bool IsOn(string key) => values.ContainsKey(key);

    public string Required(string key) =>
        this[key] ?? throw new InvalidOperationException($"Falta el valor obligatorio «{key}».");

    /// <summary>Un elemento por línea, sin líneas vacías.</summary>
    public IReadOnlyList<string> Lines(string key) =>
        this[key]?.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [];
}
