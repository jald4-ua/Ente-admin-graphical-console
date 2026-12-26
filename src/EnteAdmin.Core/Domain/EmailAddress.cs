using System.Diagnostics.CodeAnalysis;

namespace EnteAdmin.Core.Domain;

/// <summary>Correo ya validado. Es el único texto libre que llega a la CLI.</summary>
public sealed record EmailAddress
{
    private const int MaxLength = 254;
    private const string ForbiddenCharacters = "\"(),:;<>[]\\";

    public string Value { get; }

    private EmailAddress(string value) => Value = value;

    public static bool TryCreate(
        string? input,
        [NotNullWhen(true)] out EmailAddress? email,
        [NotNullWhen(false)] out string? error)
    {
        email = null;
        var text = input?.Trim() ?? string.Empty;
        error = Validate(text);
        if (error is not null)
        {
            return false;
        }

        email = new EmailAddress(text);
        return true;
    }

    public override string ToString() => Value;

    private static string? Validate(string text)
    {
        const string invalid = "El correo no es válido. Ejemplo: persona@ejemplo.com";

        if (text.Length == 0)
        {
            return "Escribe un correo.";
        }

        if (text.Length > MaxLength)
        {
            return "El correo es demasiado largo.";
        }

        // SEGURIDAD: un texto que empiece por guion se interpretaría como una opción de la CLI.
        if (text[0] == '-')
        {
            return "El correo no puede empezar por un guion.";
        }

        if (text.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || ForbiddenCharacters.Contains(c)))
        {
            return invalid;
        }

        var parts = text.Split('@');
        if (parts.Length != 2 || parts[0].Length == 0)
        {
            return invalid;
        }

        var labels = parts[1].Split('.');
        var domainIsValid = labels.Length >= 2 && labels.All(label =>
            label.Length > 0
            && label[0] != '-'
            && label[^1] != '-'
            && label.All(c => char.IsLetterOrDigit(c) || c == '-'));

        return domainIsValid ? null : invalid;
    }
}
