using EnteAdmin.Core.Cli;

namespace EnteAdmin.Core.Tasks.Catalog;

/// <summary>Correo de prueba del servidor y servicios públicos de Ente que no usan tu cuenta.</summary>
internal static class ToolTasks
{
    public static IEnumerable<TaskDefinition> Create() => [TestEmail(), CreatePaste(), ReadPaste(), Feedback()];

    private static TaskDefinition TestEmail() => new(
        "test-email",
        TaskSection.Tools,
        "Correo de prueba",
        "Pide a tu servidor que envíe un mensaje de prueba. Que lo acepte no garantiza que llegue: compruébalo en el buzón.",
        "Revisar envío…")
    {
        Fields =
        [
            new("to", "Para", FieldKind.Email) { IsRequired = true, Placeholder = "persona@ejemplo.com" },
            new("from", "De", FieldKind.Email) { IsRequired = true, Hint = "Tu servidor puede sustituirlo por el remitente que tenga configurado." },
        ],
        Operation = new AppOperation((ctx, values, _) => new CommandBuilder("admin", "email", "test")
            .Option("to", values.Required("to"))
            .Option("from", values.Required("from"))
            .ForAccount(ctx))
        {
            Confirm = (ctx, values, _) => new Confirmation("¿Enviar el correo de prueba?", "Enviar")
            {
                Details = [new("Para", values.Required("to")), new("De", values.Required("from")), new("Servidor", ctx.Server)],
            },
            DescribeSuccess = _ => "El servidor aceptó el envío. Mira si llega al buzón, también en la carpeta de correo no deseado.",
        },
    };

    private static TaskDefinition CreatePaste() => new(
        "paste-create",
        TaskSection.Tools,
        "Nota de un solo uso",
        "Crea un enlace cifrado que se puede abrir una sola vez y caduca a las 24 horas. Usa el servicio público de Ente (paste.ente.com), no tu servidor. Quien tenga el enlace podrá leer el texto.",
        "Revisar nota…")
    {
        Fields = [new("text", "Texto", FieldKind.Lines) { IsRequired = true, MaxLength = 4000, Hint = "4000 caracteres como mucho." }],
        Operation = new AppOperation((_, values, _) =>
            // El texto va por la entrada estándar para que no aparezca en la lista de procesos de Windows.
            new CommandBuilder("paste", "create").Option("input", "-").WithoutAccount() with { StandardInput = values.Required("text") })
        {
            Confirm = (_, values, _) => new Confirmation("¿Crear el enlace?", "Crear enlace")
            {
                Details = [new("Longitud", Show.Plural(values.Required("text").Length, "carácter", "caracteres")), new("Servicio", "paste.ente.com")],
                Warning = "El texto se cifra en este equipo antes de enviarlo. La clave va dentro del enlace.",
            },
        },
        Present = json => new TaskResult { Headline = "Enlace creado", Facts = [new("Enlace", json.RequiredText("url"))] },
    };

    private static TaskDefinition ReadPaste() => new(
        "paste-read",
        TaskSection.Tools,
        "Abrir una nota de un solo uso",
        "Muestra el texto en la ventana de la CLI. Al abrirla se borra para siempre, aunque la contraseña sea incorrecta: copia lo que necesites antes de cerrar.",
        "Revisar…")
    {
        Fields =
        [
            new("url", "Enlace completo", FieldKind.Text)
            {
                IsRequired = true,
                MaxLength = 500,
                Hint = "Incluye la parte que va detrás de #.",
                ExtraRule = url => Uri.TryCreate(url, UriKind.Absolute, out var parsed) && parsed.Scheme == Uri.UriSchemeHttps && parsed.Fragment.Length > 1
                    ? null
                    : "Pega el enlace https:// completo, con la parte que va detrás de #.",
            },
        ],
        Operation = new WindowOperation((_, values, _) => new CommandBuilder("paste", "consume").Operand(values.Required("url")).WithoutAccountWindow())
        {
            Closing = WindowClosing.WhenDismissed,
            DoneMessage = "Ventana cerrada. La nota ya no existe en el servidor.",
            Confirm = (_, _, _) => new Confirmation("¿Abrir la nota ahora?", "Abrir en la CLI")
            {
                Warning = "Solo se puede abrir una vez. Después de esto nadie más podrá leerla.",
                IsDestructive = true,
            },
        },
    };

    private static TaskDefinition Feedback() => new(
        "feedback",
        TaskSection.Tools,
        "Comentarios para Ente",
        "Envía un mensaje al equipo de Ente sobre su CLI. No es para esta app ni para tu servidor.",
        "Revisar mensaje…")
    {
        Fields = [new("message", "Mensaje", FieldKind.Lines) { IsRequired = true, MaxLength = 2000, Hint = "No incluyas contraseñas ni datos personales." }],
        Operation = new AppOperation((_, values, _) =>
            new CommandBuilder("feedback").Option("input", "-").WithoutAccount() with { StandardInput = values.Required("message") })
        {
            Confirm = (_, values, _) => new Confirmation("¿Enviar este mensaje a Ente?", "Enviar")
            {
                Details = [new("Mensaje", values.Required("message"))],
                Warning = "Se envía a la empresa Ente junto con la versión de la CLI y de Windows.",
            },
            DescribeSuccess = _ => "Mensaje enviado a Ente.",
        },
    };
}
