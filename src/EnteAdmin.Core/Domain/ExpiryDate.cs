using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace EnteAdmin.Core.Domain;

/// <summary>
/// Vencimiento elegido. Igual que la CLI, un día significa las 00:00 de ese día en la hora local.
/// </summary>
public sealed record ExpiryDate
{
    public const string InputFormat = "dd/MM/yyyy";

    private const int MaximumYearsAhead = 100;
    private static readonly string[] AcceptedFormats = ["dd/MM/yyyy", "d/M/yyyy"];

    public DateOnly Date { get; }

    public DateTimeOffset Instant { get; }

    /// <summary>
    /// Valor para --expires con la zona horaria explícita, para que la CLI no tenga que interpretar nada.
    /// </summary>
    public string CliValue => Instant.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);

    private ExpiryDate(DateOnly date, DateTimeOffset instant)
    {
        Date = date;
        Instant = instant;
    }

    public static bool TryCreate(
        string? input,
        DateOnly today,
        TimeZoneInfo zone,
        [NotNullWhen(true)] out ExpiryDate? expiry,
        [NotNullWhen(false)] out string? error)
    {
        expiry = null;
        var text = input?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            error = "Escribe la nueva fecha con el formato día/mes/año.";
            return false;
        }

        if (!DateOnly.TryParseExact(text, AcceptedFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            error = "La fecha no existe o no tiene el formato día/mes/año. Ejemplo: 31/12/2030.";
            return false;
        }

        if (date <= today)
        {
            error = "La fecha tiene que ser posterior a hoy.";
            return false;
        }

        if (date > today.AddYears(MaximumYearsAhead))
        {
            error = $"La fecha no puede superar los {MaximumYearsAhead} años desde hoy.";
            return false;
        }

        error = null;
        expiry = new ExpiryDate(date, StartOfDay(date, zone));
        return true;
    }

    private static DateTimeOffset StartOfDay(DateOnly date, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);

        // En algunos países el cambio de hora se salta la medianoche: se usa la primera hora que existe ese día.
        while (zone.IsInvalidTime(local))
        {
            local = local.AddMinutes(15);
        }

        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }
}
