using EnteAdmin.Core.Admin;
using EnteAdmin.Core.Cli;
using EnteAdmin.Core.Domain;

namespace EnteAdmin.Core.Presentation;

/// <summary>Textos del resumen que se enseña antes de escribir.</summary>
public sealed class ReviewViewModel
{
    public ReviewViewModel(ChangeReview review, EnteArguments arguments, string server, TimeZoneInfo zone, DateTimeOffset now, long? usedBytes = null)
    {
        Email = review.Email.Value;
        UserId = review.User.Id;
        Server = server;
        var before = review.Before;
        var after = review.After;
        var quotaBefore = StorageQuota.Format(before.StorageBytes!.Value);
        var expiryBefore = SpanishFormat.DateAndTime(before.ExpiresAt!.Value, zone);

        if (review.Change is QuotaChange)
        {
            ChangedField = "Cuota";
            BeforeText = quotaBefore;
            AfterText = StorageQuota.Format(after.StorageBytes!.Value);
            UnchangedField = "Vencimiento";
            UnchangedText = $"{expiryBefore} (no cambia)";
            Warning = after.StorageBytes < before.StorageBytes ? DescribeReduction(after.StorageBytes!.Value, usedBytes) : null;
        }
        else
        {
            ChangedField = "Vencimiento";
            BeforeText = expiryBefore;
            AfterText = SpanishFormat.DateAndTime(after.ExpiresAt!.Value, zone);
            UnchangedField = "Cuota";
            UnchangedText = $"{quotaBefore} (no cambia)";
            Warning = after.ExpiresAt < before.ExpiresAt && before.ExpiresAt > now
                ? "La fecha nueva es anterior a la actual: el plan vencerá antes."
                : null;
        }

        CommandText = new CliCommand(arguments.UpdateSubscription(review.Email, review.Change)).DisplayText;
    }

    public string Email { get; }

    public string UserId { get; }

    public string Server { get; }

    public string ChangedField { get; }

    public string BeforeText { get; }

    public string AfterText { get; }

    public string UnchangedField { get; }

    public string UnchangedText { get; }

    public string? Warning { get; }

    /// <summary>Solo informativo. La app ejecuta la lista de argumentos, no este texto.</summary>
    public string CommandText { get; }

    private static string DescribeReduction(long quota, long? used) => used switch
    {
        null => "Vas a reducir la cuota. La CLI no indica cuánto espacio usan otras personas: si usa más que la cuota nueva, no podrá subir más fotos.",
        { } bytes when bytes >= quota => $"Ya usas {StorageQuota.FormatRounded(bytes)}, más que la cuota nueva. No podrás subir más fotos hasta que liberes espacio.",
        { } bytes => $"Vas a reducir la cuota. Ahora usas {StorageQuota.FormatRounded(bytes)}.",
    };
}
