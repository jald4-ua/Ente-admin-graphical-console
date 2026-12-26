using System.Text.Json;
using EnteAdmin.Core.Cli;
using EnteAdmin.Core.Photos;

namespace EnteAdmin.Core.Tasks.Catalog;

/// <summary>Fotos de la cuenta propia: consultar, descargar, limpiar duplicados y revisar subidas de invitados.</summary>
internal static class PhotosTasks
{
    // La primera lectura de una biblioteca grande puede tardar: se da margen y siempre se puede detener.
    private static readonly TimeSpan LibraryTimeout = TimeSpan.FromMinutes(60);
    private static readonly TimeSpan ReviewTimeout = TimeSpan.FromMinutes(30);

    private const string ResultLimit = "1000";
    private const string PlaceDataNote = "La primera vez, la CLI descarga de los servidores de Ente unos 7 MB con datos de lugares.";
    private const string MachineLearningNote = "Necesita el aprendizaje automático activado en la app Ente Photos.";

    // Lista cerrada de la CLI 0.4.10. Se envía el nombre en inglés y se enseña el español.
    private static readonly IReadOnlyDictionary<string, string> Categories = new Dictionary<string, string>
    {
        ["Identity"] = "Documentos de identidad",
        ["Screenshots"] = "Capturas de pantalla",
        ["QR Codes"] = "Códigos QR",
        ["Receipts"] = "Recibos",
        ["Notes"] = "Notas",
        ["Memes"] = "Memes",
        ["Visiting Cards"] = "Tarjetas de visita",
        ["Babies"] = "Bebés",
        ["Pets"] = "Mascotas",
        ["Selfies"] = "Selfis",
        ["Wallpapers"] = "Fondos de pantalla",
        ["Food"] = "Comida",
        ["Celebrations"] = "Celebraciones",
        ["Sunset"] = "Atardeceres",
        ["Hills"] = "Montañas",
        ["Greenery"] = "Naturaleza",
    };

    private static readonly FieldSpec AlbumFilter = new("album", "Álbum", FieldKind.Text) { Hint = "Nombre exacto o ID. Vacío: todos." };

    private static readonly FieldSpec FileId = new("file", "Archivo", FieldKind.Text) { IsRequired = true, Hint = "ID o nombre exacto." };

    public static IEnumerable<TaskDefinition> Create(TaskContext context) =>
    [
        Albums(context),
        Files(context),
        FileDetails(context),
        Download(),
        Duplicates(),
        Similar(context),
        People(),
        Places(),
        Discover(),
        Pending(context),
        Memories(context),
        Rewind(),
    ];

    private static TaskDefinition Albums(TaskContext context) => new(
        "albums",
        TaskSection.Photos,
        "Álbumes",
        "Todos tus álbumes, incluidos los compartidos contigo y los ocultos.",
        "Cargar álbumes")
    {
        UsesLibrary = true,
        CanStop = true,
        AllowsPartialResult = true,
        Operation = new AppOperation((ctx, _, _) => new CommandBuilder("photos", "album", "list").Flag("all").ForAccount(ctx, LibraryTimeout)),
        Present = json => AccountTasks.Table(
            json,
            [new("Nombre", 260), new("Tipo", 130), new("Visibilidad", 110), new("Actualizado", 140)],
            row =>
            [
                row.Text("name") ?? Show.Dash,
                row.Text("type") switch
                {
                    "album" => "Álbum",
                    "folder" => "Carpeta",
                    "favorites" => "Favoritos",
                    "uncategorized" => "Sin álbum",
                    "defaultHidden" => "Ocultos",
                    "quicklink" => "Enlace rápido",
                    var other => other ?? Show.Dash,
                },
                row.Text("visibility") switch
                {
                    "visible" => "Visible",
                    "archived" => "Archivado",
                    "hidden" => "Oculto",
                    var other => other ?? Show.Dash,
                },
                Show.InstantCell(row.Instant("updatedAt"), context.Zone),
            ],
            count => Show.Plural(count, "álbum", "álbumes")),
        Actions =
        [
            new("Ver archivos", SelectionNeed.One) { OpensTask = "files", Prefill = item => Fill("album", item.RequiredText("id")) },
            new("Revisar subidas de invitados", SelectionNeed.One) { OpensTask = "pending", Prefill = item => Fill("album", item.RequiredText("id")) },
        ],
    };

    private static TaskDefinition Files(TaskContext context) => new(
        "files",
        TaskSection.Photos,
        "Buscar fotos y vídeos",
        $"Busca por texto, álbum, fecha, lugar, persona o tamaño. Un archivo tiene que cumplir todos los filtros. Se muestran {ResultLimit} como mucho.",
        "Buscar")
    {
        UsesLibrary = true,
        CanStop = true,
        AllowsPartialResult = true,
        Fields =
        [
            new("search", "Texto", FieldKind.Text) { Hint = "Palabras del nombre o de la descripción." },
            AlbumFilter,
            new("type", "Tipo", FieldKind.Choice)
            {
                Choices = [new("", "Todos"), new("image", "Fotos"), new("video", "Vídeos"), new("livephoto", "Live Photos")],
            },
            new("sort", "Orden", FieldKind.Choice)
            {
                Choices = [new("date", "Más recientes primero"), new("size", "Más grandes primero")],
            },
            new("since", "Desde", FieldKind.Date) { Placeholder = "dd/mm/aaaa", IsAdvanced = true },
            new("before", "Antes del", FieldKind.Date) { Placeholder = "dd/mm/aaaa", IsAdvanced = true },
            new("year", "Año", FieldKind.Number) { Minimum = 1900, Maximum = 2200, IsAdvanced = true },
            new("month", "Mes", FieldKind.Number) { Minimum = 1, Maximum = 12, IsAdvanced = true },
            new("day", "Día del mes", FieldKind.Number) { Minimum = 1, Maximum = 31, IsAdvanced = true },
            new("minSize", "Tamaño mínimo", FieldKind.Size) { Units = ["MB", "GB"], IsAdvanced = true },
            new("maxSize", "Tamaño máximo", FieldKind.Size) { Units = ["MB", "GB"], IsAdvanced = true },
            new("person", "Persona", FieldKind.Text) { IsAdvanced = true, Hint = "Nombre exacto. " + MachineLearningNote },
            new("place", "Ciudad", FieldKind.Text) { IsAdvanced = true, Hint = PlaceDataNote },
            new("country", "País", FieldKind.Text) { IsAdvanced = true, Hint = "Código de dos letras (ES) o nombre en inglés (Spain)." },
            new("discover", "Categoría", FieldKind.Choice)
            {
                IsAdvanced = true,
                Hint = MachineLearningNote,
                Choices = [new("", "Todas"), .. Categories.Select(category => new FieldChoice(category.Key, category.Value))],
            },
            new("near", "Cerca de", FieldKind.Text)
            {
                IsAdvanced = true,
                Placeholder = "40.4168,-3.7038",
                Hint = "Latitud y longitud separadas por una coma.",
                ExtraRule = CoordinatesRule,
            },
            new("radius", "Distancia en km", FieldKind.Number) { Minimum = 1, Maximum = 20000, IsAdvanced = true, Hint = "Se usa con «Cerca de». Vacío: 10 km." },
            new("noLocation", "Solo archivos sin ubicación", FieldKind.Toggle) { IsAdvanced = true },
        ],
        Operation = new AppOperation((ctx, values, _) => new CommandBuilder("photos", "file", "list")
            .Option("search", values["search"])
            .Option("album", values["album"])
            .Option("type", values["type"])
            .Option("since", values["since"])
            .Option("before", values["before"])
            .Option("year", values["year"])
            .Option("month", values["month"])
            .Option("day", values["day"])
            .Option("min-size", values["minSize"])
            .Option("max-size", values["maxSize"])
            .Option("person", values["person"])
            .Option("place", values["place"])
            .Option("country", values["country"])
            .Option("discover", values["discover"])
            .Option("near", values["near"])
            .Option("radius", values["near"] is null ? null : values["radius"] ?? "10")
            .Flag("no-location", values.IsOn("noLocation"))
            .Option("sort", values["sort"])
            .Option("limit", ResultLimit)
            .ForAccount(ctx, LibraryTimeout)),
        Present = json => FileTable(json, context),
        Actions = FileActions,
    };

    private static IReadOnlyList<ResultAction> FileActions =>
    [
        new("Ver detalles", SelectionNeed.One) { OpensTask = "file-details", Prefill = item => Fill("file", item.RequiredText("id")) },
        new("Descargar…", SelectionNeed.One) { OpensTask = "download", Prefill = PrefillDownload },
    ];

    private static TaskResult FileTable(JsonElement json, TaskContext context)
    {
        var rows = json.RequireItems().Select(file => new ResultRow(
            [
                file.Text("name") ?? Show.Dash,
                FileType(file.Text("type")),
                Show.PhotoDate(file.Text("dateTime"), file.Instant("createdAt"), context.Zone),
                Show.SizeCell(file.Integer("sizeBytes")),
            ],
            file)
        {
            Photos = [Photo(file, context)],
        }).ToList();
        return new TaskResult
        {
            Table = new ResultTable(
                [new("Nombre", 270), new("Tipo", 90), new("Fecha", 140), new("Tamaño", 90)],
                rows,
                Show.Plural(rows.Count, "archivo", "archivos")),
        };
    }

    // Mantiene «2,38 MB» en la misma línea.
    private const char NoBreakSpace = '\u00A0';

    private static PhotoRef Photo(JsonElement file, TaskContext context)
    {
        var date = Show.PhotoDate(file.Text("dateTime"), file.Instant("createdAt"), context.Zone);
        return new PhotoRef(
            file.RequiredText("id"),
            file.Text("name") ?? Show.Dash,
            file.Integer("sizeBytes") is { } size ? $"{date} · {Show.SizeCell(size).Replace(' ', NoBreakSpace)}" : date,
            file.Text("type"),
            file.Integer("sizeBytes"),
            file.Flag("favorite") == true ? PhotoTag.Favorite : PhotoTag.None);
    }

    private static TaskDefinition FileDetails(TaskContext context) => new(
        "file-details",
        TaskSection.Photos,
        "Detalles de un archivo",
        "Datos que guarda Ente sobre el archivo, sin descargarlo.",
        "Consultar")
    {
        ParentId = "files",
        UsesLibrary = true,
        CanStop = true,
        AllowsPartialResult = true,
        Fields = [FileId],
        Operation = new AppOperation((ctx, values, _) =>
            new CommandBuilder("photos", "file", "view").Operand(values.Required("file")).ForAccount(ctx, LibraryTimeout)),
        Present = json => new TaskResult
        {
            Headline = json.Text("name"),
            Facts =
            [
                new("Tipo", FileType(json.Text("type"))),
                new("Fecha", Show.PhotoDate(json.Text("dateTime"), json.Instant("createdAt"), context.Zone)),
                new("Tamaño en el servidor", Show.Size(json.Integer("sizeBytes"))),
                new("Dimensiones", json.Integer("width") is { } width && json.Integer("height") is { } height ? $"{width} × {height}" : Show.Missing),
                new("Duración", json.Integer("durationSeconds") is { } seconds ? TimeSpan.FromSeconds(seconds).ToString(@"h\:mm\:ss") : Show.Missing),
                new("Descripción", json.Text("caption") ?? Show.Missing),
                new("Ubicación", Coordinates(json)),
                new("Álbumes", Show.Count(json.Texts("albumIds").Count)),
                new("ID", json.RequiredText("id")),
            ],
        },
        Actions = [new("Descargar…", SelectionNeed.None) { OpensTask = "download", Prefill = PrefillDownload }],
    };

    private static TaskDefinition Download() => new(
        "download",
        TaskSection.Photos,
        "Descargar un archivo",
        "Guarda el original sin cifrar en tu disco. Las Live Photos se guardan como ZIP. Nunca sobrescribe un archivo que ya exista.",
        "Descargar")
    {
        ParentId = "files",
        UsesLibrary = true,
        CanStop = true,
        Fields = [FileId, new("output", "Guardar como", FieldKind.SaveFile) { IsRequired = true }],
        Operation = new AppOperation((ctx, values, _) => new CommandBuilder("photos", "file", "download")
            .Option("output", values.Required("output"))
            .Operand(values.Required("file"))
            .ForAccount(ctx, LibraryTimeout)),
        Present = json => new TaskResult
        {
            Headline = "Descarga completada",
            Facts = [new("Guardado en", Show.LocalPath(json.RequiredText("output"))), new("Tamaño", Show.Size(json.Integer("bytes")))],
        },
    };

    private static TaskDefinition Duplicates() => new(
        "duplicates",
        TaskSection.Photos,
        "Duplicados",
        "Copias idénticas de una misma foto. De cada grupo se conserva una, que sigue estando en todos sus álbumes. Las demás van a la papelera de Ente, donde puedes recuperarlas.",
        "Buscar duplicados")
    {
        UsesLibrary = true,
        CanStop = true,
        AllowsPartialResult = true,
        Operation = new AppOperation((ctx, _, _) => new CommandBuilder("photos", "duplicates", "list").Flag("all").ForAccount(ctx, LibraryTimeout)),
        Present = json =>
        {
            var groups = json.RequireItems().ToList();
            var rows = groups.Select(group =>
            {
                var files = group.Items("files");
                var kept = files.FirstOrDefault(file => file.Text("id") == group.Text("retainedId"));
                return new ResultRow(
                    [
                        kept.ValueKind == JsonValueKind.Object ? kept.Text("name") ?? Show.Dash : Show.Dash,
                        (files.Count - 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                        Show.SizeCell(group.Integer("reclaimableBytes")),
                        string.Join(", ", files.SelectMany(file => file.Items("albums")).Select(album => album.Text("name")).Distinct()),
                    ],
                    group)
                {
                    Group = $"{Show.Plural(files.Count - 1, "copia", "copias")} de más, recuperas {Show.SizeCell(group.Integer("reclaimableBytes"))}",
                    Photos =
                    [
                        .. files
                            .OrderByDescending(file => file.Text("id") == group.Text("retainedId"))
                            .Select(file => new PhotoRef(
                                group.RequiredText("retainedId"),
                                file.Text("name") ?? Show.Dash,
                                string.Join(", ", file.Items("albums").Select(album => album.Text("name"))),
                                Kind: IsVideoName(file.Text("name")) ? "video" : null,
                                group.Integer("sizeBytes"),
                                file.Text("id") == group.Text("retainedId") ? PhotoTag.Kept : PhotoTag.Discarded)),
                    ],
                };
            }).ToList();
            var reclaimable = groups.Sum(group => group.Integer("reclaimableBytes") ?? 0);
            return new TaskResult
            {
                Headline = rows.Count == 0 ? "No hay duplicados" : $"Puedes recuperar {Show.Size(reclaimable)}",
                Table = new ResultTable(
                    [new("Se conserva", 250), new("Copias de más", 105), new("Recuperas", 95), new("Álbumes", 180)],
                    rows,
                    Show.Plural(rows.Count, "grupo", "grupos")),
            };
        },
        Actions =
        [
            new("Mover copias a la papelera", SelectionNeed.Many)
            {
                IsDestructive = true,
                Operation = new AppOperation((ctx, _, rows) => RemoveDuplicates(rows).Flag("yes").ForAccount(ctx, ReviewTimeout))
                {
                    BuildPreview = (ctx, _, rows) => RemoveDuplicates(rows).Flag("dry-run").ForAccount(ctx, ReviewTimeout),
                    DescribePreview = json =>
                    [
                        new("Copias a la papelera", Show.Count(json.Texts("trashIds").Count)),
                        new("Espacio que recuperas", Show.Size(json.Integer("reclaimableBytes"))),
                    ],
                    Fingerprint = json => json.Texts("trashIds"),
                    Confirm = (_, _, rows) => new Confirmation("¿Mover las copias de más a la papelera?", "Mover a la papelera")
                    {
                        Details = [new("Grupos elegidos", Show.Count(rows.Count))],
                        Warning = "Se conserva una copia de cada foto. El espacio se libera cuando se vacía la papelera de Ente.",
                        IsDestructive = true,
                    },
                    DescribeSuccess = json => $"{Show.Plural(json.Texts("trashIds").Count, "copia movida", "copias movidas")} a la papelera.",
                },
            },
        ],
    };

    private static CommandBuilder RemoveDuplicates(IReadOnlyList<ResultRow> rows) =>
        new CommandBuilder("photos", "duplicates", "remove").Operands(rows.Select(row => row.Id));

    private static TaskDefinition Similar(TaskContext context) => new(
        "similar",
        TaskSection.Photos,
        "Fotos parecidas",
        "Fotos casi iguales, como las ráfagas. La app solo las enseña: para borrarlas usa Ente Photos. " + MachineLearningNote,
        "Buscar parecidas")
    {
        UsesLibrary = true,
        CanStop = true,
        AllowsPartialResult = true,
        Fields =
        [
            AlbumFilter,
            new("threshold", "Parecido", FieldKind.Choice)
            {
                Choices = [new("0.04", "Normal"), new("0.02", "Muy parecidas"), new("0.08", "Algo parecidas")],
            },
        ],
        Operation = new AppOperation((ctx, values, _) => new CommandBuilder("photos", "similar", "list")
            .Option("album", values["album"])
            .Option("threshold", values["threshold"])
            .Flag("all")
            .ForAccount(ctx, LibraryTimeout)),
        Present = json =>
        {
            var groups = json.RequireItems().ToList();
            var rows = groups.SelectMany((group, index) => group.Items("files").Select(file => new ResultRow(
                [
                    $"Grupo {index + 1}",
                    file.Text("name") ?? Show.Dash,
                    Show.PhotoDate(file.Text("dateTime"), file.Instant("createdAt"), context.Zone),
                    Show.SizeCell(file.Integer("sizeBytes")),
                    file.Flag("favorite") == true ? "Sí" : string.Empty,
                ],
                file)
                {
                    Group = $"Grupo {index + 1}: {Show.Plural(group.Items("files").Count, "foto", "fotos")}, {Show.SizeCell(group.Integer("sizeBytes"))}",
                    Photos = [Photo(file, context)],
                })).ToList();
            return new TaskResult
            {
                Table = new ResultTable(
                    [new("Grupo", 90), new("Nombre", 250), new("Fecha", 140), new("Tamaño", 90), new("Favorita", 80)],
                    rows,
                    $"{Show.Plural(groups.Count, "grupo", "grupos")}, {Show.Plural(rows.Count, "foto", "fotos")}"),
            };
        },
        Actions = FileActions,
    };

    private static TaskDefinition People() => new(
        "people",
        TaskSection.Photos,
        "Personas",
        "Personas que has nombrado en Ente Photos y en cuántas fotos salen. " + MachineLearningNote,
        "Cargar personas")
    {
        UsesLibrary = true,
        CanStop = true,
        AllowsPartialResult = true,
        Fields = [AlbumFilter],
        Operation = new AppOperation((ctx, values, _) =>
            new CommandBuilder("photos", "people", "list").Option("album", values["album"]).Flag("all").ForAccount(ctx, LibraryTimeout)),
        Present = json => AccountTasks.Table(
            json,
            [new("Nombre", 300), new("Fotos", 100), new("Oculta", 100)],
            row => [row.Text("name") ?? Show.Dash, Show.Count(row.Integer("fileCount")), Show.YesNo(row.Flag("hidden"))],
            count => Show.Plural(count, "persona", "personas")),
        Actions = [new("Ver fotos", SelectionNeed.One) { OpensTask = "files", Prefill = item => Fill("person", item.RequiredText("id")) }],
    };

    private static TaskDefinition Places() => new(
        "places",
        TaskSection.Photos,
        "Lugares",
        "Ciudades o países donde hiciste tus fotos. " + PlaceDataNote,
        "Cargar lugares")
    {
        UsesLibrary = true,
        CanStop = true,
        AllowsPartialResult = true,
        Fields = [AlbumFilter, new("countries", "Agrupar por países", FieldKind.Toggle)],
        Operation = new AppOperation((ctx, values, _) => new CommandBuilder("photos", "place", "list")
            .Option("album", values["album"])
            .Flag("countries", values.IsOn("countries"))
            .Flag("all")
            .ForAccount(ctx, LibraryTimeout)),
        Present = json => AccountTasks.Table(
            json,
            [new("Lugar", 260), new("País", 180), new("Fotos", 100)],
            row => [row.Text("name") ?? Show.Dash, row.Text("country") ?? row.Text("code") ?? Show.Dash, Show.Count(row.Integer("fileCount"))],
            count => Show.Plural(count, "lugar", "lugares")),
        Actions =
        [
            new("Ver fotos", SelectionNeed.One)
            {
                OpensTask = "files",
                Prefill = item => item.Text("code") is { } code ? Fill("country", code) : Fill("place", item.RequiredText("name")),
            },
        ],
    };

    private static TaskDefinition Discover() => new(
        "discover",
        TaskSection.Photos,
        "Categorías",
        "Capturas de pantalla, recibos, códigos QR y otras categorías que reconoce Ente. " + MachineLearningNote,
        "Cargar categorías")
    {
        UsesLibrary = true,
        CanStop = true,
        AllowsPartialResult = true,
        Fields = [AlbumFilter],
        Operation = new AppOperation((ctx, values, _) =>
            new CommandBuilder("photos", "discover", "list").Option("album", values["album"]).Flag("all").ForAccount(ctx, LibraryTimeout)),
        Present = json => AccountTasks.Table(
            json,
            [new("Categoría", 300), new("Fotos", 100)],
            row => [CategoryName(row.Text("name")), Show.Count(row.Integer("fileCount"))],
            count => Show.Plural(count, "categoría", "categorías")),
        Actions =
        [
            new("Ver fotos", SelectionNeed.One) { OpensTask = "files", Prefill = item => Fill("discover", item.RequiredText("name")) },
        ],
    };

    private static TaskDefinition Pending(TaskContext context) => new(
        "pending",
        TaskSection.Photos,
        "Subidas de invitados",
        "Fotos que otras personas han añadido con un enlace público que pide aprobación. Tú decides cuáles entran en el álbum. La CLI no permite verlas antes de aprobarlas: para eso usa Ente Photos.",
        "Consultar")
    {
        UsesLibrary = true,
        CanStop = true,
        AllowsPartialResult = true,
        Fields = [new("album", "Álbum", FieldKind.Text) { IsRequired = true, Hint = "Nombre exacto o ID." }],
        Operation = new AppOperation((ctx, values, _) =>
            new CommandBuilder("photos", "album", "pending", "list").Flag("all").Operand(values.Required("album")).ForAccount(ctx, LibraryTimeout)),
        Present = json => AccountTasks.Table(
            json,
            [new("Nombre", 270), new("Tipo", 90), new("Subido", 140), new("Tamaño", 90)],
            row =>
            [
                row.Text("name") ?? Show.Dash,
                FileType(row.Text("type")),
                Show.InstantCell(row.Instant("uploadedAt"), context.Zone),
                Show.SizeCell(row.Integer("sizeBytes")),
            ],
            count => Show.Plural(count, "subida pendiente", "subidas pendientes")),
        Actions =
        [
            ReviewPending(
                "approve",
                "Aprobar",
                "¿Añadir estas subidas al álbum?",
                "Las verán todas las personas que tengan acceso al álbum.",
                isDestructive: false,
                count => $"{Show.Plural(count, "subida aprobada", "subidas aprobadas")}."),
            ReviewPending(
                "reject",
                "Rechazar",
                "¿Rechazar estas subidas?",
                "No entrarán en el álbum e irán a la papelera de quien es dueño del álbum.",
                isDestructive: true,
                count => $"{Show.Plural(count, "subida rechazada", "subidas rechazadas")}."),
        ],
    };

    private static ResultAction ReviewPending(
        string verb,
        string label,
        string question,
        string warning,
        bool isDestructive,
        Func<int, string> success)
    {
        CommandBuilder Build(TaskValues values, IReadOnlyList<ResultRow> rows) =>
            new CommandBuilder("photos", "album", "pending", verb).Operand(values.Required("album")).Operands(rows.Select(row => row.Id));

        return new ResultAction(label, SelectionNeed.Many)
        {
            IsDestructive = isDestructive,
            Operation = new AppOperation((ctx, values, rows) => Build(values, rows).Flag("yes").ForAccount(ctx, ReviewTimeout))
            {
                BuildPreview = (ctx, values, rows) => Build(values, rows).Flag("dry-run").ForAccount(ctx, ReviewTimeout),
                DescribePreview = json => [new("Subidas", Show.Count(json.Texts("fileIds").Count))],
                Fingerprint = json => json.Texts("fileIds"),
                Confirm = (_, _, _) => new Confirmation(question, label) { Warning = warning, IsDestructive = isDestructive },
                DescribeSuccess = json => success(json.Texts("fileIds").Count),
            },
        };
    }

    private static TaskDefinition Memories(TaskContext context) => new(
        "memories",
        TaskSection.Photos,
        "Recuerdos de hoy",
        "Los recuerdos que Ente elegiría hoy: un día como hoy, viajes, personas… " + PlaceDataNote,
        "Ver recuerdos")
    {
        UsesLibrary = true,
        CanStop = true,
        AllowsPartialResult = true,
        Operation = new AppOperation((ctx, _, _) => new CommandBuilder("photos", "memories", "list").Flag("all").ForAccount(ctx, LibraryTimeout)),
        Present = json =>
        {
            var memories = json.RequireItems().ToList();
            var rows = memories.SelectMany(memory => memory.Items("files").Select(file => new ResultRow(
                [
                    memory.Text("title") ?? Show.Dash,
                    file.Text("name") ?? Show.Dash,
                    Show.PhotoDate(file.Text("dateTime"), file.Instant("createdAt"), context.Zone),
                ],
                file)
                {
                    Group = memory.Text("title") ?? Show.Dash,
                    Photos = [Photo(file, context)],
                })).ToList();
            return new TaskResult
            {
                Headline = memories.Count == 0 ? "Hoy no hay recuerdos" : null,
                Table = new ResultTable(
                    [new("Recuerdo", 230), new("Foto", 250), new("Fecha", 140)],
                    rows,
                    Show.Plural(memories.Count, "recuerdo", "recuerdos")),
            };
        },
        Actions = FileActions,
    };

    private static TaskDefinition Rewind() => new(
        "rewind",
        TaskSection.Photos,
        "Resumen del año",
        "Las cifras de Ente Rewind para un año de tus fotos. " + PlaceDataNote,
        "Ver resumen")
    {
        UsesLibrary = true,
        CanStop = true,
        AllowsPartialResult = true,
        Fields = [new("year", "Año", FieldKind.Number) { Minimum = 1900, Maximum = 2200, Hint = "Vacío: el año actual." }],
        Operation = new AppOperation((ctx, values, _) =>
            new CommandBuilder("photos", "rewind").Option("year", values["year"]).ForAccount(ctx, LibraryTimeout)),
        Present = PresentRewind,
        Actions =
        [
            new("Ver fotos de ese año", SelectionNeed.None)
            {
                OpensTask = "files",
                Prefill = item => Fill("year", $"{item.Integer("year")}"),
            },
        ],
    };

    private static TaskResult PresentRewind(JsonElement json)
    {
        var chapters = json.Object("chapters") ?? throw new CliFormatException("Falta el campo «chapters» en la respuesta de la CLI.");
        var facts = new List<Fact>();
        AddChapter("totals", chapter => new("Fotos y vídeos", Show.Count(chapter.Integer("files"))));
        AddChapter("busiestDay", chapter => new("Día con más fotos", $"{Show.Day(chapter.Text("date"))} ({Show.Count(chapter.Integer("fileCount"))})"));
        AddChapter("weeklyHabit", chapter => new("Cuándo haces más fotos", $"{Weekday(chapter.Text("weekday"))}, sobre las {chapter.Integer("hour")}:00"));
        AddChapter("favorites", chapter => new("Favoritas", Show.Count(chapter.Integer("fileCount"))));
        AddChapter("places", chapter => new("Ciudades destacadas", Names(chapter.Items("cities"))));
        AddChapter("tour", chapter => new(
            "Viajes",
            $"{Show.Plural(chapter.Integer("cityCount") ?? 0, "ciudad", "ciudades")} en {Show.Plural(chapter.Integer("countryCount") ?? 0, "país", "países")}"));
        AddChapter("peopleRace", chapter => new("Personas que más salen", Names(chapter.Items("people"))));
        AddChapter("newFaces", chapter => new("Caras nuevas", Show.Count(chapter.Integer("count"))));
        return new TaskResult
        {
            Headline = facts.Count == 0 ? "No hay fotos suficientes para un resumen" : $"Tu {json.Integer("year")}",
            Facts = facts,
        };

        void AddChapter(string name, Func<JsonElement, Fact> describe)
        {
            if (chapters.Object(name) is { } chapter)
            {
                facts.Add(describe(chapter));
            }
        }
    }

    private static string Names(IEnumerable<JsonElement> items) =>
        string.Join(", ", items.Select(item => $"{item.Text("name")} ({Show.Count(item.Integer("fileCount"))})"));

    private static string Weekday(string? name) => name switch
    {
        "monday" => "Lunes",
        "tuesday" => "Martes",
        "wednesday" => "Miércoles",
        "thursday" => "Jueves",
        "friday" => "Viernes",
        "saturday" => "Sábado",
        "sunday" => "Domingo",
        _ => name ?? Show.Missing,
    };

    // «duplicates list» no dice el tipo de archivo y un vídeo no se puede enseñar como foto.
    private static bool IsVideoName(string? name) =>
        Path.GetExtension(name)?.ToLowerInvariant() is ".mp4" or ".mov" or ".m4v" or ".avi" or ".mkv" or ".webm" or ".3gp" or ".mts" or ".wmv";

    private static string CategoryName(string? name) =>
        name is null ? Show.Dash : Categories.GetValueOrDefault(name, name);

    private static string FileType(string? type) => type switch
    {
        "image" => "Foto",
        "video" => "Vídeo",
        "livephoto" => "Live Photo",
        _ => type ?? Show.Dash,
    };

    private static string Coordinates(JsonElement file)
    {
        if (file.Object("location") is not { } location
            || !location.TryGetProperty("latitude", out var latitude)
            || !location.TryGetProperty("longitude", out var longitude))
        {
            return Show.Missing;
        }

        return $"{latitude.GetRawText()}, {longitude.GetRawText()}";
    }

    private static string? CoordinatesRule(string text)
    {
        const string message = "Usa el formato latitud,longitud con punto decimal. Ejemplo: 40.4168,-3.7038.";
        var parts = text.Split(',');
        return parts.Length == 2 && IsWithin(parts[0], 90) && IsWithin(parts[1], 180) ? null : message;

        static bool IsWithin(string part, double limit) =>
            double.TryParse(
                part,
                System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint,
                System.Globalization.CultureInfo.InvariantCulture,
                out var value)
            && Math.Abs(value) <= limit;
    }

    private static IReadOnlyDictionary<string, string> PrefillDownload(JsonElement file)
    {
        var name = file.Text("name") ?? "archivo";
        return new Dictionary<string, string>
        {
            ["file"] = file.RequiredText("id"),
            ["output"] = file.Text("type") == "livephoto" ? Path.ChangeExtension(name, ".zip") : name,
        };
    }

    private static Dictionary<string, string> Fill(string key, string value) => new() { [key] = value };
}
