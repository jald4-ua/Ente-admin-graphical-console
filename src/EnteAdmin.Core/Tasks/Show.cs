using System.Globalization;
using EnteAdmin.Core.Domain;

namespace EnteAdmin.Core.Tasks;

/// <summary>Formato de los datos de la CLI en pantalla. Lo que la CLI no da se marca; no se inventa.</summary>
internal static class Show
{
    public const string Missing = "La CLI no lo indica";
    public const string Dash = "—";

    public static string Size(long? bytes) => bytes is { } value ? StorageQuota.FormatRounded(value) : Missing;

    public static string SizeCell(long? bytes) => bytes is { } value ? StorageQuota.FormatRounded(value) : Dash;

    public static string Count(long? count) => count is { } value ? value.ToString("N0", SpanishFormat.Culture) : Missing;

    public static string YesNo(bool? flag) => flag switch
    {
        true => "Sí",
        false => "No",
        _ => Missing,
    };

    public static string Instant(DateTimeOffset? instant, TimeZoneInfo zone) =>
        instant is { } value ? SpanishFormat.DateAndTime(value, zone) : Missing;

    public static string InstantCell(DateTimeOffset? instant, TimeZoneInfo zone) =>
        instant is { } value
            ? TimeZoneInfo.ConvertTime(value, zone).ToString("dd/MM/yyyy HH:mm", SpanishFormat.Culture)
            : Dash;

    /// <summary>
    /// Fecha de una foto: la de su propio reloj (sin zona) o, si no consta, la de creación en hora local.
    /// </summary>
    public static string PhotoDate(string? cameraTime, DateTimeOffset? createdAt, TimeZoneInfo zone) =>
        DateTime.TryParse(cameraTime, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)
            ? local.ToString("dd/MM/yyyy HH:mm", SpanishFormat.Culture)
            : InstantCell(createdAt, zone);

    public static string Day(string? isoDate) =>
        DateOnly.TryParseExact(isoDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? SpanishFormat.LongDate(date)
            : isoDate ?? Missing;

    /// <summary>Quita el prefijo \\?\ que Windows usa por dentro para rutas largas.</summary>
    public static string LocalPath(string path)
    {
        const string longPathPrefix = @"\\?\";
        return path.StartsWith(longPathPrefix, StringComparison.Ordinal) ? path[longPathPrefix.Length..] : path;
    }

    public static string Plural(long count, string singular, string plural) =>
        $"{count.ToString("N0", SpanishFormat.Culture)} {(count == 1 ? singular : plural)}";
}
