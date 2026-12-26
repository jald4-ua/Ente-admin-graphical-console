using EnteAdmin.Core.Admin;
using EnteAdmin.Core.Cli;
using EnteAdmin.Core.Domain;
using EnteAdmin.Core.Tasks;

namespace EnteAdmin.Core.Tests;

/// <summary>Datos inventados. Ningún correo, ID o servidor de aquí es real.</summary>
internal static class TestData
{
    public const string UserId = "1580559962386438";
    public const string Email = "ana@example.com";
    public const long FortyGigabytes = 42_949_672_960;

    public static readonly Uri Server = new("https://server.example:8443");

    public static readonly TimeZoneInfo Madrid = TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid");

    public static readonly DateTimeOffset Now = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);

    public static readonly DateTimeOffset Expiry = new(2027, 1, 5, 10, 12, 0, TimeSpan.Zero);

    public static readonly Subscription Free = new("free", FortyGigabytes, Expiry);

    public static readonly UserDetails User = new(UserId, Email, new DateTimeOffset(2026, 1, 5, 10, 12, 0, TimeSpan.Zero), Free);

    public static readonly EnteArguments Arguments = new("prueba", Server);

    public static readonly TaskContext Context = new(Arguments, "prueba", "https://server.example:8443", Madrid);

    public static EmailAddress ValidEmail(string text = Email) =>
        EmailAddress.TryCreate(text, out var email, out _) ? email : throw new ArgumentException(text);

    public static QuotaChange Quota(string amount, StorageUnit unit = StorageUnit.GB) =>
        StorageQuota.TryCreate(amount, unit, out var quota, out var error) ? new QuotaChange(quota) : throw new ArgumentException(error);

    public static ExpiryChange ExpiresOn(string date) =>
        ExpiryDate.TryCreate(date, new DateOnly(2026, 12, 25), Madrid, out var expiry, out var error)
            ? new ExpiryChange(expiry)
            : throw new ArgumentException(error);

    public static ChangeReview Review(SubscriptionChange change, UserDetails? user = null) =>
        ChangeReview.TryCreate(user ?? User, change, out var review, out var error) ? review! : throw new ArgumentException(error);

    /// <summary>JSON con la misma forma que devuelve «ente admin user view --json» en la 0.4.10.</summary>
    public static string UserJson(
        long storage = FortyGigabytes,
        string expiresAt = "2027-01-05T10:12:00.000000Z",
        string productId = "free",
        string id = UserId) =>
        $$$"""{"createdAt":"2026-01-05T10:12:00.000000Z","email":"{{{Email}}}","id":"{{{id}}}","subscription":{"productId":"{{{productId}}}","storage":{{{storage}}},"expiresAt":"{{{expiresAt}}}"}}""" + "\n";
}

internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}
