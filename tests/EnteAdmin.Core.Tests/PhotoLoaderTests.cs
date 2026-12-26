using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text;
using EnteAdmin.Core.Cli;
using EnteAdmin.Core.Photos;
using EnteAdmin.Core.Presentation;

namespace EnteAdmin.Core.Tests;

internal static class FakePhotos
{
    public static PhotoLoader Loader(ICliRunner runner, LibraryGate library, string? root = null) =>
        new(new CliClient(runner), TestData.Context, library, new Decoder(), root ?? Path.GetTempPath());

    /// <summary>Solo «entiende» contenidos que empiezan por IMG.</summary>
    private sealed class Decoder : IPhotoDecoder
    {
        public byte[]? CreatePreview(byte[] original) => original.AsSpan().StartsWith("IMG"u8) ? original : null;
    }
}

public sealed class PhotoLoaderTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("EnteAdminPruebas").FullName;
    private readonly LibraryGate _library = new();
    private readonly DownloadRunner _runner = new();
    private readonly PhotoLoader _loader;

    public PhotoLoaderTests() => _loader = FakePhotos.Loader(_runner, _library, _root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static PhotoRef Photo(string id, string? kind = "image", long size = 10) => new(id, $"{id}.jpg", "", kind, size);

    private PhotoImage Enter(string id)
    {
        var image = _loader.Get(Photo(id));
        _loader.Enter(image);
        return image;
    }

    [Fact]
    public void A_photo_is_downloaded_with_the_cli_and_nothing_stays_on_disk() => UiThread.Run(async () =>
    {
        var image = Enter("10");
        await Idle();

        Assert.Equal(PhotoState.Ready, image.State);
        Assert.Equal("IMG 10", Encoding.ASCII.GetString(image.Data!));
        var call = Assert.Single(_runner.Calls);
        Assert.Equal(["photos", "file", "download"], call.Take(3));
        Assert.Equal(["--", "10"], call.TakeLast(2));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_root));
    });

    [Fact]
    public void Photos_are_downloaded_one_at_a_time_and_only_once() => UiThread.Run(async () =>
    {
        foreach (var id in new[] { "1", "2", "3", "1" })
        {
            Enter(id);
        }

        await Idle();
        Enter("2");
        await Idle();

        Assert.Equal(3, _runner.Calls.Count);
        Assert.Equal(1, _runner.MaximumAtOnce);
    });

    [Fact]
    public void A_photo_that_leaves_the_screen_before_starting_is_not_downloaded() => UiThread.Run(async () =>
    {
        var gone = Enter("1");
        Enter("2");
        _loader.Leave(gone);
        await Idle();

        Assert.Equal("2", Assert.Single(_runner.Calls)[^1]);
        Assert.Equal(PhotoState.Waiting, gone.State);
    });

    [Fact]
    public void Videos_and_very_large_files_are_not_downloaded_on_their_own() => UiThread.Run(async () =>
    {
        var video = _loader.Get(Photo("1", "video"));
        var large = _loader.Get(Photo("2", size: 500_000_000));
        _loader.Enter(video);
        _loader.Enter(large);
        await Idle();
        Assert.Empty(_runner.Calls);
        Assert.Equal(PhotoState.Unavailable, video.State);
        Assert.NotNull(large.StatusText);

        _loader.Prioritize(video);
        _loader.Prioritize(large);
        await Idle();
        Assert.Equal("2", Assert.Single(_runner.Calls)[^1]);
        Assert.Equal(PhotoState.Ready, large.State);
    });

    [Fact]
    public void A_task_of_the_person_goes_first_and_the_photo_is_resumed_afterwards() => UiThread.Run(async () =>
    {
        _runner.Hold = new TaskCompletionSource();
        var image = Enter("1");
        await _runner.Started.Task;

        Assert.True(await _library.EnterAsync("Copia"));
        Assert.Equal(PhotoState.Waiting, image.State);
        Assert.Equal(0, _runner.Running);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_root));

        _runner.Hold = null;
        await Task.Delay(30);
        Assert.Single(_runner.Calls);
        _library.Leave();
        await Idle();
        Assert.Equal(PhotoState.Ready, image.State);
    });

    [Fact]
    public void Stopping_cancels_the_download_and_starts_no_more() => UiThread.Run(async () =>
    {
        _runner.Hold = new TaskCompletionSource();
        Enter("1");
        Enter("2");
        await _runner.Started.Task;

        await _loader.StopAsync();
        Enter("3");

        Assert.False(_loader.IsWorking);
        Assert.Single(_runner.Calls);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_root));
    });

    [Fact]
    public void Stopping_does_not_wait_for_the_task_that_holds_the_library() => UiThread.Run(async () =>
    {
        await _library.EnterAsync("Copia");
        Enter("1");
        await Task.Delay(30);

        await _loader.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Empty(_runner.Calls);
    });

    [Fact]
    public void An_expired_session_is_not_retried_with_every_photo() => UiThread.Run(async () =>
    {
        _runner.Error = "Error: account \"prueba\" is not logged into Ente Photos; use account login --account \"prueba\" --app photos";
        var images = new[] { Enter("1"), Enter("2"), Enter("3") };
        await Idle();

        Assert.Single(_runner.Calls);
        Assert.All(images, image => Assert.Equal(PhotoState.Unavailable, image.State));

        _runner.Error = null;
        _loader.Prioritize(images[0]);
        await Idle();
        Assert.Equal(PhotoState.Ready, images[0].State);
    });

    [Fact]
    public void A_live_photo_shows_its_still_image() => UiThread.Run(async () =>
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in new[] { ("a.mov", "VIDEO"), ("a.jpg", "IMG fija") })
            {
                using var entry = archive.CreateEntry(name).Open();
                entry.Write(Encoding.ASCII.GetBytes(text));
            }
        }

        _runner.Content = stream.ToArray();
        var image = Enter("1");
        await Idle();

        Assert.Equal("IMG fija", Encoding.ASCII.GetString(image.Data!));
    });

    [Theory]
    [InlineData("\0\0\0\u0018ftypheic", "HEIC")]
    [InlineData("????????????", "no puede mostrar")]
    [InlineData("PK\u0003\u0004roto", "")]
    public void A_format_that_cannot_be_opened_is_explained(string content, string expected) => UiThread.Run(async () =>
    {
        _runner.Content = Encoding.Latin1.GetBytes(content);
        var image = Enter("1");
        await Idle();

        Assert.Equal(PhotoState.Unavailable, image.State);
        Assert.Contains(expected, image.StatusText);
    });

    [Fact]
    public void A_photo_already_seen_comes_from_the_cache() => UiThread.Run(async () =>
    {
        var image = Enter("1");
        await Idle();
        _loader.Leave(image);
        Enter("2");
        await Idle();

        Assert.Same(image, Enter("1"));
        await Idle();

        Assert.Equal(PhotoState.Ready, image.State);
        Assert.Equal(2, _runner.Calls.Count);
    });

    [Fact]
    public void Leftovers_of_a_sudden_close_are_deleted_on_opening_and_nothing_else()
    {
        var closed = Folder("EnteAdmin-foto-2147483000-a");
        var reused = Folder($"EnteAdmin-foto-{Environment.ProcessId}-a");
        var malformed = Folder("EnteAdmin-foto-x");
        var other = Folder("otra-cosa", hours: 3);

        _loader.DeleteAbandonedFiles();

        Assert.False(Directory.Exists(closed));
        Assert.False(Directory.Exists(reused));
        Assert.False(Directory.Exists(malformed));
        Assert.True(Directory.Exists(other));
    }

    [Fact]
    public void Closing_deletes_every_download_of_this_session()
    {
        var own = Folder($"EnteAdmin-foto-{Environment.ProcessId}-a");
        var other = Folder("otra-cosa");

        _loader.DeleteOwnFiles();

        Assert.False(Directory.Exists(own));
        Assert.True(Directory.Exists(other));
    }

    private string Folder(string name, int hours = 0)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, name));
        File.WriteAllText(Path.Combine(folder.FullName, "original"), "x");
        folder.LastWriteTimeUtc = DateTime.UtcNow.AddHours(-hours);
        return folder.FullName;
    }

    private async Task Idle()
    {
        var limit = DateTime.UtcNow.AddSeconds(10);
        while (_loader.IsWorking && DateTime.UtcNow < limit)
        {
            await Task.Delay(5);
        }

        Assert.False(_loader.IsWorking);
    }

    private sealed class DownloadRunner : ICliRunner
    {
        public List<IReadOnlyList<string>> Calls { get; } = [];

        public TaskCompletionSource Started { get; } = new();

        public TaskCompletionSource? Hold { get; set; }

        public string? Error { get; set; }

        public byte[]? Content { get; set; }

        public int Running { get; private set; }

        public int MaximumAtOnce { get; private set; }

        public string ExecutablePath => "ente.exe";

        public bool IsInstalled => true;

        public async Task<CliResult> RunAsync(CliCommand command, IProgress<string>? progress = null, CancellationToken cancellationToken = default)
        {
            Calls.Add(command.Arguments);
            MaximumAtOnce = Math.Max(MaximumAtOnce, ++Running);
            Started.TrySetResult();
            try
            {
                var output = command.Arguments.Single(argument => argument.StartsWith("--output=", StringComparison.Ordinal))["--output=".Length..];
                await File.WriteAllBytesAsync(output, Content ?? Encoding.ASCII.GetBytes($"IMG {command.Arguments[^1]}"), CancellationToken.None);
                if (Hold is { } hold)
                {
                    await hold.Task.WaitAsync(cancellationToken);
                }

                return Error is null ? ScriptedRunner.Ok("""{"id":"1","output":"x","bytes":6}""") : ScriptedRunner.Fail(Error);
            }
            finally
            {
                Running--;
            }
        }
    }

    /// <summary>Imita el hilo único de la interfaz, que es donde se usa el cargador.</summary>
    private sealed class UiThread : SynchronizationContext
    {
        private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = [];

        public override void Post(SendOrPostCallback d, object? state) => _queue.Add((d, state));

        public static void Run(Func<Task> action)
        {
            var previous = Current;
            var context = new UiThread();
            SetSynchronizationContext(context);
            try
            {
                var task = action();
                task.ContinueWith(_ => context._queue.CompleteAdding(), TaskScheduler.Default);
                foreach (var (callback, state) in context._queue.GetConsumingEnumerable())
                {
                    callback(state);
                }

                task.GetAwaiter().GetResult();
            }
            finally
            {
                SetSynchronizationContext(previous);
            }
        }
    }
}
