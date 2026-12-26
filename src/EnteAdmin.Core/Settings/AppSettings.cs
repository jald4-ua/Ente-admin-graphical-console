using System.Text.Json;
using EnteAdmin.Core.Cli;

namespace EnteAdmin.Core.Settings;

public sealed class SettingsException(string message, Exception? innerException = null)
    : Exception(message, innerException);

/// <summary>Datos no secretos de la instalación. Aquí no van contraseñas, claves ni tokens.</summary>
public sealed record AppSettings
{
    public const string FileName = "EnteAdmin.settings.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public required string AccountAlias { get; init; }

    public required Uri WebUrl { get; init; }

    public required Uri ApiUrl { get; init; }

    public required Uri SiloHealthUrl { get; init; }

    public static AppSettings Load(string directory)
    {
        var path = Path.Combine(directory, FileName);
        try
        {
            return Parse(File.ReadAllText(path));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new SettingsException($"No se puede leer {FileName}. Debe estar en la misma carpeta que la app.", exception);
        }
    }

    public static AppSettings Parse(string json)
    {
        AppSettings settings;
        try
        {
            settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions)
                ?? throw new SettingsException($"{FileName} está vacío.");
        }
        catch (JsonException exception)
        {
            throw new SettingsException($"{FileName} tiene un error de formato o le falta un dato.", exception);
        }

        if (!EnteArguments.IsValidAlias(settings.AccountAlias))
        {
            throw new SettingsException("El alias de la cuenta no es válido.");
        }

        RequireHttps(settings.WebUrl, "webUrl");
        RequireHttps(settings.ApiUrl, "apiUrl");
        RequireHttps(settings.SiloHealthUrl, "siloHealthUrl");
        return settings;
    }

    private static void RequireHttps(Uri? url, string name)
    {
        // SEGURIDAD: solo HTTPS, y sin usuario:contraseña dentro de la dirección.
        if (url is null || !url.IsAbsoluteUri || url.Scheme != Uri.UriSchemeHttps || url.UserInfo.Length > 0)
        {
            throw new SettingsException($"«{name}» debe ser una dirección https:// completa y sin credenciales.");
        }
    }
}
