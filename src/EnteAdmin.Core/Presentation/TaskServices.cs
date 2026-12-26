using EnteAdmin.Core.Tasks;

namespace EnteAdmin.Core.Presentation;

public interface IConfirmationDialog
{
    /// <summary>Muestra el resumen de cuota o vencimiento y devuelve true solo si se pulsa el botón de aplicar.</summary>
    bool Confirm(ReviewViewModel review);

    /// <summary>Muestra el resumen de una acción y devuelve true solo si se pulsa el botón de aplicar.</summary>
    bool Confirm(Confirmation confirmation);
}

public interface IFilePicker
{
    string? PickFolder(string title);

    string? PickSaveFile(string title, string suggestedName);
}

/// <summary>Enseña una foto en grande, con sus vecinas.</summary>
public interface IPhotoViewer
{
    void Show(PhotoViewerViewModel viewer);
}

/// <summary>
/// La CLI bloquea la biblioteca local mientras la usa. En vez de dejar una segunda orden esperando sin explicación,
/// la app solo permite una tarea a la vez y dice cuál está en marcha. La carga de fotos en pantalla es trabajo de fondo:
/// se aparta en cuanto la persona lanza una tarea.
/// </summary>
public sealed class LibraryGate
{
    private CancellationTokenSource? _backgroundStop;
    private TaskCompletionSource _backgroundDone = new();
    private TaskCompletionSource _free = new();

    /// <summary>Tarea de la persona que está usando la biblioteca.</summary>
    public string? Holder { get; private set; }

    /// <summary>Reserva la biblioteca para una tarea. Devuelve false si ya la usa otra.</summary>
    public async Task<bool> EnterAsync(string holder)
    {
        if (Holder is not null)
        {
            return false;
        }

        // Se reserva antes de esperar para que el trabajo de fondo no vuelva a colarse.
        Holder = holder;
        _free = new TaskCompletionSource();
        if (_backgroundStop is { } stop)
        {
            var done = _backgroundDone.Task;
            await stop.CancelAsync();
            await done;
        }

        return true;
    }

    public void Leave()
    {
        Holder = null;
        _free.TrySetResult();
    }

    /// <summary>
    /// Entra cuando no haya ninguna tarea. Si tuvo que esperar devuelve false, para que quien llama compruebe si sigue
    /// teniendo algo que hacer. <paramref name="stop"/> se cancela cuando hay que dejar paso o abandonar la espera.
    /// </summary>
    internal async Task<bool> EnterBackgroundAsync(CancellationTokenSource stop)
    {
        if (Holder is not null)
        {
            await _free.Task.WaitAsync(stop.Token).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
            return false;
        }

        _backgroundStop = stop;
        _backgroundDone = new TaskCompletionSource();
        return true;
    }

    internal void LeaveBackground()
    {
        _backgroundStop = null;
        _backgroundDone.TrySetResult();
    }
}
