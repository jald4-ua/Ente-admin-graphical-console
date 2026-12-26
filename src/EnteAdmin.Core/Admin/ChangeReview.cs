using EnteAdmin.Core.Domain;

namespace EnteAdmin.Core.Admin;

/// <summary>
/// Lo que la persona ve y aprueba: el estado leído del servidor, el cambio y el resultado esperado.
/// Solo se puede crear si el cambio es válido para ese usuario.
/// </summary>
public sealed record ChangeReview
{
    public UserDetails User { get; }

    public EmailAddress Email { get; }

    public Subscription Before { get; }

    public Subscription After { get; }

    public SubscriptionChange Change { get; }

    private ChangeReview(UserDetails user, EmailAddress email, Subscription before, SubscriptionChange change)
    {
        User = user;
        Email = email;
        Before = before;
        Change = change;
        After = change.ApplyTo(before);
    }

    /// <summary>Motivo por el que este usuario no se puede modificar, o nulo si se puede.</summary>
    public static string? WhyNotEditable(UserDetails user)
    {
        if (user.Subscription is not { } subscription)
        {
            return "La CLI no devolvió la suscripción de este usuario, así que no se puede modificar.";
        }

        if (!subscription.IsFree)
        {
            return $"Tiene el plan «{subscription.ProductId ?? "sin indicar"}». La CLI solo permite modificar el plan gratuito («{Subscription.FreeProductId}»).";
        }

        // Sin los dos valores no se podría enseñar el "antes" ni comprobar que el otro dato queda intacto.
        if (subscription.StorageBytes is null || subscription.ExpiresAt is null)
        {
            return "La CLI no indicó la cuota y el vencimiento actuales, así que no se puede revisar un cambio con seguridad.";
        }

        return EmailAddress.TryCreate(user.Email, out _, out _)
            ? null
            : "El correo devuelto por la CLI tiene un formato que esta app no acepta.";
    }

    public static bool TryCreate(
        UserDetails user,
        SubscriptionChange change,
        out ChangeReview? review,
        out string? error)
    {
        review = null;
        error = WhyNotEditable(user);
        if (error is not null)
        {
            return false;
        }

        EmailAddress.TryCreate(user.Email, out var email, out _);
        var candidate = new ChangeReview(user, email!, user.Subscription!, change);
        if (candidate.After == candidate.Before)
        {
            error = change is QuotaChange ? "Esa ya es la cuota actual." : "Ese ya es el vencimiento actual.";
            return false;
        }

        review = candidate;
        return true;
    }
}
