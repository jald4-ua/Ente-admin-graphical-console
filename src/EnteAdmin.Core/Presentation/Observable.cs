using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace EnteAdmin.Core.Presentation;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        Raise(name);
        return true;
    }

    protected void Raise([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>Comando asíncrono que no se puede lanzar dos veces a la vez.</summary>
public sealed class AsyncCommand(Func<Task> execute, Func<bool>? canExecute = null) : ICommand
{
    private bool _isRunning;

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter = null) => !_isRunning && (canExecute?.Invoke() ?? true);

    // async void es obligado por ICommand; una excepción llega al manejador global de la app, que la muestra.
    public async void Execute(object? parameter) => await ExecuteAsync();

    public async Task ExecuteAsync()
    {
        if (!CanExecute())
        {
            return;
        }

        _isRunning = true;
        NotifyCanExecuteChanged();
        try
        {
            await execute();
        }
        finally
        {
            _isRunning = false;
            NotifyCanExecuteChanged();
        }
    }

    public void NotifyCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

internal static class TaskExtensions
{
    /// <summary>
    /// Lanza sin esperar una tarea iniciada desde una propiedad. Si falla, el error llega al manejador global, que lo enseña.
    /// </summary>
    public static async void Surface(this Task task) => await task;
}
