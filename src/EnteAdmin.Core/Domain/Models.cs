namespace EnteAdmin.Core.Domain;

/// <summary>Cuenta guardada en la CLI de este equipo (<c>ente account list</c>).</summary>
public sealed record CliAccount(string Name, string Email, string Host, IReadOnlyList<string> Apps, bool Selected, string? UserId = null);

/// <summary>Fila de <c>ente admin user list</c>. La CLI no incluye aquí ni plan ni cuota.</summary>
public sealed record UserSummary(string Id, string Email, DateTimeOffset? CreatedAt);

/// <summary>Suscripción tal como la devuelve la CLI. Un valor nulo significa que la CLI no lo indicó.</summary>
public sealed record Subscription(string? ProductId, long? StorageBytes, DateTimeOffset? ExpiresAt)
{
    public const string FreeProductId = "free";

    public bool IsFree => ProductId == FreeProductId;
}

/// <summary>Detalle de <c>ente admin user view</c>.</summary>
public sealed record UserDetails(string Id, string Email, DateTimeOffset? CreatedAt, Subscription? Subscription);

/// <summary>Espacio que ocupa la cuenta propia. La CLI no da este dato de otros usuarios.</summary>
public sealed record StorageUsage(long? UsedBytes, long? FileCount);
