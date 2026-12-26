using EnteAdmin.Core.Cli;

namespace EnteAdmin.Core.Tasks.Catalog;

/// <summary>Copias en este equipo de las fotos y de los códigos de Ente Auth.</summary>
internal static class BackupTasks
{
    // Una biblioteca completa puede tardar horas. Si se corta, la siguiente copia continúa donde iba.
    private static readonly TimeSpan ExportTimeout = TimeSpan.FromHours(48);

    public static IEnumerable<TaskDefinition> Create() => [Photos(), Codes()];

    private static TaskDefinition Photos() => new(
        "export",
        TaskSection.Backups,
        "Copia de tus fotos",
        "Descarga los originales a una carpeta, organizados por álbumes. Las siguientes veces solo baja lo nuevo, y lo que borres en Ente pasa a la subcarpeta Trash. Los archivos quedan sin cifrar: usa un disco que solo controles tú. No copia la configuración ni la base de datos del servidor.",
        "Revisar copia…")
    {
        UsesLibrary = true,
        CanStop = true,
        AllowsPartialResult = true,
        Fields =
        [
            new("destination", "Carpeta de la copia", FieldKind.Folder)
            {
                IsRequired = true,
                Hint = "Una carpeta vacía o la de una copia anterior.",
            },
            new("albums", "Solo estos álbumes", FieldKind.Lines) { IsAdvanced = true, MaxLength = 5000, Hint = "Uno por línea, con su nombre exacto. Vacío: todos." },
            new("excluded", "Dejar fuera estos álbumes", FieldKind.Lines) { IsAdvanced = true, MaxLength = 5000, Hint = "Uno por línea." },
            new("excludeShared", "No copiar álbumes de otras personas", FieldKind.Toggle) { IsAdvanced = true },
            new("excludeHidden", "No copiar álbumes ocultos", FieldKind.Toggle) { IsAdvanced = true },
            new("hardlinks", "No repetir en disco las fotos que están en varios álbumes", FieldKind.Toggle)
            {
                IsAdvanced = true,
                Hint = "Usa enlaces: si editas una copia, cambian todas. Requiere un disco NTFS.",
            },
            new("adopt", "Continuar una copia existente", FieldKind.Toggle)
            {
                IsAdvanced = true,
                Hint = "Para copias hechas con la CLI antigua o con Ente Desktop, o si moviste la carpeta.",
            },
            new("jobs", "Descargas a la vez", FieldKind.Number) { IsAdvanced = true, Minimum = 1, Maximum = 16, Hint = "Vacío: 16. Bájalo si tu conexión se resiente." },
        ],
        Operation = new AppOperation((ctx, values, _) => new CommandBuilder("photos", "export")
            .Options("album", values.Lines("albums"))
            .Options("exclude-album", values.Lines("excluded"))
            .Flag("exclude-shared", values.IsOn("excludeShared"))
            .Flag("exclude-hidden", values.IsOn("excludeHidden"))
            .Flag("hardlinks", values.IsOn("hardlinks"))
            .Flag("adopt", values.IsOn("adopt"))
            .Option("jobs", values["jobs"])
            .Operand(values.Required("destination"))
            .ForAccount(ctx, ExportTimeout))
        {
            Confirm = (ctx, values, _) => new Confirmation("¿Empezar la copia?", "Empezar copia")
            {
                Details =
                [
                    new("Cuenta", ctx.AccountAlias),
                    new("Carpeta", values.Required("destination")),
                    new("Álbumes", values.Lines("albums") is { Count: > 0 } albums ? string.Join(", ", albums) : "Todos"),
                    .. values.Lines("excluded") is { Count: > 0 } excluded ? [new Fact("Se dejan fuera", string.Join(", ", excluded))] : Array.Empty<Fact>(),
                ],
                Warning = "Las fotos se guardan sin cifrar en esa carpeta. Puedes detener la copia cuando quieras y continuarla otro día.",
            },
        },
        Present = json =>
        {
            var copies = json.Object("copies");
            var changes = json.Object("changes");
            var failures = json.Object("failures");
            return new TaskResult
            {
                Headline = json.Flag("complete") == true ? "Copia completa" : "Copia incompleta",
                Facts =
                [
                    new("Carpeta", Show.LocalPath(json.RequiredText("output"))),
                    new("Fotos y vídeos distintos", Show.Count(json.Integer("files"))),
                    new("Archivos en la copia", $"{Show.Count(copies?.Integer("completed"))} de {Show.Count(copies?.Integer("expected"))}"),
                    new("Nuevos esta vez", Show.Count(changes?.Integer("exported"))),
                    new("Movidos a Trash", Show.Count(changes?.Integer("movedToTrash"))),
                    new("Con problemas", Show.Count(failures?.Integer("total"))),
                ],
            };
        },
    };

    private static TaskDefinition Codes() => new(
        "auth-export",
        TaskSection.Backups,
        "Copia de tus códigos 2FA",
        "Guarda una copia cifrada de los códigos de Ente Auth. La contraseña de la copia la eliges en la ventana de la CLI. Sin ella no podrás abrirla: guárdala en un sitio seguro.",
        "Continuar en la CLI")
    {
        App = CliApp.Auth,
        Fields = [new("directory", "Carpeta de la copia", FieldKind.Folder) { IsRequired = true }],
        Operation = new WindowOperation((ctx, values, _) =>
            new CommandBuilder("auth", "export").Operand(values.Required("directory")).ForAccountWindow(ctx))
        {
            Closing = WindowClosing.WhenDismissed,
            DoneMessage = "Copia cifrada guardada en la carpeta que elegiste.",
        },
    };
}
