using EnteAdmin.Core.Cli;
using EnteAdmin.Core.Tasks;

namespace EnteAdmin.Core.Tests;

/// <summary>Reglas que debe cumplir cualquier tarea, también las que se añadan en el futuro.</summary>
public class TaskCatalogTests
{
    private static readonly IReadOnlyList<TaskDefinition> Catalog = TaskCatalog.Create(TestData.Context);

    private static IEnumerable<(string Name, TaskOperation Operation, IReadOnlyList<string> Arguments)> Operations()
    {
        foreach (var task in Catalog)
        {
            yield return (task.Id, task.Operation, ArgumentsOf(task, task.Operation));
            foreach (var action in task.Actions.Where(action => action.Operation is not null))
            {
                yield return ($"{task.Id} → {action.Label}", action.Operation!, ArgumentsOf(task, action.Operation!));
            }
        }
    }

    private static IReadOnlyList<string> ArgumentsOf(TaskDefinition task, TaskOperation operation) => operation switch
    {
        AppOperation app => app.Build(TestData.Context, SampleValues.Required(task), SampleValues.Rows(task)).Arguments,
        WindowOperation window => window.Build(TestData.Context, SampleValues.Required(task), SampleValues.Rows(task)),
        _ => throw new InvalidOperationException(),
    };

    [Fact]
    public void Everything_that_skips_the_cli_question_asks_in_the_app() => Assert.All(
        Operations().Where(item => item.Arguments.Contains("--yes")),
        item => Assert.True(item.Operation.Confirm is not null, item.Name));

    [Fact]
    public void Every_known_change_asks_first()
    {
        string[] changes =
        [
            "revoke", "disable", "create", "add", "remove", "set-limit", "leave", "change", "claim", "switch", "rename",
            "logout", "approve", "reject", "export", "test", "feedback", "change-email", "consume",
        ];

        Assert.All(
            Operations().Where(item => item.Operation is AppOperation && item.Arguments.Take(4).Any(changes.Contains)),
            item => Assert.True(item.Operation.Confirm is not null, item.Name));
    }

    [Fact]
    public void Commands_that_show_or_ask_for_secrets_only_run_in_the_cli_window()
    {
        string[][] secret =
        [
            ["account", "recovery-key"], ["account", "login"], ["account", "create"], ["account", "change-email"],
            ["account", "totp", "enable"], ["auth", "code", "view"], ["auth", "export"], ["paste", "consume"],
        ];

        foreach (var command in secret)
        {
            var matches = Operations().Where(item => item.Arguments.Take(command.Length).SequenceEqual(command)).ToList();
            Assert.NotEmpty(matches);
            Assert.All(matches, item => Assert.IsType<WindowOperation>(item.Operation));
        }
    }

    [Fact]
    public void Dangerous_or_unsafe_commands_are_not_offered() => Assert.All(Operations(), item =>
    {
        Assert.DoesNotContain("token", item.Arguments);
        Assert.DoesNotContain("api", item.Arguments);
        Assert.DoesNotContain("vault", item.Arguments);
        Assert.DoesNotContain("setup", item.Arguments);
        Assert.DoesNotContain("--plaintext", item.Arguments);
        Assert.DoesNotContain("--no-limit", item.Name == "family-limit" ? [] : item.Arguments);
    });

    [Fact]
    public void Every_app_command_is_machine_readable_and_never_waits_for_an_answer() => Assert.All(
        Operations().Where(item => item.Operation is AppOperation),
        item =>
        {
            Assert.Contains("--json", item.Arguments);
            Assert.Contains("--no-input", item.Arguments);
        });

    [Fact]
    public void Account_commands_always_name_the_account() => Assert.All(
        Operations().Where(item => item.Arguments[0] is "photos" or "auth" or "locker" or "admin"),
        item => Assert.Equal("prueba", item.Arguments[item.Arguments.ToList().IndexOf("--account") + 1]));

    [Fact]
    public void Links_between_tasks_exist()
    {
        var ids = Catalog.Select(task => task.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.All(Catalog.Where(task => task.ParentId is not null), task => Assert.Contains(task.ParentId!, ids));
        Assert.All(Catalog.SelectMany(task => task.Actions).Where(action => action.OpensTask is not null), action => Assert.Contains(action.OpensTask!, ids));
        Assert.All(Catalog.SelectMany(task => task.Actions), action => Assert.True(action.OpensTask is null != action.Operation is null, action.Label));
    }

    [Fact]
    public void Text_that_looks_like_an_option_stays_as_data()
    {
        var files = Catalog.Single(task => task.Id == "files");
        var search = ((AppOperation)files.Operation).Build(TestData.Context, new TaskValues(new Dictionary<string, string> { ["search"] = "--all" }), []);
        Assert.Contains("--search=--all", search.Arguments);

        var pending = Catalog.Single(task => task.Id == "pending");
        var list = ((AppOperation)pending.Operation).Build(TestData.Context, new TaskValues(new Dictionary<string, string> { ["album"] = "--yes" }), []);
        Assert.Equal(["--", "--yes"], list.Arguments.TakeLast(2));
    }

    [Fact]
    public void Private_text_travels_through_standard_input_and_not_as_an_argument()
    {
        var paste = Catalog.Single(task => task.Id == "paste-create");
        var command = ((AppOperation)paste.Operation).Build(TestData.Context, new TaskValues(new Dictionary<string, string> { ["text"] = "privado" }), []);

        Assert.Equal("privado", command.StandardInput);
        Assert.DoesNotContain(command.Arguments, argument => argument.Contains("privado"));
    }

    [Fact]
    public void Login_and_account_creation_always_name_your_server() => Assert.All(
        Operations().Where(item => item.Arguments is ["account", "login" or "create", ..]),
        item => Assert.Contains("https://server.example:8443", item.Arguments));
}

public class FieldSpecTests
{
    [Theory]
    [InlineData("31/12/2025", "2025-12-31")]
    [InlineData("1/2/2025", "2025-02-01")]
    public void Dates_are_day_first(string raw, string expected) =>
        Assert.Equal((expected, null), new FieldSpec("d", "Fecha", FieldKind.Date).Validate(raw));

    [Theory]
    [InlineData(FieldKind.Date, "12/31/2025")]
    [InlineData(FieldKind.Date, "2025-12-31")]
    [InlineData(FieldKind.Email, "--all")]
    [InlineData(FieldKind.Size, "1.500")]
    [InlineData(FieldKind.Size, "0")]
    [InlineData(FieldKind.Number, "13")]
    [InlineData(FieldKind.Number, "1.5")]
    [InlineData(FieldKind.Folder, "relativa")]
    [InlineData(FieldKind.Choice, "otra")]
    [InlineData(FieldKind.Text, "a\u0007b")]
    public void Rejects_invalid_data(FieldKind kind, string raw)
    {
        var field = new FieldSpec("x", "X", kind) { Minimum = 1, Maximum = 12, Units = ["MB"], Choices = [new("una", "Una")] };
        var (value, error) = field.Validate(raw);
        Assert.Null(value);
        Assert.NotNull(error);
    }

    [Fact]
    public void An_empty_optional_field_is_simply_absent() =>
        Assert.Equal((null, null), new FieldSpec("x", "X", FieldKind.Text).Validate("   "));

    [Fact]
    public void Sizes_carry_their_unit() =>
        Assert.Equal(("1.5GB", null), new FieldSpec("x", "X", FieldKind.Size) { Units = ["MB", "GB"] }.Validate("1,5", "GB"));

    [Fact]
    public void Never_offers_to_overwrite_a_file()
    {
        var path = Path.GetTempFileName();
        try
        {
            Assert.NotNull(new FieldSpec("x", "X", FieldKind.SaveFile).Validate(path).Error);
        }
        finally
        {
            File.Delete(path);
        }
    }
}

public class CliNoticesTests
{
    [Fact]
    public void Translates_the_progress_of_a_backup()
    {
        Assert.Equal(new CliProgress("480 de 1200 completados", 0.4), CliNotices.ParseProgress("Completed 480/1200 selected copies."));
        Assert.Null(CliNotices.ParseProgress("Refreshing album metadata.")!.Fraction);
        Assert.Null(CliNotices.ParseProgress("file:1:2: no se pudo leer"));
    }

    [Fact]
    public void Keeps_unknown_warnings_and_drops_only_what_the_app_already_shows() => Assert.Equal(
        "album 7: cannot decrypt",
        CliNotices.Warnings("Refreshing album metadata.\nalbum 7: cannot decrypt\nShowing first 100 results; use --limit N or --all to see more.\nCompleted 1/2 selected copies.\n"));

    [Fact]
    public void A_very_long_error_keeps_the_final_cause()
    {
        var lines = string.Join('\n', Enumerable.Range(1, 500).Select(id => $"file:1:{id}: Stream pull failed"));

        var failure = CliFailureClassifier.Classify(new CliResult(1, "", lines + "\nError: export is incomplete\n"));

        Assert.Equal(CliFailureKind.Incomplete, failure.Kind);
        Assert.EndsWith("Error: export is incomplete", failure.TechnicalDetail);
    }
}
