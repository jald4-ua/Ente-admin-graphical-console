using EnteAdmin.Core.Admin;
using EnteAdmin.Core.Cli;
using EnteAdmin.Core.Domain;
using EnteAdmin.Core.Health;
using EnteAdmin.Core.Presentation;
using EnteAdmin.Core.Settings;
using EnteAdmin.Core.Tasks;

namespace EnteAdmin.Core.Tests;

public class UsersViewModelTests
{
    private const string TooOld = "Error: administrator login is too old; run account login --account \"prueba\" --app photos and retry";
    private const string Help = "--account --all --json --no-input --storage --expires --yes";
    private const string Accounts = """[{"id":"3","name":"prueba","email":"admin@example.com","host":"https://server.example:8443","apps":["photos"],"selected":true}]""";

    private static readonly CliResult[] Startup =
        [ScriptedRunner.Ok("ente 0.4.10"), ScriptedRunner.Ok(Help), ScriptedRunner.Ok(Help), ScriptedRunner.Ok(Help), ScriptedRunner.Ok(Accounts)];

    private static (UsersViewModel Users, StatusViewModel Status, ScriptedRunner Runner, Dialog Dialog, Login Login) Create(
        bool confirm,
        params CliResult[] results) => Create(confirm, Accounts, results);

    private static (UsersViewModel Users, StatusViewModel Status, ScriptedRunner Runner, Dialog Dialog, Login Login) Create(
        bool confirm,
        string accounts,
        CliResult[] results)
    {
        var runner = new ScriptedRunner([.. Startup[..4], ScriptedRunner.Ok(accounts), .. results]);
        var service = new AdminService(new CliClient(runner), TestData.Arguments);
        var settings = new AppSettings
        {
            AccountAlias = "prueba",
            WebUrl = new Uri("https://server.example"),
            ApiUrl = TestData.Server,
            SiloHealthUrl = new Uri("https://server.example:9443/live"),
        };
        var status = new StatusViewModel(runner, service, new NoHealth(), settings);
        var dialog = new Dialog(confirm);
        var login = new Login();
        var users = new UsersViewModel(service, login, dialog, TestData.Arguments, status, TestData.Madrid, new FixedClock(TestData.Now));
        return (users, status, runner, dialog, login);
    }

    private static async Task<UserDetailViewModel> OpenAsync(UsersViewModel users)
    {
        users.EmailQuery = TestData.Email;
        await users.OpenEmailCommand.ExecuteAsync();
        return users.Detail!;
    }

    private static bool Wrote(ScriptedRunner runner) => runner.Calls.Any(call => call.Contains("update-subscription") && !call.Contains("--help"));

    [Fact]
    public async Task Shows_only_what_the_cli_returned()
    {
        var (users, _, _, _, _) = Create(true, ScriptedRunner.Ok("""{"id":"4","email":"ana@example.com","subscription":null}"""));

        var detail = await OpenAsync(users);

        Assert.Equal(UserDetailViewModel.NotProvided, detail.Plan);
        Assert.Equal(UserDetailViewModel.NotProvided, detail.Quota);
        Assert.Equal(UserDetailViewModel.NotProvided, detail.Expiry);
        Assert.False(detail.CanEdit);
        Assert.False(detail.ReviewQuotaCommand.CanExecute());
    }

    [Fact]
    public async Task The_summary_shows_old_and_new_values_and_the_untouched_one()
    {
        var (users, _, runner, dialog, _) = Create(false, ScriptedRunner.Ok(TestData.UserJson()));
        var detail = await OpenAsync(users);

        detail.QuotaAmount = "20";
        await detail.ReviewQuotaCommand.ExecuteAsync();

        var review = Assert.Single(dialog.Reviews);
        Assert.Equal("40 GB", review.BeforeText);
        Assert.Equal("20 GB", review.AfterText);
        Assert.Equal("5 de enero de 2027, 11:12 (no cambia)", review.UnchangedText);
        Assert.Equal("https://server.example:8443", review.Server);
        Assert.NotNull(review.Warning);
        Assert.False(Wrote(runner));
    }

    [Fact]
    public async Task Cancelling_writes_nothing()
    {
        var (users, _, runner, _, _) = Create(false, ScriptedRunner.Ok(TestData.UserJson()));
        var detail = await OpenAsync(users);

        detail.ExpiryText = "31/12/2030";
        await detail.ReviewExpiryCommand.ExecuteAsync();

        Assert.False(Wrote(runner));
        Assert.Equal("Cambio cancelado", users.Notice!.Title);
    }

    [Fact]
    public async Task Confirming_writes_once_and_refreshes_the_detail()
    {
        var (users, _, runner, dialog, _) = Create(
            true,
            ScriptedRunner.Ok(TestData.UserJson()),
            ScriptedRunner.Ok(TestData.UserJson()),
            ScriptedRunner.Ok(TestData.UserJson(storage: 53_687_091_200)));
        var detail = await OpenAsync(users);

        detail.QuotaAmount = "50";
        await detail.ReviewQuotaCommand.ExecuteAsync();

        Assert.Single(dialog.Reviews);
        Assert.Single(runner.Calls, call => call.Contains("--yes"));
        Assert.Equal("50 GB", users.Detail!.Quota);
        Assert.Equal(NoticeLevel.Success, users.Notice!.Level);
        Assert.False(users.IsApplying);
    }

    [Fact]
    public async Task Invalid_input_never_reaches_the_dialog()
    {
        var (users, _, _, dialog, _) = Create(true, ScriptedRunner.Ok(TestData.UserJson()));
        var detail = await OpenAsync(users);

        detail.QuotaAmount = "1.500";
        await detail.ReviewQuotaCommand.ExecuteAsync();
        detail.ExpiryText = "31/02/2030";
        await detail.ReviewExpiryCommand.ExecuteAsync();

        Assert.NotNull(detail.QuotaError);
        Assert.NotNull(detail.ExpiryError);
        Assert.Empty(dialog.Reviews);
    }

    [Fact]
    public async Task An_invalid_email_never_reaches_the_cli()
    {
        var (users, _, runner, _, _) = Create(true);

        users.EmailQuery = "--all";
        await users.OpenEmailCommand.ExecuteAsync();

        Assert.NotNull(users.EmailError);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task An_old_login_asks_to_sign_in_and_then_reloads_the_list()
    {
        CliResult[] afterLogin = [.. Startup, ScriptedRunner.Ok("""[{"id":"4","email":"ana@example.com","createdAt":"2026-01-05T10:12:00Z"}]""")];
        var (users, status, _, _, login) = Create(true, [ScriptedRunner.Fail(TooOld), .. afterLogin]);
        await status.EnsureCheckedAsync();

        await users.RefreshListCommand.ExecuteAsync();
        Assert.True(users.NeedsLogin);
        Assert.Null(users.Notice);

        await users.LoginCommand.ExecuteAsync();
        Assert.Equal("login", login.Calls.Single()[1]);
        Assert.False(users.NeedsLogin);
        Assert.Equal("ana@example.com", Assert.Single(users.Users).Email);
    }

    [Fact]
    public async Task An_unfinished_login_is_explained_and_does_not_reload()
    {
        var (users, _, runner, _, login) = Create(true, ScriptedRunner.Fail(TooOld));
        login.ExitCode = 1;

        await users.LoginCommand.ExecuteAsync();

        Assert.Equal(NoticeLevel.Warning, users.Notice!.Level);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task Status_warns_when_the_account_points_to_another_server()
    {
        var other = Accounts.Replace("server.example:8443", "otro.example");
        var runner = new ScriptedRunner([.. Startup[..4], ScriptedRunner.Ok(other)]);
        var service = new AdminService(new CliClient(runner), TestData.Arguments);
        var status = new StatusViewModel(runner, service, new NoHealth(), new AppSettings
        {
            AccountAlias = "prueba",
            WebUrl = new Uri("https://server.example"),
            ApiUrl = TestData.Server,
            SiloHealthUrl = new Uri("https://server.example:9443/live"),
        });

        await status.RefreshCommand.ExecuteAsync();

        Assert.Equal(CheckState.Good, status.Cli.State);
        Assert.Equal(CheckState.Good, status.Account.State);
        Assert.Equal(CheckState.Warning, status.Server.State);
    }

    private static readonly string OwnAccounts = Accounts.Replace("\"id\":\"3\"", $"\"id\":\"{TestData.UserId}\"");

    [Fact]
    public async Task Your_own_account_shows_its_usage_and_cannot_be_deleted()
    {
        var (users, runner, _) = CreateWithAccounts(
            OwnAccounts,
            true,
            ScriptedRunner.Ok(TestData.UserJson()),
            ScriptedRunner.Ok("""{"userStorage":13210000000,"userFileCount":4218}"""));

        var detail = await OpenAsync(users);

        Assert.Equal("12,3 GB en 4.218 archivos", detail.Usage);
        Assert.False(detail.DeleteCommand.CanExecute());
        Assert.NotNull(detail.DeleteBlockedReason);
        Assert.DoesNotContain(runner.Calls, call => call.Contains("delete"));
    }

    [Fact]
    public async Task Reducing_your_quota_below_what_you_use_says_so()
    {
        var (users, _, dialog) = CreateWithAccounts(
            OwnAccounts,
            false,
            ScriptedRunner.Ok(TestData.UserJson()),
            ScriptedRunner.Ok("""{"userStorage":13210000000,"userFileCount":4218}"""));
        var detail = await OpenAsync(users);

        detail.QuotaAmount = "10";
        await detail.ReviewQuotaCommand.ExecuteAsync();

        Assert.Contains("Ya usas 12,3 GB", Assert.Single(dialog.Reviews).Warning);
    }

    [Fact]
    public async Task Deleting_requires_typing_the_email_and_checks_the_user_again()
    {
        var (users, _, runner, dialog, _) = Create(
            true,
            ScriptedRunner.Ok(TestData.UserJson()),
            ScriptedRunner.Ok(TestData.UserJson()),
            ScriptedRunner.Ok("""{"user":{"id":"1","email":"ana@example.com"},"cleanupScheduled":true,"subscriptionCancelled":false}"""));
        var detail = await OpenAsync(users);

        await detail.DeleteCommand.ExecuteAsync();

        var confirmation = Assert.Single(dialog.Confirmations);
        Assert.Equal(TestData.Email, confirmation.RequiredText);
        Assert.True(confirmation.IsDestructive);
        Assert.Contains("view", runner.Calls[^2]);
        Assert.Contains("delete", runner.Calls[^1]);
        Assert.Null(users.Detail);
        Assert.Equal(NoticeLevel.Success, users.Notice!.Level);
    }

    [Fact]
    public async Task Nothing_is_deleted_if_the_email_now_belongs_to_someone_else()
    {
        var (users, _, runner, _, _) = Create(true, ScriptedRunner.Ok(TestData.UserJson()), ScriptedRunner.Ok(TestData.UserJson(id: "999")));
        var detail = await OpenAsync(users);

        await detail.DeleteCommand.ExecuteAsync();

        Assert.DoesNotContain(runner.Calls, call => call.Contains("delete"));
        Assert.Equal("No se ha modificado nada", users.Notice!.Title);
    }

    [Fact]
    public async Task An_old_login_stops_access_changes_and_asks_to_sign_in()
    {
        var (users, _, _, _, _) = Create(
            true,
            ScriptedRunner.Ok(TestData.UserJson()),
            ScriptedRunner.Ok(TestData.UserJson()),
            ScriptedRunner.Fail(TooOld));
        var detail = await OpenAsync(users);

        await detail.DisableTotpCommand.ExecuteAsync();

        Assert.True(users.NeedsLogin);
        Assert.Equal("No se ha modificado nada", users.Notice!.Title);
        Assert.NotNull(users.Detail);
    }

    private static (UsersViewModel Users, ScriptedRunner Runner, Dialog Dialog) CreateWithAccounts(string accounts, bool confirm, params CliResult[] results)
    {
        var (users, _, runner, dialog, _) = Create(confirm, accounts, results);
        return (users, runner, dialog);
    }

    private sealed class Dialog(bool answer) : IConfirmationDialog
    {
        public List<Confirmation> Confirmations { get; } = [];

        public bool Confirm(Confirmation confirmation)
        {
            Confirmations.Add(confirmation);
            return answer;
        }

        public List<ReviewViewModel> Reviews { get; } = [];

        public bool Confirm(ReviewViewModel review)
        {
            Reviews.Add(review);
            return answer;
        }
    }

    private sealed class Login : ICliWindow
    {
        public int ExitCode { get; set; }

        public List<IReadOnlyList<string>> Calls { get; } = [];

        public Task<int> RunAsync(IReadOnlyList<string> arguments, WindowClosing closing)
        {
            Calls.Add(arguments);
            return Task.FromResult(ExitCode);
        }
    }

    private sealed class NoHealth : IHealthChecker
    {
        public Task<HealthResult> CheckAsync(Uri url, CancellationToken cancellationToken = default) =>
            Task.FromResult(new HealthResult(HealthState.Healthy, ""));
    }
}
