using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace EnteAdmin.Core.Domain;

public enum StorageUnit
{
    GB,
    TB,
}

/// <summary>
/// Cuota escrita por la persona. Ente usa potencias de 1024: 1 GB = 1024³ bytes.
/// </summary>
public sealed record StorageQuota
{
    private const long BytesPerMegabyte = 1L << 20;
    private const long BytesPerGigabyte = 1L << 30;
    private const long BytesPerTerabyte = 1L << 40;
    private const long MinimumBytes = BytesPerGigabyte;

    // Es el mismo tope que aplica la propia CLI con --no-limit.
    private const long MaximumBytes = 100 * BytesPerTerabyte;

    public long Bytes { get; }

    /// <summary>Valor exacto para --storage, por ejemplo "1.5TB".</summary>
    public string CliValue { get; }

    private StorageQuota(long bytes, string cliValue)
    {
        Bytes = bytes;
        CliValue = cliValue;
    }

    public static bool TryCreate(
        string? amount,
        StorageUnit unit,
        [NotNullWhen(true)] out StorageQuota? quota,
        [NotNullWhen(false)] out string? error)
    {
        quota = null;
        if (!DecimalAmount.TryNormalize(amount, "Escribe la nueva cuota.", out var normalized, out error))
        {
            return false;
        }

        // La CLI multiplica en coma flotante y trunca. Se hace igual para poder comparar su respuesta byte a byte.
        var multiplier = unit == StorageUnit.TB ? BytesPerTerabyte : BytesPerGigabyte;
        var exact = double.Parse(normalized, CultureInfo.InvariantCulture) * multiplier;
        if (exact < MinimumBytes)
        {
            error = "La cuota mínima es 1 GB.";
            return false;
        }

        if (exact > MaximumBytes)
        {
            error = "La cuota máxima es 100 TB.";
            return false;
        }

        error = null;
        quota = new StorageQuota((long)exact, normalized + unit);
        return true;
    }

    /// <summary>Cuotas: usa "≈" cuando el redondeo a dos decimales pierde precisión.</summary>
    public static string Format(long bytes)
    {
        var (rounded, unit, isExact) = Scale(bytes);
        return $"{(isExact ? string.Empty : "≈ ")}{rounded.ToString("0.##", SpanishFormat.Culture)} {unit}";
    }

    /// <summary>Espacio usado y tamaños de archivo, donde el redondeo se da por supuesto.</summary>
    public static string FormatRounded(long bytes)
    {
        var (rounded, unit, _) = Scale(bytes);
        return $"{rounded.ToString("0.##", SpanishFormat.Culture)} {unit}";
    }

    public static string FormatBytes(long bytes) =>
        $"{bytes.ToString("N0", SpanishFormat.Culture)} bytes";

    private static (decimal Rounded, string Unit, bool IsExact) Scale(long bytes)
    {
        var (divisor, unit) = bytes switch
        {
            >= BytesPerTerabyte => (BytesPerTerabyte, "TB"),
            >= BytesPerGigabyte => (BytesPerGigabyte, "GB"),
            >= BytesPerMegabyte => (BytesPerMegabyte, "MB"),
            > 0 => (1L << 10, "KB"),
            _ => (BytesPerMegabyte, "MB"),
        };
        var exact = (decimal)bytes / divisor;
        var rounded = Math.Round(exact, 2);
        return (rounded, unit, rounded == exact);
    }
}
