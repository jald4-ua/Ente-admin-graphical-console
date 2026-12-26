using System.Globalization;
using System.Text.Json;

namespace EnteAdmin.Core.Cli;

/// <summary>Lectura estricta de campos: si falta es nulo; si tiene otro tipo, es un error de formato.</summary>
internal static class JsonFields
{
    /// <summary>Interpreta el texto y devuelve una copia que sigue siendo válida al cerrar el documento.</summary>
    public static JsonElement ParseRoot(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.Clone();
        }
        catch (JsonException exception)
        {
            throw new CliFormatException("La CLI no devolvió datos en el formato JSON esperado.", exception);
        }
    }

    public static JsonElement RequireObject(this JsonElement element) => element.Require(JsonValueKind.Object);

    public static IEnumerable<JsonElement> RequireItems(this JsonElement element) =>
        element.Require(JsonValueKind.Array).EnumerateArray().Select(RequireObject);

    public static string RequiredText(this JsonElement element, string name) =>
        element.Text(name) is { Length: > 0 } text
            ? text
            : throw new CliFormatException($"Falta el campo «{name}» en la respuesta de la CLI.");

    public static string? Text(this JsonElement element, string name)
    {
        if (!element.TryGetValue(name, out var value))
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.String ? value.GetString() : throw Unexpected(name);
    }

    public static long? Integer(this JsonElement element, string name)
    {
        if (!element.TryGetValue(name, out var value))
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) ? number : throw Unexpected(name);
    }

    public static bool? Flag(this JsonElement element, string name)
    {
        if (!element.TryGetValue(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw Unexpected(name),
        };
    }

    public static DateTimeOffset? Instant(this JsonElement element, string name)
    {
        if (element.Text(name) is not { } text)
        {
            return null;
        }

        return DateTimeOffset.TryParse(
            text,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var instant)
            ? instant
            : throw Unexpected(name);
    }

    public static JsonElement? Object(this JsonElement element, string name) =>
        element.TryGetValue(name, out var value) ? value.RequireObject() : null;

    public static IReadOnlyList<JsonElement> Items(this JsonElement element, string name) =>
        element.TryGetValue(name, out var value) ? [.. value.RequireItems()] : [];

    public static IReadOnlyList<string> Texts(this JsonElement element, string name)
    {
        if (!element.TryGetValue(name, out var value))
        {
            return [];
        }

        return [.. value.Require(JsonValueKind.Array).EnumerateArray().Select(item =>
            item.ValueKind == JsonValueKind.String ? item.GetString()! : throw Unexpected(name))];
    }

    private static JsonElement Require(this JsonElement element, JsonValueKind expected) =>
        element.ValueKind == expected
            ? element
            : throw new CliFormatException("La CLI devolvió datos con una estructura distinta de la esperada.");

    private static bool TryGetValue(this JsonElement element, string name, out JsonElement value) =>
        element.TryGetProperty(name, out value) && value.ValueKind != JsonValueKind.Null;

    private static CliFormatException Unexpected(string name) =>
        new($"El campo «{name}» de la respuesta de la CLI tiene un valor inesperado.");
}
