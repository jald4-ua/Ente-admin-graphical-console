using EnteAdmin.Core.Tasks;

namespace EnteAdmin.Core.Presentation;

/// <summary>Una pantalla con su lista de tareas y la tarea abierta.</summary>
public sealed class SectionViewModel : ObservableObject
{
    private TaskViewModel? _current;

    public SectionViewModel(string title, IReadOnlyList<TaskViewModel> tasks)
    {
        Title = title;
        Tasks = tasks;
        ListedTasks = [.. tasks.Where(task => task.IsListed)];
    }

    public string Title { get; }

    public IReadOnlyList<TaskViewModel> Tasks { get; }

    public IReadOnlyList<TaskViewModel> ListedTasks { get; }

    /// <summary>Con una sola tarea no hace falta la lista de la izquierda.</summary>
    public bool HasList => ListedTasks.Count > 1;

    public TaskViewModel? Current
    {
        get => _current;
        private set
        {
            if (Set(ref _current, value))
            {
                Raise(nameof(SelectedInList));
            }
        }
    }

    /// <summary>Una tarea secundaria mantiene marcada en la lista la tarea de la que viene.</summary>
    public TaskViewModel? SelectedInList
    {
        get => Current is { ParentId: { } parent } ? Tasks.First(task => task.Id == parent) : Current;
        set
        {
            if (value is not null && value != SelectedInList)
            {
                OpenAsync(value).Surface();
            }
        }
    }

    public Task OpenAsync(TaskViewModel task, IReadOnlyDictionary<string, string>? prefill = null)
    {
        Current = task;
        return task.OpenAsync(prefill);
    }

    /// <summary>Al entrar en la pantalla por primera vez se abre la primera tarea.</summary>
    public Task ActivateAsync() => Current is null ? OpenAsync(ListedTasks[0]) : Task.CompletedTask;
}
