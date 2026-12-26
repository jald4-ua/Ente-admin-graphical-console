using System.Diagnostics;
using System.IO.Compression;
using EnteAdmin.Core.Cli;
using EnteAdmin.Core.Presentation;
using EnteAdmin.Core.Tasks;

namespace EnteAdmin.Core.Photos;

/// <summary>
/// Carga las fotos que están a la vista, de una en una, con «ente photos file download».
/// PRIVACIDAD: la CLI solo sabe escribir en un archivo, así que el original pasa por una carpeta temporal propia,
/// se lee y se borra enseguida. La caché es una versión reducida de cada foto, solo en memoria: evita bajarla otra vez
/// mientras la app está abierta y desaparece al cerrarla.
/// Todo se usa desde el hilo de la interfaz, salvo la conversión de la imagen.
/// </summary>
public sealed class PhotoLoader(
    CliClient client,
    TaskContext context,
    LibraryGate library,
    IPhotoDecoder decoder,
    string temporaryRoot)
{
    private const string FolderPrefix = "EnteAdmin-foto-";
    private const long MemoryLimitBytes = 400L * 1024 * 1024;
    private const long LivePhotoImageLimitBytes = 200L * 1024 * 1024;
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan AbandonedAfter = TimeSpan.FromHours(1);
    private static readonly string OwnPrefix = $"{FolderPrefix}{Environment.ProcessId}-";

    private readonly Dictionary<string, PhotoImage> _images = [];
    private readonly List<PhotoImage> _pending = [];
    private readonly LinkedList<PhotoImage> _loaded = [];
    private CancellationTokenSource? _current;
    private Task _worker = Task.CompletedTask;
    private bool _isStopped;

    public bool IsWorking => !_worker.IsCompleted;

    public static CliCommand DownloadCommand(TaskContext context, string id, string path) =>
        new CommandBuilder("photos", "file", "download").Option("output", path).Operand(id).ForAccount(context, DownloadTimeout);

    public PhotoImage Get(PhotoRef photo)
    {
        if (_images.TryGetValue(photo.ImageId, out var existing))
        {
            return existing;
        }

        var image = new PhotoImage(photo.ImageId);
        if (photo.IsVideo)
        {
            image.Fail("Vídeo: descárgalo para verlo", canRetry: false);
        }
        else if (photo.IsLarge)
        {
            image.Fail("Archivo muy grande. Pulsa Ampliar para cargarlo", canRetry: true);
        }

        _images[photo.ImageId] = image;
        return image;
    }

    /// <summary>La foto ha entrado en pantalla.</summary>
    public void Enter(PhotoImage image)
    {
        image.Viewers++;
        if (image.State == PhotoState.Waiting)
        {
            Enqueue(image);
        }
        else if (_loaded.Remove(image))
        {
            // Si algún día falta memoria, se descarta primero lo que lleva más tiempo sin verse.
            _loaded.AddLast(image);
        }
    }

    /// <summary>La foto ha salido de pantalla: si aún no había empezado, ya no hace falta.</summary>
    public void Leave(PhotoImage image)
    {
        image.Viewers--;
        if (image.Viewers == 0)
        {
            _pending.Remove(image);
        }
    }

    /// <summary>La persona ha pedido expresamente esta foto: pasa la primera y se reintenta si falló.</summary>
    public void Prioritize(PhotoImage image)
    {
        if (image is { State: PhotoState.Unavailable, CanRetry: true })
        {
            image.Wait();
        }

        if (image.State == PhotoState.Waiting)
        {
            Enqueue(image);
        }
    }

    public async Task StopAsync()
    {
        _isStopped = true;
        _pending.Clear();
        if (_current is { } current)
        {
            await current.CancelAsync();
        }

        await _worker;
    }

    /// <summary>Al abrir: borra lo que hubiera quedado de una sesión anterior que se cerró de golpe.</summary>
    public void DeleteAbandonedFiles()
    {
        foreach (var folder in TemporaryFolders(FolderPrefix))
        {
            // Otra ventana de la app puede estar usando la suya ahora mismo.
            if (!BelongsToRunningApp(folder) || Directory.GetLastWriteTimeUtc(folder) < DateTime.UtcNow - AbandonedAfter)
            {
                DeleteFolder(folder);
            }
        }
    }

    /// <summary>Al cerrar: repasa que no quede ninguna descarga de esta sesión.</summary>
    public void DeleteOwnFiles()
    {
        foreach (var folder in TemporaryFolders(OwnPrefix))
        {
            DeleteFolder(folder);
        }
    }

    private string[] TemporaryFolders(string prefix) =>
        Directory.Exists(temporaryRoot) ? Directory.GetDirectories(temporaryRoot, prefix + "*") : [];

    /// <summary>
    /// Windows reutiliza los números de proceso, así que no basta con que exista uno: tiene que ser otra copia de esta app.
    /// Con el número propio solo puede ser de una sesión anterior, porque esta aún no ha descargado nada.
    /// </summary>
    private static bool BelongsToRunningApp(string folder)
    {
        var owner = Path.GetFileName(folder)[FolderPrefix.Length..].Split('-')[0];
        if (!int.TryParse(owner, out var processId) || processId == Environment.ProcessId)
        {
            return false;
        }

        try
        {
            using var process = Process.GetProcessById(processId);
            using var own = Process.GetCurrentProcess();
            return process.ProcessName == own.ProcessName;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            return false;
        }
    }

    private void Enqueue(PhotoImage image)
    {
        if (_isStopped)
        {
            return;
        }

        // Se atiende antes lo último en aparecer, que es lo que la persona está mirando.
        _pending.Remove(image);
        _pending.Add(image);
        if (_worker.IsCompleted)
        {
            _worker = WorkAsync();
            _worker.Surface();
        }
    }

    private async Task WorkAsync()
    {
        // Deja que la pantalla termine de pedir todas las fotos visibles antes de elegir la primera.
        await Task.Yield();
        while (_pending.Count > 0)
        {
            using var stop = new CancellationTokenSource();
            _current = stop;
            if (!await library.EnterBackgroundAsync(stop))
            {
                _current = null;
                continue;
            }

            try
            {
                if (_pending.Count > 0)
                {
                    var image = _pending[^1];
                    _pending.RemoveAt(_pending.Count - 1);
                    await LoadAsync(image, stop.Token);
                }
            }
            finally
            {
                _current = null;
                library.LeaveBackground();
            }
        }
    }

    private async Task LoadAsync(PhotoImage image, CancellationToken cancellationToken)
    {
        image.Load();
        try
        {
            var original = await DownloadAsync(image.Id, cancellationToken);
            var preview = await Task.Run(() => decoder.CreatePreview(ExtractImage(original)), CancellationToken.None);
            if (preview is null)
            {
                image.Fail(DescribeUnsupported(original), canRetry: false);
                return;
            }

            image.Show(preview);
            _loaded.AddLast(image);
            TrimMemory();
        }
        catch (OperationCanceledException)
        {
            // Otra tarea necesitaba la biblioteca. Vuelve a la cola si alguien la sigue mirando.
            image.Wait();
            if (image.Viewers > 0 && !_isStopped)
            {
                _pending.Add(image);
            }
        }
        catch (CliFailureException exception)
        {
            image.Fail(Describe(exception.Failure), canRetry: true, exception.Failure.TechnicalDetail);
            if (exception.Failure.RequiresLogin || exception.Failure.Kind is CliFailureKind.Network or CliFailureKind.Certificate or CliFailureKind.NotInstalled)
            {
                // Con las demás pasaría lo mismo: no se insiste.
                foreach (var waiting in _pending)
                {
                    waiting.Fail(Describe(exception.Failure), canRetry: true, exception.Failure.TechnicalDetail);
                }

                _pending.Clear();
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            image.Fail($"No se pudo leer la foto. {exception.Message}", canRetry: true);
        }
    }

    private static string Describe(CliFailure failure) =>
        failure.Kind == CliFailureKind.Unknown ? "No se pudo descargar. Pulsa Ampliar para reintentar" : failure.Message;

    private async Task<byte[]> DownloadAsync(string id, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(temporaryRoot);
        var folder = Path.Combine(temporaryRoot, OwnPrefix + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var path = Path.Combine(folder, "original");
            await client.QueryAsync(DownloadCommand(context, id, path), CliResponseParser.ParseObject, cancellationToken);
            return await File.ReadAllBytesAsync(path, cancellationToken);
        }
        finally
        {
            DeleteFolder(folder);
        }
    }

    private static void DeleteFolder(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Un antivirus puede tenerlo abierto un momento. Se vuelve a intentar al cerrar la app y al abrirla.
        }
    }

    /// <summary>Una Live Photo llega como ZIP con la foto y el vídeo.</summary>
    private static byte[] ExtractImage(byte[] original)
    {
        if (!original.AsSpan().StartsWith("PK\u0003\u0004"u8))
        {
            return original;
        }

        using var archive = new ZipArchive(new MemoryStream(original), ZipArchiveMode.Read);
        var entry = archive.Entries.FirstOrDefault(item =>
            item.Length is > 0 and <= LivePhotoImageLimitBytes
            && Path.GetExtension(item.Name).ToLowerInvariant() is not (".mov" or ".mp4" or ".m4v"));
        if (entry is null)
        {
            return original;
        }

        using var content = entry.Open();
        using var image = new MemoryStream();
        content.CopyTo(image);
        return image.ToArray();
    }

    private static string DescribeUnsupported(byte[] original)
    {
        // Los archivos HEIC llevan "ftyp" a partir del quinto byte.
        var image = ExtractImage(original);
        return image.Length > 8 && image.AsSpan(4).StartsWith("ftyp"u8)
            ? "Formato HEIC: Windows necesita las extensiones HEIF y HEVC de Microsoft Store"
            : "Windows no puede mostrar este formato";
    }

    private void TrimMemory()
    {
        var total = _loaded.Sum(image => (long)(image.Data?.Length ?? 0));
        for (var node = _loaded.First; node is not null && total > MemoryLimitBytes;)
        {
            var next = node.Next;
            if (node.Value.Viewers == 0)
            {
                total -= node.Value.Data?.Length ?? 0;
                node.Value.Wait();
                _loaded.Remove(node);
            }

            node = next;
        }
    }
}
