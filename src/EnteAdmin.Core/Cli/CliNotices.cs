using System.Globalization;
using System.Text.RegularExpressions;

namespace EnteAdmin.Core.Cli;

/// <summary>Estado de una tarea larga. <paramref name="Fraction"/> es nulo si no se conoce el total.</summary>
public sealed record CliProgress(string Text, double? Fraction);

/// <summary>Interpreta lo que la CLI escribe en stderr mientras trabaja.</summary>
public static partial class CliNotices
{
    private const string TruncatedPrefix = "Showing first ";

    private static readonly (string Text, string Translation)[] KnownSteps =
    [
        ("Refreshing album metadata.", "Leyendo tus álbumes…"),
        ("Refreshing selected albums and Favorites.", "Leyendo las fotos de cada álbum…"),
        ("Downloading location data.", "Descargando datos de lugares…"),
        ("Checking the existing files before taking over this export.", "Revisando los archivos que ya hay en la carpeta…"),
    ];

    /// <summary>La lista se cortó en el límite pedido.</summary>
    public static bool IsTruncated(string standardError) =>
        standardError.Contains(TruncatedPrefix, StringComparison.Ordinal);

    /// <summary>Traduce una línea de progreso. Devuelve nulo si la línea no es de progreso.</summary>
    public static CliProgress? ParseProgress(string line)
    {
        foreach (var (text, translation) in KnownSteps)
        {
            if (line == text)
            {
                return new CliProgress(translation, null);
            }
        }

        if (MaintainingPattern().Match(line) is { Success: true } maintaining)
        {
            return new CliProgress($"Comprobando {maintaining.Groups["total"].Value} archivos…", 0);
        }

        if (CompletedPattern().Match(line) is not { Success: true } completed)
        {
            return null;
        }

        var done = long.Parse(completed.Groups["done"].Value, CultureInfo.InvariantCulture);
        var total = long.Parse(completed.Groups["total"].Value, CultureInfo.InvariantCulture);
        return new CliProgress($"{done} de {total} completados", total == 0 ? null : (double)done / total);
    }

    /// <summary>
    /// Lo que queda de stderr tras quitar el progreso y los avisos que la app ya cuenta de otra forma.
    /// No se descarta nada más: si la CLI avisa de algo desconocido, la persona lo ve.
    /// </summary>
    public static string Warnings(string standardError) => string.Join('\n', CliFailureClassifier
        .Sanitize(standardError)
        .Split('\n')
        .Where(line => line.Length > 0
            && !line.StartsWith(TruncatedPrefix, StringComparison.Ordinal)
            && !ExpectedPreviewPattern().IsMatch(line)
            && ParseProgress(line) is null));

    [GeneratedRegex(@"^Maintaining (?<total>[0-9]{1,15}) selected copies\.$", RegexOptions.CultureInvariant)]
    private static partial Regex MaintainingPattern();

    [GeneratedRegex(@"^Completed (?<done>[0-9]{1,15})/(?<total>[0-9]{1,15}) (selected copies|duplicate removal steps)\.$", RegexOptions.CultureInvariant)]
    private static partial Regex CompletedPattern();

    // update-subscription repite en stderr el antes y el después, que la app ya ha enseñado.
    [GeneratedRegex(@"^(Storage|Expires): .+ -> .+$", RegexOptions.CultureInvariant)]
    private static partial Regex ExpectedPreviewPattern();
}
