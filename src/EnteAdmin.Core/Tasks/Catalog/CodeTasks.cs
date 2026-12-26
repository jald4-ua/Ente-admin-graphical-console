using EnteAdmin.Core.Cli;

namespace EnteAdmin.Core.Tasks.Catalog;

/// <summary>Códigos de Ente Auth. La app solo ve los nombres; el código aparece en la ventana de la CLI.</summary>
internal static class CodeTasks
{
    public static IEnumerable<TaskDefinition> Create() => [List()];

    private static TaskDefinition List() => new(
        "codes",
        TaskSection.Codes,
        "Tus códigos",
        "Servicios que tienes en Ente Auth. Al elegir uno, su código se muestra solo en la ventana de la CLI. Necesita una sesión aparte en Ente Auth.",
        "Buscar")
    {
        App = CliApp.Auth,
        CanStop = true,
        Fields =
        [
            new("search", "Texto", FieldKind.Text) { Hint = "Servicio o cuenta. Vacío: todos." },
            new("website", "Página web", FieldKind.Text) { IsAdvanced = true, Placeholder = "ejemplo.com" },
        ],
        Operation = new AppOperation((ctx, values, _) => new CommandBuilder("auth", "code", "list")
            .Option("search", values["search"])
            .Option("website", values["website"])
            .Flag("all")
            .ForAccount(ctx, TimeSpan.FromMinutes(5))),
        Present = json => AccountTasks.Table(
            json,
            [new("Servicio", 220), new("Cuenta", 260), new("Tipo", 90)],
            row =>
            [
                row.Text("issuer") is { Length: > 0 } issuer ? issuer : row.Text("name") ?? Show.Dash,
                row.Text("accountName") ?? Show.Dash,
                row.Text("type")?.ToUpperInvariant() ?? Show.Dash,
            ],
            count => Show.Plural(count, "código", "códigos")),
        Actions =
        [
            new("Mostrar código en la ventana de la CLI", SelectionNeed.One)
            {
                WhyNot = (_, row) => row.Source.Text("type") == "hotp" ? "La CLI todavía no muestra códigos de tipo HOTP." : null,
                Operation = new WindowOperation((ctx, _, rows) => new CommandBuilder("auth", "code", "view").Operand(rows[0].Id).ForAccountWindow(ctx))
                {
                    Closing = WindowClosing.WhenDismissed,
                    DoneMessage = "Ventana cerrada.",
                },
            },
        ],
    };
}
