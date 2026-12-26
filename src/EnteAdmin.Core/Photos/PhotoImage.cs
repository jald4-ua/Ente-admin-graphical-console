using EnteAdmin.Core.Presentation;

namespace EnteAdmin.Core.Photos;

public enum PhotoState
{
    Waiting,
    Loading,
    Ready,

    /// <summary>No se carga sola (vídeo o archivo muy grande) o falló.</summary>
    Unavailable,
}

/// <summary>Imagen compartida por todas las tarjetas que enseñan el mismo archivo.</summary>
public sealed class PhotoImage(string id) : ObservableObject
{
    private PhotoState _state = PhotoState.Waiting;
    private byte[]? _data;
    private string? _message;

    public string Id { get; } = id;

    public PhotoState State
    {
        get => _state;
        private set
        {
            if (Set(ref _state, value))
            {
                Raise(nameof(StatusText));
            }
        }
    }

    /// <summary>JPEG reducido, solo en memoria.</summary>
    public byte[]? Data
    {
        get => _data;
        private set => Set(ref _data, value);
    }

    public string? StatusText => State switch
    {
        PhotoState.Waiting => "En espera…",
        PhotoState.Loading => "Cargando…",
        PhotoState.Unavailable => _message,
        _ => null,
    };

    /// <summary>Lo que dijo la CLI al fallar, tal cual.</summary>
    public string? ErrorDetail { get; private set; }

    /// <summary>Cuántas tarjetas a la vista la están usando.</summary>
    internal int Viewers { get; set; }

    internal bool CanRetry { get; private set; }

    internal void Wait() => Change(PhotoState.Waiting, null, null);

    internal void Load() => Change(PhotoState.Loading, null, null);

    internal void Show(byte[] data) => Change(PhotoState.Ready, data, null);

    internal void Fail(string message, bool canRetry, string? errorDetail = null)
    {
        CanRetry = canRetry;
        Change(PhotoState.Unavailable, null, message);
        ErrorDetail = errorDetail;
        Raise(nameof(StatusText));
        Raise(nameof(ErrorDetail));
    }

    private void Change(PhotoState state, byte[]? data, string? message)
    {
        _message = message;
        ErrorDetail = null;
        Data = data;
        State = state;
    }
}
