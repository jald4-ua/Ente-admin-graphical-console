using EnteAdmin.Core.Tasks;

namespace EnteAdmin.Core.Presentation;

/// <summary>Opción del menú lateral. <paramref name="Content"/> es el modelo de la pantalla.</summary>
public sealed record NavigationItem(string Label, object Content);

public enum ClosingAdvice
{
    Close,

    /// <summary>Hay algo en marcha que se puede detener: conviene preguntar.</summary>
    AskToStop,

    /// <summary>Solo se están cargando fotos para verlas: se detiene sin preguntar.</summary>
    StopQuietly,

    /// <summary>Se está modificando algo: hay que esperar.</summary>
    Wait,
}

public sealed class MainViewModel : ObservableObject
{
    private static readonly (TaskSection Section, string Label)[] SectionLabels =
    [
        (TaskSection.Account, "Mi cuenta"),
        (TaskSection.Photos, "Fotos"),
        (TaskSection.Backups, "Copias"),
        (TaskSection.Codes, "Códigos 2FA"),
        (TaskSection.Tools, "Herramientas"),
    ];

    private readonly IReadOnlyList<TaskViewModel> _tasks;
    private readonly TaskHost _host;
    private NavigationItem _selected;

    public MainViewModel(StatusViewModel status, UsersViewModel users, TaskHost host)
    {
        Status = status;
        Users = users;
        _host = host;
        host.OpenTask = OpenTask;
        var definitions = TaskCatalog.Create(host.Context);
        var models = definitions.Select(definition => (definition.Section, Model: new TaskViewModel(definition, host))).ToList();
        _tasks = [.. models.Select(item => item.Model)];
        Items =
        [
            new("Estado", status),
            new("Usuarios", users),
            .. SectionLabels.Select(entry => new NavigationItem(
                entry.Label,
                new SectionViewModel(
                    entry.Label,
                    [.. models.Where(item => item.Section == entry.Section).Select(item => item.Model)]))),
        ];
        _selected = Items[0];
    }

    public StatusViewModel Status { get; }

    public UsersViewModel Users { get; }

    public IReadOnlyList<NavigationItem> Items { get; }

    public NavigationItem Selected
    {
        get => _selected;
        set
        {
            if (value is null || !Set(ref _selected, value))
            {
                return;
            }

            if (value.Content is SectionViewModel section)
            {
                section.ActivateAsync().Surface();
            }
        }
    }

    public ClosingAdvice Closing =>
        Users.IsApplying || _tasks.Any(task => task.IsWriting) ? ClosingAdvice.Wait
        : _tasks.Any(task => task.IsRunning) ? ClosingAdvice.AskToStop
        : _host.Photos.IsWorking ? ClosingAdvice.StopQuietly
        : ClosingAdvice.Close;

    /// <summary>Al arrancar solo se consulta la CLI de este equipo; no se contacta con el servidor.</summary>
    public async Task InitializeAsync()
    {
        _host.Photos.DeleteAbandonedFiles();
        await Status.RefreshCommand.ExecuteAsync();
        if (Users.EmailQuery.Length == 0 && Status.AccountEmail is { } email)
        {
            Users.EmailQuery = email;
        }
    }

    /// <summary>Detiene lo que esté en marcha y espera a que la CLI termine, para no dejar procesos sueltos.</summary>
    public async Task StopEverythingAsync()
    {
        var running = _tasks.Where(task => task.CanStop).ToList();
        foreach (var task in running)
        {
            await task.StopCommand.ExecuteAsync();
        }

        while (running.Any(task => task.IsRunning))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50));
        }

        await _host.Photos.StopAsync();
    }

    private void OpenTask(string id, IReadOnlyDictionary<string, string> prefill)
    {
        var item = Items.First(candidate => candidate.Content is SectionViewModel section && section.Tasks.Any(task => task.Id == id));
        var target = (SectionViewModel)item.Content;
        var opening = target.OpenAsync(target.Tasks.First(task => task.Id == id), prefill);
        Selected = item;
        opening.Surface();
    }
}
