namespace EnteAdmin.Core.Domain;

/// <summary>
/// Un cambio toca una sola cosa: la cuota o el vencimiento. Al ser tipos distintos,
/// no existe forma de enviar por accidente el dato que no se editó.
/// </summary>
public abstract record SubscriptionChange
{
    private protected SubscriptionChange()
    {
    }

    /// <summary>Resultado esperado: la suscripción anterior con solo este dato cambiado.</summary>
    public abstract Subscription ApplyTo(Subscription current);
}

public sealed record QuotaChange(StorageQuota NewQuota) : SubscriptionChange
{
    public override Subscription ApplyTo(Subscription current) => current with { StorageBytes = NewQuota.Bytes };
}

public sealed record ExpiryChange(ExpiryDate NewExpiry) : SubscriptionChange
{
    public override Subscription ApplyTo(Subscription current) =>
        current with { ExpiresAt = NewExpiry.Instant.ToUniversalTime() };
}
