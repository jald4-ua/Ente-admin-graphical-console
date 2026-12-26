using EnteAdmin.Core.Admin;
using EnteAdmin.Core.Domain;

namespace EnteAdmin.Core.Presentation;

/// <summary>Detalle de un usuario y los dos formularios, independientes entre sí.</summary>
public sealed class UserDetailViewModel : ObservableObject
{
    public const string NotProvided = "La CLI no lo indica";

    private readonly TimeZoneInfo _zone;
    private readonly TimeProvider _clock;
    private readonly bool _supportsCommands;
    private readonly string? _ownUserId;
    private string? _usage;
    private string _quotaAmount = string.Empty;
    private StorageUnit _quotaUnit = StorageUnit.GB;
    private string? _quotaError;
    private string _expiryText = string.Empty;
    private string? _expiryError;

    public UserDetailViewModel(
        UserDetails user,
        TimeZoneInfo zone,
        TimeProvider clock,
        bool supportsCommands,
        string? ownUserId,
        Func<SubscriptionChange, Task> review,
        Func<UserAction, Task> perform,
        Func<bool> canReview)
    {
        User = user;
        _zone = zone;
        _clock = clock;
        _supportsCommands = supportsCommands;
        _ownUserId = ownUserId;
        ReviewQuotaCommand = new AsyncCommand(
            () => ValidateQuota() is { } change ? review(change) : Task.CompletedTask,
            () => CanEdit && canReview());
        ReviewExpiryCommand = new AsyncCommand(
            () => ValidateExpiry() is { } change ? review(change) : Task.CompletedTask,
            () => CanEdit && canReview());
        DisableTotpCommand = new AsyncCommand(() => perform(UserAction.DisableTotp), canReview);
        RemovePasskeysCommand = new AsyncCommand(() => perform(UserAction.RemovePasskeys), canReview);
        DeleteCommand = new AsyncCommand(() => perform(UserAction.Delete), () => DeleteBlockedReason is null && canReview());
    }

    public UserDetails User { get; }

    public string Email => User.Email;

    public string Id => User.Id;

    public string Created => User.CreatedAt is { } created ? SpanishFormat.DateAndTime(created, _zone) : NotProvided;

    public string Plan => User.Subscription?.ProductId switch
    {
        null => NotProvided,
        Subscription.FreeProductId => "Gratuito (free)",
        var other => other,
    };

    public string Quota => User.Subscription?.StorageBytes is { } bytes ? StorageQuota.Format(bytes) : NotProvided;

    public string? QuotaBytes => User.Subscription?.StorageBytes is { } bytes ? StorageQuota.FormatBytes(bytes) : null;

    public string Expiry => User.Subscription?.ExpiresAt is { } expires ? SpanishFormat.DateAndTime(expires, _zone) : NotProvided;

    /// <summary>Es la cuenta con la que la app administra el servidor.</summary>
    public bool IsOwnAccount => _ownUserId is not null && User.Id == _ownUserId;

    /// <summary>Espacio usado. Solo existe para la cuenta propia.</summary>
    public string? Usage
    {
        get => _usage;
        set => Set(ref _usage, value);
    }

    public long? UsedBytes { get; set; }

    public string? DeleteBlockedReason => _ownUserId is null
        ? "No se puede comprobar si es tu propia cuenta. Revisa la pantalla Estado."
        : IsOwnAccount
            ? "Es la cuenta con la que administras el servidor, así que la app no permite eliminarla."
            : null;

    public bool IsExpired => User.Subscription?.ExpiresAt is { } expires && expires <= _clock.GetUtcNow();

    public string? BlockedReason => _supportsCommands
        ? ChangeReview.WhyNotEditable(User)
        : "La versión instalada de la CLI no tiene las opciones necesarias. Revisa la pantalla Estado.";

    public bool CanEdit => BlockedReason is null;

    public IReadOnlyList<StorageUnit> Units { get; } = Enum.GetValues<StorageUnit>();

    public string QuotaAmount
    {
        get => _quotaAmount;
        set
        {
            if (Set(ref _quotaAmount, value))
            {
                QuotaError = null;
            }
        }
    }

    public StorageUnit QuotaUnit
    {
        get => _quotaUnit;
        set
        {
            if (Set(ref _quotaUnit, value))
            {
                QuotaError = null;
            }
        }
    }

    public string? QuotaError
    {
        get => _quotaError;
        private set => Set(ref _quotaError, value);
    }

    /// <summary>Texto con formato día/mes/año.</summary>
    public string ExpiryText
    {
        get => _expiryText;
        set
        {
            if (Set(ref _expiryText, value))
            {
                ExpiryError = null;
            }
        }
    }

    public string? ExpiryError
    {
        get => _expiryError;
        private set => Set(ref _expiryError, value);
    }

    public AsyncCommand ReviewQuotaCommand { get; }

    public AsyncCommand ReviewExpiryCommand { get; }

    public AsyncCommand DisableTotpCommand { get; }

    public AsyncCommand RemovePasskeysCommand { get; }

    public AsyncCommand DeleteCommand { get; }

    public void NotifyCommands()
    {
        DisableTotpCommand.NotifyCanExecuteChanged();
        RemovePasskeysCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
        ReviewQuotaCommand.NotifyCanExecuteChanged();
        ReviewExpiryCommand.NotifyCanExecuteChanged();
    }

    private QuotaChange? ValidateQuota()
    {
        if (!StorageQuota.TryCreate(QuotaAmount, QuotaUnit, out var quota, out var error))
        {
            QuotaError = error;
            return null;
        }

        var change = new QuotaChange(quota);
        ChangeReview.TryCreate(User, change, out _, out var reason);
        QuotaError = reason;
        return reason is null ? change : null;
    }

    private ExpiryChange? ValidateExpiry()
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(_clock.GetUtcNow(), _zone).DateTime);
        if (!ExpiryDate.TryCreate(ExpiryText, today, _zone, out var expiry, out var error))
        {
            ExpiryError = error;
            return null;
        }

        var change = new ExpiryChange(expiry);
        ChangeReview.TryCreate(User, change, out _, out var reason);
        ExpiryError = reason;
        return reason is null ? change : null;
    }
}
