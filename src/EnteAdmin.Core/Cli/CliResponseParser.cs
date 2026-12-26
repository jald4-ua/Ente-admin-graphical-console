using System.Text.Json;
using System.Text.RegularExpressions;
using EnteAdmin.Core.Domain;

namespace EnteAdmin.Core.Cli;

/// <summary>La CLI respondió algo que no coincide con el formato documentado.</summary>
public sealed class CliFormatException(string message, Exception? innerException = null)
    : Exception(message, innerException);

/// <summary>
/// Lee la salida --json de Ente CLI 0.4.x. Los campos que falten quedan en nulo; no se inventa ninguno.
/// </summary>
public static partial class CliResponseParser
{
    public static string ParseVersion(string output)
    {
        var match = VersionPattern().Match(output.Trim());
        return match.Success
            ? match.Groups["version"].Value
            : throw new CliFormatException("El programa instalado no se identifica como la CLI nueva de Ente.");
    }

    public static IReadOnlyList<CliAccount> ParseAccounts(string json) =>
        [.. JsonFields.ParseRoot(json).RequireItems().Select(element => new CliAccount(
            element.RequiredText("name"),
            element.Text("email") ?? string.Empty,
            element.RequiredText("host"),
            element.Texts("apps"),
            element.Flag("selected") ?? false,
            element.Text("id")))];

    public static IReadOnlyList<UserSummary> ParseUsers(string json) =>
        [.. JsonFields.ParseRoot(json).RequireItems().Select(element => new UserSummary(
            element.RequiredText("id"),
            element.Text("email") ?? string.Empty,
            element.Instant("createdAt")))];

    public static UserDetails ParseUser(string json)
    {
        var root = JsonFields.ParseRoot(json).RequireObject();
        return new UserDetails(
            root.RequiredText("id"),
            root.RequiredText("email"),
            root.Instant("createdAt"),
            root.Object("subscription") is { } subscription
                ? new Subscription(subscription.Text("productId"), subscription.Integer("storage"), subscription.Instant("expiresAt"))
                : null);
    }

    /// <summary>Uso de la cuenta propia (<c>ente photos usage</c>).</summary>
    public static StorageUsage ParseUsage(string json)
    {
        var root = JsonFields.ParseRoot(json).RequireObject();
        return new StorageUsage(root.Integer("userStorage"), root.Integer("userFileCount"));
    }

    /// <summary>Respuesta de una acción que solo interesa si es JSON válido.</summary>
    public static JsonElement ParseObject(string json) => JsonFields.ParseRoot(json).RequireObject();

    [GeneratedRegex(@"^ente (?<version>[0-9]+\.[0-9]+\.[0-9]+\S*)$", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();
}
