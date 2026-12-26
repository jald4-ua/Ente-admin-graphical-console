using System.Text.Json;
using EnteAdmin.Core.Cli;
using EnteAdmin.Core.Domain;

namespace EnteAdmin.Core.Tasks.Catalog;

/// <summary>Mi cuenta: espacio, acceso, familia y sesiones guardadas en este equipo.</summary>
internal static class AccountTasks
{
    private static readonly FieldSpec AppField = new("app", "App", FieldKind.Choice)
    {
        IsRequired = true,
        Choices = [new("photos", "Ente Photos"), new("auth", "Ente Auth"), new("locker", "Ente Locker")],
    };

    public static IEnumerable<TaskDefinition> Create(TaskContext context) =>
    [
        Usage(context),
        Sessions(context),
        TwoFactor(),
        EmailCode(),
        ChangeEmail(),
        RecoveryKey(),
        VerificationId(),
        Family(context),
        InviteToFamily(),
        LimitFamilyMember(),
        Referrals(),
        ChangeReferralCode(),
        ClaimReferralCode(),
        SavedAccounts(context),
        RenameAccount(context),
        Login(),
        CreateAccount(),
        LockerUsage(),
    ];

    private static TaskDefinition Usage(TaskContext context) => new(
        "usage",
        TaskSection.Account,
        "Espacio usado",
        "Cuánto ocupan tus fotos y cuánto te queda. Solo de tu cuenta: la CLI no da este dato de otras personas.",
        "Actualizar")
    {
        RunsOnOpen = true,
        Operation = new AppOperation((ctx, _, _) => new CommandBuilder("photos", "usage").ForAccount(ctx)),
        Present = json => new TaskResult
        {
            Headline = $"{Show.Size(json.Integer("userStorage"))} usados",
            Facts =
            [
                new("Libre para ti", Show.Size(json.Integer("userAvailableStorage"))),
                new("Cuota total", Show.Size(json.Integer("storageLimit"))),
                new("Fotos y vídeos", Show.Count(json.Integer("userFileCount"))),
                new("Plan", Show.Size(json.Integer("planStorage"))),
                new("Espacio extra", Show.Size(json.Integer("bonusStorage"))),
                new("Plan activo", Show.YesNo(json.Flag("planActive"))),
                new("Vencimiento", Show.Instant(json.Instant("planExpiresAt"), context.Zone)),
                new("Familia", json.Object("family") is null ? "No" : "Sí"),
            ],
        },
    };

    private static TaskDefinition LockerUsage() => new(
        "locker-usage",
        TaskSection.Account,
        "Uso de Ente Locker",
        "Archivos y espacio de Ente Locker. Necesita una sesión aparte en esa app.",
        "Consultar")
    {
        App = CliApp.Locker,
        Operation = new AppOperation((ctx, _, _) => new CommandBuilder("locker", "usage").ForAccount(ctx)),
        Present = json => new TaskResult
        {
            Headline = $"{Show.Size(json.Integer("userStorage"))} usados",
            Facts =
            [
                new("Tus archivos", Show.Count(json.Integer("userFileCount"))),
                new("Límite de archivos", Show.Count(json.Integer("fileLimit"))),
                new("Archivos que te quedan", Show.Count(json.Integer("remainingFileCount"))),
                new("Límite de espacio", Show.Size(json.Integer("storageLimit"))),
                new("Espacio que te queda", Show.Size(json.Integer("remainingStorage"))),
            ],
        },
    };

    private static TaskDefinition Sessions(TaskContext context) => new(
        "sessions",
        TaskSection.Account,
        "Dispositivos conectados",
        "Sesiones abiertas en tu cuenta. Si no reconoces alguna, ciérrala y cambia la contraseña en la app de Ente.",
        "Consultar")
    {
        Fields = [AppField],
        Operation = new AppOperation((ctx, values, _) =>
            new CommandBuilder("account", "session", "list").Option("app", values.Required("app")).Flag("all").ForAccount(ctx)),
        Present = json => Table(
            json,
            [new("Dispositivo", 210), new("Último uso", 140), new("Inicio", 140), new("IP", 130)],
            row =>
            [
                (row.Text("device") ?? Show.Dash) + (row.Flag("current") == true ? " (esta CLI)" : string.Empty),
                Show.InstantCell(row.Instant("lastUsedAt"), context.Zone),
                Show.InstantCell(row.Instant("createdAt"), context.Zone),
                row.Text("ip") ?? Show.Dash,
            ],
            count => Show.Plural(count, "sesión abierta", "sesiones abiertas")),
        Actions =
        [
            new("Cerrar sesión", SelectionNeed.One)
            {
                IsDestructive = true,
                WhyNot = (_, row) => row.Source.Flag("current") == true
                    ? "Es la sesión de esta CLI. Se cierra desde «Cuentas en este equipo»."
                    : null,
                Operation = new AppOperation((ctx, values, rows) =>
                    new CommandBuilder("account", "session", "revoke")
                        .Option("app", values.Required("app"))
                        .Flag("yes")
                        .Operand(rows[0].Id)
                        .ForAccount(ctx))
                {
                    Confirm = (_, _, rows) => new Confirmation("¿Cerrar esta sesión?", "Cerrar sesión")
                    {
                        Details = [new("Dispositivo", rows[0].Cells[0]), new("Último uso", rows[0].Cells[1]), new("IP", rows[0].Cells[3])],
                        Warning = "Ese dispositivo tendrá que volver a iniciar sesión.",
                        IsDestructive = true,
                    },
                    DescribeSuccess = _ => "Sesión cerrada.",
                },
            },
        ],
    };

    private static TaskDefinition TwoFactor() => new(
        "two-factor",
        TaskSection.Account,
        "Verificación en dos pasos",
        "Pide un código de tu app de autenticación al entrar en tu cuenta.",
        "Consultar estado")
    {
        RunsOnOpen = true,
        Operation = new AppOperation((ctx, _, _) => new CommandBuilder("account", "totp", "status").ForAccount(ctx)),
        Present = json => new TaskResult { Headline = json.Flag("totpEnabled") == true ? "Activada" : "Desactivada" },
        Actions =
        [
            new("Activar…", SelectionNeed.None)
            {
                IsVisible = json => json.Flag("totpEnabled") == false,
                Operation = new WindowOperation((ctx, _, _) => new CommandBuilder("account", "totp", "enable").ForAccountWindow(ctx))
                {
                    DoneMessage = "Verificación en dos pasos activada.",
                },
            },
            new("Desactivar", SelectionNeed.None)
            {
                IsDestructive = true,
                IsVisible = json => json.Flag("totpEnabled") == true,
                Operation = new AppOperation((ctx, _, _) => new CommandBuilder("account", "totp", "disable").Flag("yes").ForAccount(ctx))
                {
                    Confirm = (ctx, _, _) => new Confirmation("¿Desactivar la verificación en dos pasos?", "Desactivar")
                    {
                        Details = [new("Cuenta", ctx.AccountAlias)],
                        Warning = "Bastará la contraseña para entrar en tu cuenta, que además es administradora del servidor.",
                        IsDestructive = true,
                    },
                    DescribeSuccess = _ => "Verificación en dos pasos desactivada.",
                },
            },
        ],
    };

    private static TaskDefinition EmailCode() => new(
        "email-code",
        TaskSection.Account,
        "Código por correo al entrar",
        "Pide un código enviado a tu correo en cada inicio de sesión.",
        "Consultar estado")
    {
        RunsOnOpen = true,
        Operation = new AppOperation((ctx, _, _) => new CommandBuilder("account", "email-mfa", "status").ForAccount(ctx)),
        Present = json => new TaskResult { Headline = json.Flag("emailMfaEnabled") == true ? "Activado" : "Desactivado" },
        Actions =
        [
            new("Activar", SelectionNeed.None)
            {
                IsVisible = json => json.Flag("emailMfaEnabled") == false,
                Operation = new AppOperation((ctx, _, _) => new CommandBuilder("account", "email-mfa", "enable").ForAccount(ctx))
                {
                    Confirm = (ctx, _, _) => new Confirmation("¿Pedir un código por correo al entrar?", "Activar")
                    {
                        Details = [new("Cuenta", ctx.AccountAlias)],
                        Warning = "Actívalo solo si tu servidor envía correos. Si no los envía, no recibirás el código y no podrás entrar. Compruébalo antes en Herramientas → Correo de prueba.",
                        IsDestructive = true,
                    },
                    DescribeSuccess = _ => "Desde ahora se pedirá un código por correo en cada inicio de sesión.",
                },
            },
            new("Desactivar", SelectionNeed.None)
            {
                IsDestructive = true,
                IsVisible = json => json.Flag("emailMfaEnabled") == true,
                Operation = new AppOperation((ctx, _, _) => new CommandBuilder("account", "email-mfa", "disable").Flag("yes").ForAccount(ctx))
                {
                    Confirm = (ctx, _, _) => new Confirmation("¿Dejar de pedir el código por correo?", "Desactivar")
                    {
                        Details = [new("Cuenta", ctx.AccountAlias)],
                        IsDestructive = true,
                    },
                    DescribeSuccess = _ => "Ya no se pedirá el código por correo.",
                },
            },
        ],
    };

    private static TaskDefinition ChangeEmail() => new(
        "change-email",
        TaskSection.Account,
        "Cambiar tu correo",
        "Ente enviará un código a la dirección nueva y lo escribirás en la ventana de la CLI. Necesita que tu servidor envíe correos.",
        "Revisar cambio…")
    {
        Fields = [new("email", "Correo nuevo", FieldKind.Email) { IsRequired = true, Placeholder = "persona@ejemplo.com" }],
        Operation = new WindowOperation((ctx, values, _) =>
            new CommandBuilder("account", "change-email").Option("email", values.Required("email")).ForAccountWindow(ctx))
        {
            AffectsAccounts = true,
            DoneMessage = "Correo cambiado.",
            Confirm = (ctx, values, _) => new Confirmation("¿Cambiar el correo de tu cuenta?", "Continuar en la CLI")
            {
                Details = [new("Cuenta", ctx.AccountAlias), new("Correo nuevo", values.Required("email"))],
                Warning = "A partir de ahora entrarás con el correo nuevo en todas las apps de Ente.",
            },
        },
    };

    private static TaskDefinition RecoveryKey() => new(
        "recovery-key",
        TaskSection.Account,
        "Clave de recuperación",
        "Son 24 palabras que permiten recuperar tu cuenta si olvidas la contraseña. Se muestran solo en la ventana de la CLI: la app no las ve ni las guarda. Apúntalas en papel y no las compartas con nadie.",
        "Mostrar en la ventana de la CLI")
    {
        Operation = new WindowOperation((ctx, _, _) => new CommandBuilder("account", "recovery-key").ForAccountWindow(ctx))
        {
            Closing = WindowClosing.WhenDismissed,
            DoneMessage = "Ventana cerrada. La clave no ha quedado guardada en la app.",
        },
    };

    private static TaskDefinition VerificationId() => new(
        "verification-id",
        TaskSection.Account,
        "ID de verificación",
        "Palabras públicas para comprobar que compartes con la persona correcta. Compáralas con las que ella ve en su app de Ente. No es un secreto.",
        "Mostrar")
    {
        Operation = new AppOperation((ctx, _, _) => new CommandBuilder("account", "verification-id").ForAccount(ctx)),
        Present = json => new TaskResult { Facts = [new("Tu ID", json.RequiredText("verificationId"))] },
    };

    private static TaskDefinition Family(TaskContext context) => new(
        "family",
        TaskSection.Account,
        "Familia",
        "Comparte tu espacio con otras cuentas. Ente solo permite crear una familia con un plan de pago.",
        "Consultar")
    {
        RunsOnOpen = true,
        Operation = new AppOperation((ctx, _, _) => new CommandBuilder("account", "family", "view").ForAccount(ctx)),
        Present = json => PresentFamily(json, context),
        Actions =
        [
            new("Crear familia", SelectionNeed.None)
            {
                IsVisible = json => json.ValueKind == JsonValueKind.Null,
                Operation = new AppOperation((ctx, _, _) => new CommandBuilder("account", "family", "create").ForAccount(ctx))
                {
                    Confirm = (ctx, _, _) => new Confirmation("¿Crear una familia?", "Crear familia")
                    {
                        Details = [new("Administrador", ctx.AccountAlias)],
                    },
                    DescribeSuccess = _ => "Familia creada.",
                },
            },
            new("Invitar…", SelectionNeed.None)
            {
                IsVisible = json => json.ValueKind == JsonValueKind.Object,
                OpensTask = "family-invite",
            },
            new("Cambiar límite…", SelectionNeed.One)
            {
                OpensTask = "family-limit",
                Prefill = member => new Dictionary<string, string> { ["member"] = member.RequiredText("email") },
            },
            new("Quitar de la familia", SelectionNeed.One)
            {
                IsDestructive = true,
                WhyNot = (_, row) => row.Source.Flag("admin") == true ? "No se puede quitar a quien administra la familia." : null,
                Operation = new AppOperation((ctx, _, rows) =>
                    new CommandBuilder("account", "family", "member", "remove").Flag("yes").Operand(rows[0].Id).ForAccount(ctx))
                {
                    Confirm = (_, _, rows) => new Confirmation("¿Quitar a esta persona de la familia?", "Quitar")
                    {
                        Details = [new("Persona", rows[0].Cells[0]), new("Espacio que usa", rows[0].Cells[2])],
                        Warning = "Volverá a su propio plan. Sus fotos se conservan, pero no podrá subir más si no le caben.",
                        IsDestructive = true,
                    },
                    DescribeSuccess = _ => "Persona quitada de la familia.",
                },
            },
            new("Salir de la familia", SelectionNeed.None)
            {
                IsDestructive = true,
                IsVisible = json => json.ValueKind == JsonValueKind.Object,
                Operation = new AppOperation((ctx, _, _) => new CommandBuilder("account", "family", "leave").Flag("yes").ForAccount(ctx))
                {
                    Confirm = (ctx, _, _) => new Confirmation("¿Salir de la familia?", "Salir")
                    {
                        Details = [new("Cuenta", ctx.AccountAlias)],
                        Warning = "Volverás a tu propio plan. Quien administra la familia no puede salir de ella.",
                        IsDestructive = true,
                    },
                    DescribeSuccess = _ => "Has salido de la familia.",
                },
            },
        ],
    };

    private static TaskResult PresentFamily(JsonElement json, TaskContext context)
    {
        if (json.ValueKind == JsonValueKind.Null)
        {
            return new TaskResult { Headline = "No estás en ninguna familia" };
        }

        json.RequireObject();
        var rows = json.Items("members").Select(member => new ResultRow(
            [
                member.Text("email") ?? Show.Dash,
                member.Text("status") switch
                {
                    "admin" => "Administra",
                    "member" => "Miembro",
                    "invited" => "Invitación enviada",
                    var other => other ?? Show.Dash,
                },
                Show.SizeCell(member.Integer("usedStorage")),
                member.Integer("storageLimit") is { } limit ? StorageQuota.FormatRounded(limit) : "Sin límite",
            ],
            member)).ToList();
        return new TaskResult
        {
            Facts =
            [
                new("Usado entre todos", Show.Size(json.Integer("usedStorage"))),
                new("Total", Show.Size(json.Integer("storageLimit"))),
                new("Vencimiento", Show.Instant(json.Instant("expiresAt"), context.Zone)),
            ],
            Table = new ResultTable(
                [new("Persona", 250), new("Estado", 140), new("Usa", 100), new("Límite", 110)],
                rows,
                Show.Plural(rows.Count, "persona", "personas")),
        };
    }

    private static TaskDefinition InviteToFamily() => new(
        "family-invite",
        TaskSection.Account,
        "Invitar a la familia",
        "La persona ya debe tener cuenta en tu servidor y recibirá la invitación por correo.",
        "Revisar invitación…")
    {
        ParentId = "family",
        Fields = [new("email", "Correo de la persona", FieldKind.Email) { IsRequired = true, Placeholder = "persona@ejemplo.com" }],
        Operation = new AppOperation((ctx, values, _) =>
            new CommandBuilder("account", "family", "member", "add").Operand(values.Required("email")).ForAccount(ctx))
        {
            Confirm = (_, values, _) => new Confirmation("¿Enviar la invitación?", "Invitar")
            {
                Details = [new("Persona", values.Required("email"))],
                Warning = "Podrá usar el espacio de la familia cuando acepte.",
            },
            DescribeSuccess = _ => "Invitación enviada.",
        },
    };

    private static TaskDefinition LimitFamilyMember() => new(
        "family-limit",
        TaskSection.Account,
        "Límite de una persona",
        "Cuánto espacio de la familia puede usar esta persona. No puede ser menor de lo que ya usa.",
        "Revisar límite…")
    {
        ParentId = "family",
        Fields =
        [
            new("member", "Persona", FieldKind.Email) { IsRequired = true },
            new("storage", "Límite nuevo", FieldKind.Size) { Units = ["GB", "TB"], Placeholder = "Ej.: 100", Hint = "Déjalo vacío para quitar el límite." },
        ],
        Operation = new AppOperation((ctx, values, _) =>
            new CommandBuilder("account", "family", "member", "set-limit")
                .Option("storage", values["storage"])
                .Flag("no-limit", values["storage"] is null)
                .Operand(values.Required("member"))
                .ForAccount(ctx))
        {
            Confirm = (_, values, _) => new Confirmation("¿Cambiar el límite?", "Aplicar cambio")
            {
                Details = [new("Persona", values.Required("member")), new("Límite nuevo", values["storage"] ?? "Sin límite")],
            },
            DescribeSuccess = _ => "Límite cambiado.",
        },
    };

    private static TaskDefinition Referrals() => new(
        "referrals",
        TaskSection.Account,
        "Recomendaciones",
        "Tu código para recomendar Ente y el espacio extra que has ganado. Pensado para el servicio público de Ente; en un servidor propio puede no estar activo.",
        "Consultar")
    {
        Operation = new AppOperation((ctx, _, _) => new CommandBuilder("account", "referral", "view").ForAccount(ctx)),
        Present = json => new TaskResult
        {
            Facts =
            [
                new("Tu código", json.Text("code") is { Length: > 0 } code ? code : Show.Missing),
                new("Recomendaciones activas", Show.YesNo(json.Flag("isEnabled"))),
                new("Personas que lo usaron", Show.Count(json.Integer("refCount"))),
                new("De ellas, con plan de pago", Show.Count(json.Integer("refUpgradeCount"))),
                new("Espacio ganado", Show.Size(json.Integer("earnedStorage"))),
                new("Puedes aplicar un código", Show.YesNo(json.Flag("enableApplyCode"))),
                new("Cambios de código que quedan", Show.Count(json.Integer("remainingCodeChangeAttempts"))),
            ],
        },
        Actions =
        [
            new("Cambiar mi código…", SelectionNeed.None) { OpensTask = "referral-change" },
            new("Aplicar un código…", SelectionNeed.None)
            {
                IsVisible = json => json.Flag("enableApplyCode") == true,
                OpensTask = "referral-claim",
            },
        ],
    };

    private static FieldSpec ReferralCode(string label) => new("code", label, FieldKind.Text)
    {
        IsRequired = true,
        MaxLength = 20,
        ExtraRule = code => code.Length >= 4 && code.All(char.IsAsciiLetterOrDigit)
            ? null
            : "Usa entre 4 y 20 letras o números, sin espacios.",
    };

    private static TaskDefinition ChangeReferralCode() => new(
        "referral-change",
        TaskSection.Account,
        "Cambiar mi código",
        "El número de cambios es limitado.",
        "Revisar cambio…")
    {
        ParentId = "referrals",
        Fields = [ReferralCode("Código nuevo")],
        Operation = new AppOperation((ctx, values, _) =>
            new CommandBuilder("account", "referral", "change").Flag("yes").Operand(values.Required("code")).ForAccount(ctx))
        {
            Confirm = (_, values, _) => new Confirmation("¿Cambiar tu código?", "Cambiar código")
            {
                Details = [new("Código nuevo", values.Required("code").ToUpperInvariant())],
                Warning = "Gastarás uno de los cambios que te quedan.",
            },
            DescribeSuccess = json => $"Tu código ahora es {json.Text("code")}.",
        },
    };

    private static TaskDefinition ClaimReferralCode() => new(
        "referral-claim",
        TaskSection.Account,
        "Aplicar un código",
        "Usa el código que te dio otra persona.",
        "Revisar…")
    {
        ParentId = "referrals",
        Fields = [ReferralCode("Código recibido")],
        Operation = new AppOperation((ctx, values, _) =>
            new CommandBuilder("account", "referral", "claim").Flag("yes").Operand(values.Required("code")).ForAccount(ctx))
        {
            Confirm = (_, values, _) => new Confirmation("¿Aplicar este código?", "Aplicar código")
            {
                Details = [new("Código", values.Required("code"))],
                Warning = "Solo se puede aplicar un código y no se puede deshacer.",
                IsDestructive = true,
            },
            DescribeSuccess = _ => "Código aplicado.",
        },
    };

    private static TaskDefinition SavedAccounts(TaskContext context) => new(
        "saved-accounts",
        TaskSection.Account,
        "Cuentas en este equipo",
        $"Sesiones que guarda la CLI. Esta app usa siempre «{context.AccountAlias}».",
        "Actualizar")
    {
        RunsOnOpen = true,
        Operation = new AppOperation((_, _, _) => new CommandBuilder("account", "list").WithoutAccount()),
        Present = json => Table(
            json,
            [new("Alias", 140), new("Correo", 210), new("Servidor", 220), new("Apps", 110)],
            row =>
            [
                row.RequiredText("name") + (row.Flag("selected") == true ? " (principal)" : string.Empty),
                row.Text("email") ?? Show.Dash,
                row.Text("host") ?? Show.Dash,
                string.Join(", ", row.Texts("apps")),
            ],
            count => Show.Plural(count, "cuenta", "cuentas")),
        Actions =
        [
            new("Hacer principal", SelectionNeed.One)
            {
                WhyNot = (_, row) => row.Source.Flag("selected") == true ? "Ya es la cuenta principal de la CLI." : null,
                Operation = new AppOperation((_, _, rows) => new CommandBuilder("account", "switch").Operand(NameOf(rows[0])).WithoutAccount())
                {
                    AffectsAccounts = true,
                    Confirm = (ctx, _, rows) => new Confirmation("¿Hacerla la cuenta principal de la CLI?", "Hacer principal")
                    {
                        Details = [new("Cuenta", NameOf(rows[0]))],
                        Warning = $"Solo afecta a lo que ejecutes a mano en PowerShell. La app seguirá usando «{ctx.AccountAlias}».",
                    },
                    DescribeSuccess = json => $"«{json.Text("name")}» es ahora la cuenta principal.",
                },
            },
            new("Cambiar alias…", SelectionNeed.One)
            {
                WhyNot = WhyNotRename,
                OpensTask = "rename-account",
                Prefill = account => new Dictionary<string, string> { ["name"] = account.RequiredText("name") },
            },
            new("Cerrar sesión", SelectionNeed.One)
            {
                IsDestructive = true,
                Operation = new AppOperation((_, _, rows) =>
                    new CommandBuilder("account", "logout").Option("account", NameOf(rows[0])).WithoutAccount())
                {
                    AffectsAccounts = true,
                    Confirm = (ctx, _, rows) => new Confirmation("¿Cerrar la sesión de esta cuenta?", "Cerrar sesión")
                    {
                        Details = [new("Cuenta", NameOf(rows[0])), new("Correo", rows[0].Cells[1]), new("Apps", rows[0].Cells[3])],
                        Warning = NameOf(rows[0]) == ctx.AccountAlias
                            ? "Es la cuenta que usa esta app: dejará de funcionar hasta que vuelvas a iniciar sesión. Asegúrate de tener la contraseña a mano."
                            : "Se borran de este equipo la sesión y los datos en caché de la CLI. Tus fotos y copias no se tocan.",
                        IsDestructive = true,
                    },
                    DescribeSuccess = _ => "Sesión cerrada.",
                },
            },
        ],
    };

    private static TaskDefinition RenameAccount(TaskContext context) => new(
        "rename-account",
        TaskSection.Account,
        "Cambiar alias",
        "El alias es solo un nombre local en este equipo.",
        "Revisar cambio…")
    {
        ParentId = "saved-accounts",
        Fields =
        [
            new("name", "Alias actual", FieldKind.Text)
            {
                IsRequired = true,
                ExtraRule = name => name == context.AccountAlias ? OwnAliasMessage(context) : null,
            },
            new("newName", "Alias nuevo", FieldKind.Text) { IsRequired = true, MaxLength = 80, ExtraRule = AliasRule },
        ],
        Operation = new AppOperation((_, values, _) =>
            new CommandBuilder("account", "rename").Operand(values.Required("name")).Operand(values.Required("newName")).WithoutAccount())
        {
            AffectsAccounts = true,
            Confirm = (_, values, _) => new Confirmation("¿Cambiar el alias?", "Cambiar alias")
            {
                Details = [new("Antes", values.Required("name")), new("Después", values.Required("newName"))],
            },
            DescribeSuccess = json => $"La cuenta se llama ahora «{json.Text("name")}».",
        },
    };

    private static TaskDefinition Login() => new(
        "login",
        TaskSection.Account,
        "Iniciar sesión",
        "Abre la ventana de la CLI para que escribas ahí el correo, la contraseña y el código. Cada app de Ente tiene su propia sesión.",
        "Abrir la ventana de la CLI")
    {
        Fields = [AppField],
        Operation = new WindowOperation((ctx, values, _) => ctx.Arguments.Login(AppNamed(values.Required("app"))))
        {
            AffectsAccounts = true,
            DoneMessage = "Sesión iniciada.",
        },
    };

    private static TaskDefinition CreateAccount() => new(
        "create-account",
        TaskSection.Account,
        "Crear una cuenta nueva",
        "Crea una cuenta en tu servidor desde la ventana de la CLI. Con el registro cerrado, como lo tienes ahora, el servidor la rechazará: hay que abrirlo antes en Oracle, y la app no puede hacerlo.",
        "Revisar…")
    {
        Fields =
        [
            new("email", "Correo", FieldKind.Email) { IsRequired = true, Placeholder = "persona@ejemplo.com" },
            new("alias", "Alias en este equipo", FieldKind.Text) { IsRequired = true, MaxLength = 80, ExtraRule = AliasRule },
        ],
        Operation = new WindowOperation((ctx, values, _) =>
            ctx.Arguments.CreateAccount(
                values.Required("alias"),
                EmailAddress.TryCreate(values.Required("email"), out var email, out var error)
                    ? email
                    : throw new InvalidOperationException(error)))
        {
            AffectsAccounts = true,
            DoneMessage = "Cuenta creada. Guarda su clave de recuperación.",
            Confirm = (ctx, values, _) => new Confirmation("¿Crear esta cuenta?", "Continuar en la CLI")
            {
                Details = [new("Correo", values.Required("email")), new("Alias", values.Required("alias")), new("Servidor", ctx.Server)],
                Warning = "La sesión de la cuenta nueva quedará guardada en este equipo y pasará a ser la principal de la CLI.",
            },
        },
    };

    internal static CliApp AppNamed(string name) => name switch
    {
        "photos" => CliApp.Photos,
        "auth" => CliApp.Auth,
        "locker" => CliApp.Locker,
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    internal static TaskResult Table(
        JsonElement json,
        IReadOnlyList<ResultColumn> columns,
        Func<JsonElement, IReadOnlyList<string>> cells,
        Func<int, string> summary)
    {
        var rows = json.RequireItems().Select(item => new ResultRow(cells(item), item)).ToList();
        return new TaskResult { Table = new ResultTable(columns, rows, summary(rows.Count)) };
    }

    private static string NameOf(ResultRow row) => row.Source.RequiredText("name");

    private static string? AliasRule(string alias) =>
        EnteArguments.IsValidAlias(alias) ? null : "El alias no puede empezar por un guion.";

    private static string? WhyNotRename(TaskContext context, ResultRow row) =>
        NameOf(row) == context.AccountAlias ? OwnAliasMessage(context) : null;

    private static string OwnAliasMessage(TaskContext context) =>
        $"«{context.AccountAlias}» es la cuenta que usa esta app. Si cambiara de alias, la app dejaría de encontrarla.";
}
