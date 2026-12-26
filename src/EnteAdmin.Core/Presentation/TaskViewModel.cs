using System.Text.Json;
using EnteAdmin.Core.Cli;
using EnteAdmin.Core.Photos;
using EnteAdmin.Core.Tasks;

namespace EnteAdmin.Core.Presentation;

/// <summary>Columnas de la tabla y si lleva casillas. Viaja en un solo objeto para que la vista nunca mezcle dos tareas.</summary>
public sealed record TableLayout(IReadOnlyList<ResultColumn> Columns, bool HasChecks);

public sealed class ResultRowViewModel(ResultRow row, Action selectionChanged) : ObservableObject
{
    private bool _isChecked;

    public ResultRow Row { get; } = row;

    public IReadOnlyList<string> Cells => Row.Cells;

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (Set(ref _isChecked, value))
            {
                selectionChanged();
            }
        }
    }
}

public sealed class ResultActionViewModel(ResultAction action, AsyncCommand command) : ObservableObject
{
    private string? _reason;

    public string Label => action.Label;

    public bool IsDestructive => action.IsDestructive;

    public AsyncCommand Command => command;

    internal ResultAction Action => action;

    /// <summary>Por qué no se puede usar ahora.</summary>
    public string? Reason
    {
        get => _reason;
        internal set => Set(ref _reason, value);
    }
}

/// <summary>Lo que las tareas comparten entre sí y con el resto de la app.</summary>
public sealed record TaskHost(
    CliClient Client,
    ICliWindow Window,
    IConfirmationDialog Dialog,
    IFilePicker Picker,
    TaskContext Context,
    LibraryGate Library,
    PhotoLoader Photos,
    IPhotoViewer Viewer,
    Func<Task> AccountsChanged)
{
    /// <summary>Abre otra tarea con algunos datos ya puestos. Lo asigna la ventana principal.</summary>
    public Action<string, IReadOnlyDictionary<string, string>> OpenTask { get; set; } = (_, _) => { };
}

public sealed class TaskViewModel : ObservableObject
{
    private readonly TaskDefinition _definition;
    private readonly TaskHost _host;
    private CancellationTokenSource? _stop;
    private TaskValues _lastValues = TaskValues.Empty;
    private bool _hasOpened;
    private bool _isRunning;
    private bool _isWriting;
    private bool _needsLogin;
    private string? _progressText;
    private double? _progressFraction;
    private Notice? _notice;
    private TaskResult? _result;
    private IReadOnlyList<ResultRowViewModel> _rows = [];
    private IReadOnlyList<ResultActionViewModel> _actions = [];
    private ResultRowViewModel? _selectedRow;
    private bool _areAllChecked;
    private bool _isUpdatingChecks;
    private string? _tableSummary;
    private IReadOnlyList<PhotoCardViewModel> _cards = [];
    private IReadOnlyList<object> _gallery = [];
    private bool _showsPhotos = true;

    public TaskViewModel(TaskDefinition definition, TaskHost host)
    {
        _definition = definition;
        _host = host;
        Fields = [.. definition.Fields.Where(field => !field.IsAdvanced).Select(field => new FieldViewModel(field, host.Picker))];
        AdvancedFields = [.. definition.Fields.Where(field => field.IsAdvanced).Select(field => new FieldViewModel(field, host.Picker))];
        RunCommand = new AsyncCommand(RunAsync, () => !IsRunning);
        LoginCommand = new AsyncCommand(LoginAsync, () => !IsRunning);
        StopCommand = new AsyncCommand(StopAsync, () => IsRunning && !IsWriting && _stop is { IsCancellationRequested: false });
        BackCommand = new AsyncCommand(() =>
        {
            _host.OpenTask(ParentId!, new Dictionary<string, string>());
            return Task.CompletedTask;
        });
    }

    public string Id => _definition.Id;

    public string Title => _definition.Title;

    public string Description => _definition.Description;

    public string RunLabel => _definition.RunLabel;

    public string? ParentId => _definition.ParentId;

    public bool IsListed => ParentId is null;

    public IReadOnlyList<FieldViewModel> Fields { get; }

    public IReadOnlyList<FieldViewModel> AdvancedFields { get; }

    public bool HasAdvancedFields => AdvancedFields.Count > 0;

    public AsyncCommand RunCommand { get; }

    public AsyncCommand StopCommand { get; }

    public AsyncCommand LoginCommand { get; }

    public AsyncCommand BackCommand { get; }

    public string LoginLabel => $"Iniciar sesión en {_definition.App.DisplayName()}";

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (Set(ref _isRunning, value))
            {
                Raise(nameof(CanStop));
                NotifyCommands();
            }
        }
    }

    /// <summary>Se está modificando algo: no se puede detener ni cerrar la app hasta saber cómo termina.</summary>
    public bool IsWriting
    {
        get => _isWriting;
        private set
        {
            if (Set(ref _isWriting, value))
            {
                Raise(nameof(CanStop));
                NotifyCommands();
            }
        }
    }

    public bool CanStop => IsRunning && !IsWriting && _definition.CanStop;

    public bool NeedsLogin
    {
        get => _needsLogin;
        private set => Set(ref _needsLogin, value);
    }

    public string? ProgressText
    {
        get => _progressText;
        private set => Set(ref _progressText, value);
    }

    public double? ProgressFraction
    {
        get => _progressFraction;
        private set
        {
            if (Set(ref _progressFraction, value))
            {
                Raise(nameof(IsProgressUnknown));
                Raise(nameof(ProgressPercent));
            }
        }
    }

    public bool IsProgressUnknown => ProgressFraction is null;

    public double ProgressPercent => (ProgressFraction ?? 0) * 100;

    public Notice? Notice
    {
        get => _notice;
        private set => Set(ref _notice, value);
    }

    public TaskResult? Result
    {
        get => _result;
        private set
        {
            if (Set(ref _result, value))
            {
                Raise(nameof(HasTable));
                Raise(nameof(ShowsTable));
                Raise(nameof(ShowsGallery));
                Raise(nameof(HasPhotos));
                Raise(nameof(HasFacts));
                Raise(nameof(UsesChecks));
                Raise(nameof(Layout));
            }
        }
    }

    public bool HasTable => Result?.Table is { Rows.Count: > 0 };

    /// <summary>El resultado se puede ver como fotos o como lista.</summary>
    public bool HasPhotos => HasTable && Result!.Table!.Rows.Any(row => row.Photos.Count > 0);

    public bool ShowsPhotos
    {
        get => _showsPhotos;
        set
        {
            if (Set(ref _showsPhotos, value))
            {
                Raise(nameof(ShowsList));
                Raise(nameof(ShowsTable));
                Raise(nameof(ShowsGallery));
            }
        }
    }

    public bool ShowsList
    {
        get => !ShowsPhotos;
        set => ShowsPhotos = !value;
    }

    public bool ShowsGallery => HasPhotos && ShowsPhotos;

    public bool ShowsTable => HasTable && !ShowsGallery;

    /// <summary>Títulos y líneas de fotos, en el orden en que se enseñan.</summary>
    public IReadOnlyList<object> Gallery
    {
        get => _gallery;
        private set => Set(ref _gallery, value);
    }

    public PhotoLoader Photos => _host.Photos;

    public bool HasFacts => Result is { Facts.Count: > 0 };

    /// <summary>La tabla lleva casillas porque alguna acción admite varias filas.</summary>
    public bool UsesChecks => HasTable && _definition.Actions.Any(action => action.Selection == SelectionNeed.Many);

    public TableLayout? Layout => Result?.Table is { } table ? new TableLayout(table.Columns, UsesChecks) : null;

    public string? TableSummary
    {
        get => _tableSummary;
        private set => Set(ref _tableSummary, value);
    }

    public IReadOnlyList<ResultRowViewModel> Rows
    {
        get => _rows;
        private set => Set(ref _rows, value);
    }

    public ResultRowViewModel? SelectedRow
    {
        get => _selectedRow;
        set
        {
            if (Set(ref _selectedRow, value))
            {
                foreach (var card in _cards)
                {
                    card.IsSelected = card.Row == value;
                }

                UpdateActions();
            }
        }
    }

    public bool AreAllChecked
    {
        get => _areAllChecked;
        set
        {
            if (!Set(ref _areAllChecked, value))
            {
                return;
            }

            _isUpdatingChecks = true;
            foreach (var row in Rows)
            {
                row.IsChecked = value;
            }

            _isUpdatingChecks = false;
            UpdateActions();
        }
    }

    public IReadOnlyList<ResultActionViewModel> Actions
    {
        get => _actions;
        private set => Set(ref _actions, value);
    }

    /// <summary>Se llama al mostrar la tarea. Con datos nuevos se limpia el formulario y, si están completos, se lanza.</summary>
    public async Task OpenAsync(IReadOnlyDictionary<string, string>? prefill = null)
    {
        if (IsRunning)
        {
            return;
        }

        if (prefill is { Count: > 0 })
        {
            foreach (var field in Fields.Concat(AdvancedFields))
            {
                field.Reset();
                if (prefill.TryGetValue(field.Spec.Key, out var value))
                {
                    field.Fill(value);
                }
            }

            ClearResult();
            Notice = null;
            _hasOpened = true;
            if (IsPlainQuery && _definition.Fields.Where(field => field.IsRequired).All(field => prefill.ContainsKey(field.Key)))
            {
                await RunCommand.ExecuteAsync();
            }

            return;
        }

        if (_definition.RunsOnOpen && !_hasOpened)
        {
            _hasOpened = true;
            await RunCommand.ExecuteAsync();
        }
    }

    // Lo único que se lanza sin pulsar un botón son consultas, y nunca una descarga a disco.
    private bool IsPlainQuery =>
        _definition.Operation is AppOperation { Confirm: null } && _definition.Fields.All(spec => spec.Kind != FieldKind.SaveFile);

    private async Task RunAsync()
    {
        var collected = new Dictionary<string, string>();
        var isValid = true;
        foreach (var field in Fields.Concat(AdvancedFields))
        {
            isValid &= field.Collect(collected);
        }

        if (!isValid)
        {
            ClearResult();
            Notice = AdvancedFields.Any(field => field.Error is not null)
                ? new Notice(NoticeLevel.Warning, "Revisa los datos marcados en «Más opciones»")
                : null;
            return;
        }

        _lastValues = new TaskValues(collected);
        await PerformAsync(_definition.Operation, []);
    }

    /// <summary>Punto único de ejecución de la tarea y de sus acciones.</summary>
    private async Task<bool> PerformAsync(TaskOperation operation, IReadOnlyList<ResultRow> rows, bool isAction = false)
    {
        Notice = null;
        NeedsLogin = false;

        // Se marca antes de entrar porque la carga de fotos puede tardar un momento en apartarse.
        IsRunning = true;
        if (_definition.UsesLibrary && !await _host.Library.EnterAsync(Title))
        {
            IsRunning = false;
            Notice = new Notice(
                NoticeLevel.Warning,
                "Hay otra tarea usando tus fotos",
                $"Espera a que termine «{_host.Library.Holder}» o detenla. La CLI solo permite una a la vez.");
            return false;
        }

        _stop = new CancellationTokenSource();
        NotifyCommands();
        try
        {
            return operation switch
            {
                WindowOperation window => await PerformInWindowAsync(window, rows),
                AppOperation app => await PerformInAppAsync(app, rows, isAction),
                _ => throw new InvalidOperationException("Tipo de operación desconocido."),
            };
        }
        catch (OperationCanceledException)
        {
            Notice = new Notice(NoticeLevel.Info, "Detenido", "No se ha perdido nada. Puedes volver a lanzarlo cuando quieras.");
            return false;
        }
        catch (CliFailureException exception)
        {
            NeedsLogin = exception.Failure.RequiresLogin;
            Notice = Notice.FromFailure(exception.Failure);
            return false;
        }
        finally
        {
            _stop.Dispose();
            _stop = null;
            if (_definition.UsesLibrary)
            {
                _host.Library.Leave();
            }

            IsWriting = false;
            IsRunning = false;
            ProgressText = null;
            ProgressFraction = null;
        }
    }

    private async Task<bool> PerformInWindowAsync(WindowOperation operation, IReadOnlyList<ResultRow> rows)
    {
        var arguments = operation.Build(_host.Context, _lastValues, rows);
        if (operation.Confirm is { } confirm
            && !_host.Dialog.Confirm(confirm(_host.Context, _lastValues, rows) with { CommandText = new CliCommand(arguments).DisplayText }))
        {
            Notice = Cancelled;
            return false;
        }

        ProgressText = "Continúa en la ventana de la CLI…";
        int exitCode;
        try
        {
            exitCode = await _host.Window.RunAsync(arguments, operation.Closing);
        }
        catch (CliStartException exception)
        {
            Notice = new Notice(
                NoticeLevel.Error,
                "No se pudo abrir la ventana de la CLI",
                $"{exception.Message} {exception.InnerException?.Message}".Trim());
            return false;
        }

        if (exitCode != 0)
        {
            Notice = new Notice(
                NoticeLevel.Warning,
                "La CLI no lo completó",
                $"Terminó con el código {exitCode}. El motivo aparecía en su ventana.");
        }
        else
        {
            Notice = new Notice(NoticeLevel.Success, operation.DoneMessage);
        }

        if (operation.AffectsAccounts)
        {
            await _host.AccountsChanged();
        }

        return exitCode == 0;
    }

    private async Task<bool> PerformInAppAsync(AppOperation operation, IReadOnlyList<ResultRow> rows, bool isAction)
    {
        var command = operation.Build(_host.Context, _lastValues, rows);
        CliAnswer<JsonElement>? preview = null;
        if (operation.Confirm is { } confirm)
        {
            var confirmation = confirm(_host.Context, _lastValues, rows) with { CommandText = command.DisplayText };
            if (operation.BuildPreview is { } buildPreview)
            {
                ProgressText = "Calculando qué cambiaría…";
                preview = await _host.Client.SendAsync(
                    buildPreview(_host.Context, _lastValues, rows),
                    CliResponseParser.ParseObject,
                    progress: null,
                    _stop!.Token);
                confirmation = confirmation with
                {
                    Details = [.. confirmation.Details, .. operation.DescribePreview?.Invoke(preview.Value) ?? []],
                };
            }

            if (!_host.Dialog.Confirm(confirmation))
            {
                Notice = Cancelled;
                return false;
            }

            // La copia de fotos pide confirmación pero se puede detener: no modifica nada en el servidor.
            IsWriting = !_definition.CanStop || isAction;
        }

        ProgressText = "Trabajando…";
        return isAction
            ? await ApplyActionAsync(operation, command, preview)
            : await LoadResultAsync(command, operation);
    }

    private async Task<bool> LoadResultAsync(CliCommand command, AppOperation operation)
    {
        ClearResult();
        var isTruncated = false;
        var progress = new Progress<string>(line =>
        {
            isTruncated |= CliNotices.IsTruncated(line);
            Report(line);
        });

        CliAnswer<JsonElement>? answer;
        CliFailure? failure = null;
        if (_definition.AllowsPartialResult)
        {
            (answer, failure) = await _host.Client.SendAllowingPartialAsync(command, JsonFields.ParseRoot, progress, _stop!.Token);
        }
        else
        {
            answer = await _host.Client.SendAsync(command, JsonFields.ParseRoot, progress, IsWriting ? CancellationToken.None : _stop!.Token);
        }

        if (answer is null)
        {
            throw new CliFailureException(failure!);
        }

        Present(answer.Value);
        if (Result?.Table is { } table)
        {
            TableSummary = isTruncated ? $"{table.Summary} (hay más: usa filtros para acotar)" : table.Summary;
        }

        if (failure is not null)
        {
            NeedsLogin = failure.RequiresLogin;
            Notice = Notice.FromFailure(failure, "Terminó con problemas. Lo que ves abajo está incompleto");
        }
        else if (answer.Warnings.Length > 0)
        {
            Notice = new Notice(NoticeLevel.Warning, "Terminado, con avisos de la CLI", null, answer.Warnings);
        }
        else if (operation.DescribeSuccess is { } describe)
        {
            Notice = new Notice(NoticeLevel.Success, describe(answer.Value));
        }

        if (operation.AffectsAccounts)
        {
            await _host.AccountsChanged();
        }

        return failure is null;
    }

    private async Task<bool> ApplyActionAsync(AppOperation operation, CliCommand command, CliAnswer<JsonElement>? preview)
    {
        Notice notice;
        var succeeded = false;
        try
        {
            var answer = await _host.Client.SendAsync(command, CliResponseParser.ParseObject, new Progress<string>(Report));
            succeeded = true;
            notice = MatchesPreview(operation, preview, answer.Value)
                ? new Notice(NoticeLevel.Success, operation.DescribeSuccess?.Invoke(answer.Value) ?? "Hecho.", null, NewWarnings(answer, preview))
                : new Notice(NoticeLevel.Warning, "Hecho, pero no coincide con lo que revisaste", "Tus datos cambiaron entre la revisión y el cambio. Comprueba el resultado.");
        }
        catch (CliFailureException exception)
        {
            NeedsLogin = exception.Failure.RequiresLogin;
            notice = new Notice(
                NoticeLevel.Error,
                "La CLI no confirmó el cambio",
                $"{exception.Failure.Message} Antes de repetirlo, vuelve a consultar para ver cómo ha quedado.",
                exception.Failure.TechnicalDetail);
        }

        if (operation.AffectsAccounts)
        {
            await _host.AccountsChanged();
        }

        if (succeeded)
        {
            await ReloadAsync();
        }

        // Va al final para que recargar la consulta no borre el resultado de la acción.
        Notice = notice;
        return succeeded;
    }

    private static bool MatchesPreview(AppOperation operation, CliAnswer<JsonElement>? preview, JsonElement actual) =>
        preview is null
        || operation.Fingerprint is not { } fingerprint
        || fingerprint(preview.Value).Order(StringComparer.Ordinal).SequenceEqual(fingerprint(actual).Order(StringComparer.Ordinal));

    /// <summary>La CLI repite al aplicar lo que ya dijo en el ensayo. Solo se enseña lo que no estaba allí.</summary>
    private static string? NewWarnings(CliAnswer<JsonElement> answer, CliAnswer<JsonElement>? preview)
    {
        var known = preview?.Warnings.Split('\n') ?? [];
        var fresh = answer.Warnings.Split('\n').Where(line => line.Length > 0 && !known.Contains(line)).ToList();
        return fresh.Count == 0 ? null : string.Join('\n', fresh);
    }

    private async Task ReloadAsync()
    {
        if (_definition.Operation is not AppOperation { Confirm: null } query)
        {
            return;
        }

        try
        {
            ProgressText = "Actualizando…";
            await LoadResultAsync(query.Build(_host.Context, _lastValues, []), query);
        }
        catch (CliFailureException)
        {
            // El cambio ya está hecho y se informa de él. Sin lista actualizada no se enseña la antigua.
            ClearResult();
        }
    }

    private void Present(JsonElement json)
    {
        TaskResult result;
        try
        {
            result = (_definition.Present?.Invoke(json) ?? new TaskResult()) with { Source = json };
        }
        catch (CliFormatException exception)
        {
            throw new CliFailureException(CliFailureClassifier.Create(CliFailureKind.UnexpectedOutput, exception.Message));
        }

        TableSummary = result.Table?.Summary;
        Rows = [.. (result.Table?.Rows ?? []).Select(row => new ResultRowViewModel(row, OnCheckChanged))];
        BuildGallery(_definition.Actions.Any(action => action.Selection == SelectionNeed.Many));
        Result = result;
        Actions =
        [
            .. _definition.Actions
                .Where(action => action.IsVisible?.Invoke(json) ?? true)
                .Where(action => action.Selection == SelectionNeed.None || Rows.Count > 0)
                .Select(action =>
                {
                    ResultActionViewModel? model = null;
                    model = new ResultActionViewModel(action, new AsyncCommand(() => PerformActionAsync(action), () => !IsRunning && CanUse(model!)));
                    return model;
                }),
        ];
        UpdateActions();
    }

    private void BuildGallery(bool hasChecks)
    {
        var cards = new List<PhotoCardViewModel>();
        var items = new List<object>();
        foreach (var section in Sections(hasChecks))
        {
            var first = section[0];
            if (first.Row.Group is { } title)
            {
                items.Add(new GalleryHeader(title, hasChecks ? first : null));
            }

            var sectionCards = section
                .SelectMany(row => row.Row.Photos.Select(photo => new PhotoCardViewModel(
                    photo, _host.Photos.Get(photo), row, row.Row.Group, SelectCard, EnlargeCard)))
                .ToList();
            cards.AddRange(sectionCards);
            items.AddRange(sectionCards.Chunk(GalleryLine.CardsPerLine).Select(line => new GalleryLine(line)));
        }

        _cards = cards;
        Gallery = items;
    }

    /// <summary>Con casillas cada fila es su propio grupo; sin ellas se juntan las filas seguidas del mismo grupo.</summary>
    private IEnumerable<List<ResultRowViewModel>> Sections(bool isRowPerSection)
    {
        List<ResultRowViewModel> section = [];
        foreach (var row in Rows)
        {
            if (section.Count > 0 && (isRowPerSection || section[^1].Row.Group != row.Row.Group))
            {
                yield return section;
                section = [];
            }

            section.Add(row);
        }

        if (section.Count > 0)
        {
            yield return section;
        }
    }

    private void SelectCard(PhotoCardViewModel card) => SelectedRow = card.Row;

    private void EnlargeCard(PhotoCardViewModel card)
    {
        if (card.CanEnlarge)
        {
            _host.Viewer.Show(new PhotoViewerViewModel(_cards, card, _host.Photos));
        }
    }

    private async Task PerformActionAsync(ResultAction action)
    {
        var rows = RowsFor(action);
        if (action.OpensTask is { } taskId)
        {
            var source = rows.Count > 0 ? rows[0].Source : Result!.Source;
            _host.OpenTask(taskId, action.Prefill?.Invoke(source) ?? new Dictionary<string, string>());
            return;
        }

        var succeeded = await PerformAsync(action.Operation!, rows, isAction: true);
        if (succeeded && action.Operation is WindowOperation && _definition.RunsOnOpen)
        {
            var notice = Notice;
            await PerformAsync(_definition.Operation, []);
            Notice = Notice is { Level: NoticeLevel.Error } ? Notice : notice;
        }
    }

    private IReadOnlyList<ResultRow> RowsFor(ResultAction action) => action.Selection switch
    {
        SelectionNeed.One => SelectedRow is { } selected ? [selected.Row] : [],
        SelectionNeed.Many => [.. Rows.Where(row => row.IsChecked).Select(row => row.Row)],
        _ => [],
    };

    private static bool CanUse(ResultActionViewModel model) => model.Reason is null;

    private void OnCheckChanged()
    {
        if (_isUpdatingChecks)
        {
            return;
        }

        _areAllChecked = Rows.Count > 0 && Rows.All(row => row.IsChecked);
        Raise(nameof(AreAllChecked));
        UpdateActions();
    }

    private void UpdateActions()
    {
        foreach (var model in Actions)
        {
            var rows = RowsFor(model.Action);
            model.Reason = model.Action.Selection switch
            {
                SelectionNeed.One when rows.Count == 0 => "Elige una fila de la tabla.",
                SelectionNeed.Many when rows.Count == 0 => "Marca al menos una casilla.",
                SelectionNeed.One => model.Action.WhyNot?.Invoke(_host.Context, rows[0]),
                _ => null,
            };
            model.Command.NotifyCanExecuteChanged();
        }
    }

    private void ClearResult()
    {
        Actions = [];
        SelectedRow = null;
        Rows = [];
        _cards = [];
        Gallery = [];
        _areAllChecked = false;
        Raise(nameof(AreAllChecked));
        TableSummary = null;
        Result = null;
    }

    private void Report(string line)
    {
        if (IsRunning && CliNotices.ParseProgress(line) is { } progress)
        {
            ProgressText = progress.Text;
            ProgressFraction = progress.Fraction;
        }
    }

    private async Task StopAsync()
    {
        ProgressText = "Deteniendo…";
        await _stop!.CancelAsync();
    }

    private async Task LoginAsync()
    {
        IsRunning = true;
        ProgressText = "Completa el inicio de sesión en la ventana de la CLI…";
        var exitCode = -1;
        try
        {
            exitCode = await _host.Window.RunAsync(_host.Context.Arguments.Login(_definition.App), WindowClosing.WhenSuccessful);
        }
        catch (CliStartException exception)
        {
            Notice = new Notice(NoticeLevel.Error, "No se pudo abrir la ventana de la CLI", exception.Message);
            return;
        }
        finally
        {
            IsRunning = false;
            ProgressText = null;
        }

        if (exitCode != 0)
        {
            Notice = new Notice(NoticeLevel.Warning, "No se completó el inicio de sesión", $"La CLI terminó con el código {exitCode}.");
            return;
        }

        await _host.AccountsChanged();
        NeedsLogin = false;
        Notice = new Notice(NoticeLevel.Success, "Sesión iniciada", "Ya puedes volver a intentarlo.");
        if (_definition.RunsOnOpen)
        {
            await RunCommand.ExecuteAsync();
        }
    }

    private void NotifyCommands()
    {
        RunCommand.NotifyCanExecuteChanged();
        StopCommand.NotifyCanExecuteChanged();
        LoginCommand.NotifyCanExecuteChanged();
        foreach (var action in Actions)
        {
            action.Command.NotifyCanExecuteChanged();
        }
    }

    private static Notice Cancelled { get; } = new(NoticeLevel.Info, "Cancelado", "No se ha modificado nada.");
}
