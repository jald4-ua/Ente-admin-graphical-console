using System.Globalization;

namespace EnteAdmin.Core.Domain;

/// <summary>Formato único de números y fechas en pantalla, sea cual sea el idioma de Windows.</summary>
public static class SpanishFormat
{
    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("es-ES");

    public static string LongDate(DateOnly date) => date.ToString("d 'de' MMMM 'de' yyyy", Culture);

    public static string DateAndTime(DateTimeOffset instant, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(instant, zone).ToString("d 'de' MMMM 'de' yyyy, HH:mm", Culture);

    public static string ShortDate(DateTimeOffset instant, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(instant, zone).ToString("dd/MM/yyyy", Culture);
}
