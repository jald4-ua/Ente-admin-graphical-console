using EnteAdmin.Core.Cli;
using EnteAdmin.Core.Photos;
using EnteAdmin.Core.Presentation;
using EnteAdmin.Core.Tasks;

namespace EnteAdmin.Core.Tests;

public class TaskViewModelTests
{
    private const string Duplicates = """
        [{"id":"10","sizeBytes":100,"reclaimableBytes":100,"retainedId":"11","files":[{"id":"10","name":"a (1).jpg","albums":[{"id":"1","name":"Mar"}]},{"id":"11","name":"a.jpg","albums":[{"id":"2","name":"Sol"}]}]},
         {"id":"20","sizeBytes":200,"reclaimableBytes":200,"retainedId":"20","files":[{"id":"20","name":"b.jpg","albums":[]},{"id":"21","name":"b.jpg","albums":[]}]}]
        """;

    private static string Removal(bool dryRun, params string[] trash) =>
        $$"""{"dryRun":{{(dryRun ? "true" : "false")}},"groupIds":["10"],"retainedIds":["11"],"trashIds":[{{string.Join(',', trash.Select(id => $"\"{id}\""))}}],"reclaimableBytes":100}""";

    private sealed record Setup(TaskViewModel Task, ScriptedRunner Runner, Dialog Dialog, Window Window, TaskHost Host);

    private static Setup Create(string id, bool confirm, params CliResult[] results)
    {
        var runner = new ScriptedRunner(results);
        var dialog = new Dialog(confirm);
        var window = new Window();
        var library = new LibraryGate();
        var viewer = new Viewer();
        var host = new TaskHost(new CliClient(runner), window, dialog, new NoPicker(), TestData.Context, library, FakePhotos.Loader(runner, library), viewer, () => Task.CompletedTask);
        return new Setup(new TaskViewModel(TaskCatalog.Create(TestData.Context).Single(task => task.Id == id), host), runner, dialog, window, host);
    }

    private static ResultActionViewModel Action(TaskViewModel task, string label) => task.Actions.Single(action => action.Label == label);

    [Fact]
    public async Task Removing_duplicates_rehearses_shows_the_plan_and_only_then_writes()
    {
        var (task, runner, dialog, _, _) = Create(
            "duplicates",
            true,
            ScriptedRunner.Ok(Duplicates),
            ScriptedRunner.Ok(Removal(true, "10")),
            ScriptedRunner.Ok(Removal(false, "10")),
            ScriptedRunner.Ok("[]"));
        await task.RunCommand.ExecuteAsync();
        var remove = Action(task, "Mover copias a la papelera");
        Assert.False(remove.Command.CanExecute());

        task.Rows[0].IsChecked = true;
        await remove.Command.ExecuteAsync();

        Assert.Contains("--dry-run", runner.Calls[1]);
        Assert.DoesNotContain("--yes", runner.Calls[1]);
        Assert.Contains("--yes", runner.Calls[2]);
        Assert.Equal(["--", "10"], runner.Calls[2].TakeLast(2));
        Assert.Contains(new Fact("Copias a la papelera", "1"), Assert.Single(dialog.Confirmations).Details);
        Assert.Equal(NoticeLevel.Success, task.Notice!.Level);
        Assert.Empty(task.Rows);
    }

    [Fact]
    public async Task Cancelling_after_the_rehearsal_writes_nothing()
    {
        var (task, runner, _, _, _) = Create("duplicates", false, ScriptedRunner.Ok(Duplicates), ScriptedRunner.Ok(Removal(true, "10")));
        await task.RunCommand.ExecuteAsync();

        task.AreAllChecked = true;
        await Action(task, "Mover copias a la papelera").Command.ExecuteAsync();

        Assert.DoesNotContain(runner.Calls, call => call.Contains("--yes"));
        Assert.Equal("Cancelado", task.Notice!.Title);
        Assert.Equal(2, task.Rows.Count);
    }

    [Fact]
    public async Task A_result_that_differs_from_the_rehearsal_is_flagged()
    {
        var (task, _, _, _, _) = Create(
            "duplicates",
            true,
            ScriptedRunner.Ok(Duplicates),
            ScriptedRunner.Ok(Removal(true, "10")),
            ScriptedRunner.Ok(Removal(false, "10", "99")),
            ScriptedRunner.Ok("[]"));
        await task.RunCommand.ExecuteAsync();
        task.Rows[0].IsChecked = true;

        await Action(task, "Mover copias a la papelera").Command.ExecuteAsync();

        Assert.Equal(NoticeLevel.Warning, task.Notice!.Level);
    }

    [Fact]
    public async Task A_failed_change_is_never_repeated()
    {
        var (task, runner, _, _, _) = Create(
            "duplicates",
            true,
            ScriptedRunner.Ok(Duplicates),
            ScriptedRunner.Ok(Removal(true, "10")),
            ScriptedRunner.Fail("Error: duplicate removal did not finish"));
        await task.RunCommand.ExecuteAsync();
        task.Rows[0].IsChecked = true;

        await Action(task, "Mover copias a la papelera").Command.ExecuteAsync();

        Assert.Single(runner.Calls, call => call.Contains("--yes"));
        Assert.Equal(NoticeLevel.Error, task.Notice!.Level);
        Assert.Contains("did not finish", task.Notice.Detail);
    }

    [Fact]
    public async Task An_incomplete_backup_shows_what_was_copied_and_the_reason()
    {
        const string summary = """{"output":"/copia","complete":false,"files":2,"copies":{"expected":2,"completed":1,"pending":1},"changes":{"exported":1,"metadataUpdated":0,"renamed":0,"movedToTrash":0},"failures":{"total":1,"conflicts":0}}""";
        var (task, _, _, _, _) = Create("export", true, new CliResult(1, summary, "file:1:2: Stream pull failed\nError: export is incomplete"));
        task.Fields.Single().Text = Path.GetTempPath();

        await task.RunCommand.ExecuteAsync();

        Assert.Equal("Copia incompleta", task.Result!.Headline);
        Assert.Contains(new Fact("Archivos en la copia", "1 de 2"), task.Result.Facts);
        Assert.Equal(NoticeLevel.Error, task.Notice!.Level);
        Assert.Contains("Stream pull failed", task.Notice.Detail);
    }

    [Fact]
    public async Task A_backup_can_be_stopped()
    {
        var runner = new WaitingRunner();
        var library = new LibraryGate();
        var viewer = new Viewer();
        var host = new TaskHost(new CliClient(runner), new Window(), new Dialog(true), new NoPicker(), TestData.Context, library, FakePhotos.Loader(runner, library), viewer, () => Task.CompletedTask);
        var task = new TaskViewModel(TaskCatalog.Create(TestData.Context).Single(item => item.Id == "export"), host);
        task.Fields.Single().Text = Path.GetTempPath();

        var running = task.RunCommand.ExecuteAsync();
        Assert.True(task.CanStop);
        Assert.Equal(task.Title, host.Library.Holder);
        await task.StopCommand.ExecuteAsync();
        await running;

        Assert.Equal("Detenido", task.Notice!.Title);
        Assert.False(task.IsRunning);
        Assert.Null(host.Library.Holder);
    }

    [Fact]
    public async Task Two_photo_tasks_never_run_at_once()
    {
        var (task, runner, _, _, host) = Create("albums", true);
        await host.Library.EnterAsync("Copia de tus fotos");

        await task.RunCommand.ExecuteAsync();

        Assert.Empty(runner.Calls);
        Assert.Contains("Copia de tus fotos", task.Notice!.Message);
        Assert.Equal("Copia de tus fotos", host.Library.Holder);
    }

    [Fact]
    public async Task The_recovery_key_never_passes_through_the_app()
    {
        var (task, runner, _, window, _) = Create("recovery-key", true);

        await task.RunCommand.ExecuteAsync();

        Assert.Empty(runner.Calls);
        Assert.Equal(WindowClosing.WhenDismissed, Assert.Single(window.Closings));
        Assert.Null(task.Result);
    }

    [Fact]
    public async Task A_missing_login_offers_the_right_app()
    {
        var (task, _, _, window, _) = Create(
            "codes",
            true,
            ScriptedRunner.Fail("Error: account \"prueba\" is not logged into Ente Auth; use account login --account \"prueba\" --app auth"));

        await task.RunCommand.ExecuteAsync();
        Assert.True(task.NeedsLogin);
        await task.LoginCommand.ExecuteAsync();

        Assert.Contains("auth", Assert.Single(window.Calls));
        Assert.False(task.NeedsLogin);
    }

    [Fact]
    public async Task The_current_session_cannot_be_closed_by_mistake()
    {
        var (task, _, _, _, _) = Create(
            "sessions",
            true,
            ScriptedRunner.Ok("""[{"id":"th:A","current":true,"device":"CLI","ip":"::1","createdAt":"2026-01-01T00:00:00Z","lastUsedAt":"2026-01-01T00:00:00Z"}]"""));
        await task.RunCommand.ExecuteAsync();

        task.SelectedRow = task.Rows[0];

        Assert.False(Action(task, "Cerrar sesión").Command.CanExecute());
        Assert.NotNull(Action(task, "Cerrar sesión").Reason);
    }

    [Fact]
    public async Task Choosing_an_album_opens_the_search_already_filled()
    {
        var (task, _, _, _, host) = Create(
            "albums",
            true,
            ScriptedRunner.Ok("""[{"id":"7","name":"Mar","type":"album","visibility":"visible","ownerId":"3","updatedAt":"2026-01-01T00:00:00Z"}]"""));
        (string Id, IReadOnlyDictionary<string, string> Values)? opened = null;
        host.OpenTask = (id, values) => opened = (id, values);
        await task.RunCommand.ExecuteAsync();
        task.SelectedRow = task.Rows[0];

        await Action(task, "Ver archivos").Command.ExecuteAsync();

        Assert.Equal("files", opened!.Value.Id);
        Assert.Equal("7", opened.Value.Values["album"]);
    }

    [Fact]
    public async Task Invalid_data_never_reaches_the_cli()
    {
        var (task, runner, dialog, _, _) = Create("test-email", true);
        task.Fields[0].Text = "no es un correo";

        await task.RunCommand.ExecuteAsync();

        Assert.NotNull(task.Fields[0].Error);
        Assert.NotNull(task.Fields[1].Error);
        Assert.Empty(runner.Calls);
        Assert.Empty(dialog.Confirmations);
    }

    [Fact]
    public async Task A_download_is_never_started_on_its_own()
    {
        var (task, runner, _, _, _) = Create("download", true);

        await task.OpenAsync(new Dictionary<string, string> { ["file"] = "10", ["output"] = "a.jpg" });

        Assert.Empty(runner.Calls);
        Assert.Equal("10", task.Fields[0].Text);
    }

    [Fact]
    public async Task Output_with_another_shape_is_a_clear_error()
    {
        var (task, _, _, _, _) = Create("usage", true, ScriptedRunner.Ok("""{"userStorage":"mucho"}"""));

        await task.RunCommand.ExecuteAsync();

        Assert.Equal(NoticeLevel.Error, task.Notice!.Level);
        Assert.Null(task.Result);
    }

    [Fact]
    public async Task Each_duplicate_is_a_group_with_the_copy_that_stays_first()
    {
        var (task, _, _, _, _) = Create("duplicates", true, ScriptedRunner.Ok(Duplicates));

        await task.RunCommand.ExecuteAsync();

        Assert.True(task.ShowsGallery);
        Assert.False(task.ShowsTable);
        Assert.Collection(
            task.Gallery,
            item => Assert.Same(task.Rows[0], Assert.IsType<GalleryHeader>(item).CheckedRow),
            item =>
            {
                var cards = Assert.IsType<GalleryLine>(item).Cards;
                Assert.Equal([PhotoTag.Kept, PhotoTag.Discarded], cards.Select(card => card.Photo.Tag));
                Assert.Equal(["Sol", "Mar"], cards.Select(card => card.Photo.Detail));

                // Las copias son idénticas: se descarga una sola.
                Assert.Same(cards[0].Image, cards[1].Image);
            },
            item => Assert.Same(task.Rows[1], Assert.IsType<GalleryHeader>(item).CheckedRow),
            item => Assert.Equal(2, Assert.IsType<GalleryLine>(item).Cards.Count));
    }

    [Fact]
    public async Task Similar_photos_are_shown_together_and_can_be_enlarged()
    {
        const string similar = """
            [{"tier":"close","distance":0.01,"sizeBytes":30,"files":[
              {"id":"1","name":"a.jpg","createdAt":"2026-01-01T10:00:00Z","sizeBytes":10,"favorite":true},
              {"id":"2","name":"b.jpg","createdAt":"2026-01-01T10:00:01Z","sizeBytes":20,"favorite":false}]},
             {"tier":"similar","distance":0.03,"sizeBytes":30,"files":[
              {"id":"3","name":"c.jpg","createdAt":"2026-01-02T10:00:00Z","sizeBytes":10,"favorite":false},
              {"id":"4","name":"d.jpg","createdAt":"2026-01-02T10:00:01Z","sizeBytes":20,"favorite":false}]}]
            """;
        var (task, _, _, _, host) = Create("similar", true, ScriptedRunner.Ok(similar));

        await task.RunCommand.ExecuteAsync();

        Assert.Equal(["GalleryHeader", "GalleryLine", "GalleryHeader", "GalleryLine"], task.Gallery.Select(item => item.GetType().Name));
        var cards = ((GalleryLine)task.Gallery[1]).Cards;
        Assert.Null(((GalleryHeader)task.Gallery[0]).CheckedRow);
        Assert.Equal([PhotoTag.Favorite, PhotoTag.None], cards.Select(card => card.Photo.Tag));

        cards[1].Select();
        Assert.Same(task.Rows[1], task.SelectedRow);
        Assert.Equal([false, true], cards.Select(card => card.IsSelected));

        // Con la biblioteca ocupada no se descarga nada: aquí solo interesa el recorrido.
        await host.Library.EnterAsync("Otra tarea");
        cards[1].Enlarge();
        var viewer = Assert.Single(((Viewer)host.Viewer).Shown);
        Assert.Equal("2 de 4", viewer.Position);
        await viewer.NextCommand.ExecuteAsync();
        Assert.Equal("c.jpg", viewer.Current.Photo.Name);
        await host.Photos.StopAsync();
    }

    [Fact]
    public async Task The_same_result_can_be_seen_as_a_list()
    {
        var (task, _, _, _, _) = Create("duplicates", true, ScriptedRunner.Ok(Duplicates));
        await task.RunCommand.ExecuteAsync();

        task.ShowsList = true;

        Assert.False(task.ShowsGallery);
        Assert.True(task.ShowsTable);
    }

    [Fact]
    public async Task Results_without_photos_stay_as_a_list()
    {
        var (task, _, _, _, _) = Create(
            "albums",
            true,
            ScriptedRunner.Ok("""[{"id":"7","name":"Mar","type":"album","visibility":"visible","ownerId":"3","updatedAt":"2026-01-01T00:00:00Z"}]"""));

        await task.RunCommand.ExecuteAsync();

        Assert.False(task.HasPhotos);
        Assert.True(task.ShowsTable);
    }

    private sealed class Viewer : IPhotoViewer
    {
        public List<PhotoViewerViewModel> Shown { get; } = [];

        public void Show(PhotoViewerViewModel viewer) => Shown.Add(viewer);
    }

    private sealed class Dialog(bool answer) : IConfirmationDialog
    {
        public List<Confirmation> Confirmations { get; } = [];

        public bool Confirm(ReviewViewModel review) => answer;

        public bool Confirm(Confirmation confirmation)
        {
            Confirmations.Add(confirmation);
            return answer;
        }
    }

    private sealed class Window : ICliWindow
    {
        public List<IReadOnlyList<string>> Calls { get; } = [];

        public List<WindowClosing> Closings { get; } = [];

        public Task<int> RunAsync(IReadOnlyList<string> arguments, WindowClosing closing)
        {
            Calls.Add(arguments);
            Closings.Add(closing);
            return Task.FromResult(0);
        }
    }

    private sealed class NoPicker : IFilePicker
    {
        public string? PickFolder(string title) => null;

        public string? PickSaveFile(string title, string suggestedName) => null;
    }

    private sealed class WaitingRunner : ICliRunner
    {
        public string ExecutablePath => "ente.exe";

        public bool IsInstalled => true;

        public async Task<CliResult> RunAsync(CliCommand command, IProgress<string>? progress = null, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return new CliResult(0, "", "");
        }
    }
}
