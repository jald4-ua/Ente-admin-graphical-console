using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace EnteAdmin.Core.Domain;

/// <summary>Lee números escritos por personas y los pasa al formato de la CLI (punto decimal, sin ceros de más).</summary>
public static partial class DecimalAmount
{
    public static bool TryNormalize(
        string? input,
        string emptyMessage,
        [NotNullWhen(true)] out string? normalized,
        [NotNullWhen(false)] out string? error)
    {
        normalized = null;
        var text = input?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            error = emptyMessage;
            return false;
        }

        // "1.500" es mil quinientos en España y uno y medio en otros países: se rechaza en vez de adivinar.
        if (ThousandsSeparatorPattern().IsMatch(text))
        {
            error = "Escribe el número sin separador de miles. Por ejemplo: 1500.";
            return false;
        }

        if (!AmountPattern().IsMatch(text))
        {
            error = "Escribe solo un número, con dos decimales como mucho. La unidad se elige al lado.";
            return false;
        }

        var value = text.Replace(',', '.');
        if (value.Contains('.'))
        {
            value = value.TrimEnd('0').TrimEnd('.');
        }

        value = value.TrimStart('0');
        normalized = value.Length == 0 || value[0] == '.' ? "0" + value : value;
        error = null;
        return true;
    }

    [GeneratedRegex(@"^[0-9]{1,9}([.,][0-9]{1,2})?$", RegexOptions.CultureInvariant)]
    private static partial Regex AmountPattern();

    [GeneratedRegex(@"^[0-9]{1,3}([.,\s][0-9]{3})+$", RegexOptions.CultureInvariant)]
    private static partial Regex ThousandsSeparatorPattern();
}
