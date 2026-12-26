using EnteAdmin.Core.Admin;
using EnteAdmin.Core.Cli;
using EnteAdmin.Core.Domain;

namespace EnteAdmin.Core.Tests;

/// <summary>Responde con resultados preparados y anota cada orden recibida.</summary>
internal sealed class ScriptedRunner(params CliResult[] results) : ICliRunner
{
    private readonly Queue<CliResult> _results = new(results);

    public List<IReadOnlyList<string>> Calls { get; } = [];

    public string ExecutablePath => "ente.exe";

    public bool IsInstalled { get; init; } = true;

    public List<CliCommand> Commands { get; } = [];

    public Task<CliResult> RunAsync(CliCommand command, IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        Commands.Add(command);
        Calls.Add(command.Arguments);
        return Task.FromResult(_results.Dequeue());
    }

    public static CliResult Ok(string output) => new(0, output, "");

    public static CliResult Fail(string error) => new(1, "", error);
}

public class AdminServiceTests
{
    private const long FiftyGigabytes = 53_687_091_200;

    private static AdminService Service(ScriptedRunner runner) => new(new CliClient(runner), TestData.Arguments);

    private static bool IsWrite(IReadOnlyList<string> arguments) => arguments.Contains("update-subscription");

    [Fact]
    public async Task Applies_a_quota_change_and_verifies_the_answer()
    {
        var runner = new ScriptedRunner(
            ScriptedRunner.Ok(TestData.UserJson()),
            ScriptedRunner.Ok(TestData.UserJson(storage: FiftyGigabytes)));

        var outcome = await Service(runner).ApplyAsync(TestData.Review(TestData.Quota("50")));

        Assert.Equal(ApplyStatus.Applied, outcome.Status);
        Assert.Equal(FiftyGigabytes, outcome.Current!.Subscription!.StorageBytes);
        Assert.Equal(TestData.Expiry, outcome.Current.Subscription.ExpiresAt);
        Assert.Equal([false, true], runner.Calls.Select(IsWrite));
    }

    [Fact]
    public async Task Applies_an_expiry_change_and_verifies_the_answer()
    {
        var runner = new ScriptedRunner(
            ScriptedRunner.Ok(TestData.UserJson()),
            ScriptedRunner.Ok(TestData.UserJson(expiresAt: "2030-12-30T23:00:00.000000Z")));

        var outcome = await Service(runner).ApplyAsync(TestData.Review(TestData.ExpiresOn("31/12/2030")));

        Assert.Equal(ApplyStatus.Applied, outcome.Status);
        Assert.Equal(TestData.FortyGigabytes, outcome.Current!.Subscription!.StorageBytes);
    }

    [Theory]
    [InlineData(10_737_418_240, "2027-01-05T10:12:00.000000Z", TestData.UserId)]
    [InlineData(TestData.FortyGigabytes, "2028-01-05T10:12:00.000000Z", TestData.UserId)]
    [InlineData(TestData.FortyGigabytes, "2027-01-05T10:12:00.000000Z", "999")]
    public async Task Writes_nothing_if_the_user_changed_after_the_review(long storage, string expiresAt, string id)
    {
        var runner = new ScriptedRunner(ScriptedRunner.Ok(TestData.UserJson(storage, expiresAt, id: id)));

        var outcome = await Service(runner).ApplyAsync(TestData.Review(TestData.Quota("50")));

        Assert.Equal(ApplyStatus.ChangedSinceReview, outcome.Status);
        Assert.DoesNotContain(runner.Calls, IsWrite);
    }

    [Fact]
    public async Task Writes_nothing_if_the_previous_read_fails()
    {
        var runner = new ScriptedRunner(ScriptedRunner.Fail("Error: HTTP 401 at /admin/user"));

        var exception = await Assert.ThrowsAsync<CliFailureException>(
            () => Service(runner).ApplyAsync(TestData.Review(TestData.Quota("50"))));

        Assert.True(exception.Failure.RequiresLogin);
        Assert.DoesNotContain(runner.Calls, IsWrite);
    }

    [Fact]
    public async Task After_a_failure_it_confirms_that_nothing_changed()
    {
        var runner = new ScriptedRunner(
            ScriptedRunner.Ok(TestData.UserJson()),
            ScriptedRunner.Fail("Error: HTTP 500 at /admin/user/subscription"),
            ScriptedRunner.Ok(TestData.UserJson()));

        var outcome = await Service(runner).ApplyAsync(TestData.Review(TestData.Quota("50")));

        Assert.Equal(ApplyStatus.FailedUnchanged, outcome.Status);
        Assert.Contains("HTTP 500", outcome.Failure!.TechnicalDetail);
        Assert.Equal(TestData.Free, outcome.Current!.Subscription);
    }

    [Fact]
    public async Task A_timeout_is_never_reported_as_unchanged()
    {
        var runner = new ScriptedRunner(
            ScriptedRunner.Ok(TestData.UserJson()),
            new CliResult(-1, "", "", TimedOut: true),
            ScriptedRunner.Ok(TestData.UserJson()));

        var outcome = await Service(runner).ApplyAsync(TestData.Review(TestData.Quota("50")));

        Assert.Equal(ApplyStatus.NeedsAttention, outcome.Status);
        Assert.Equal(CliFailureKind.TimedOut, outcome.Failure!.Kind);
    }

    [Fact]
    public async Task A_failure_that_did_apply_is_recognized()
    {
        var runner = new ScriptedRunner(
            ScriptedRunner.Ok(TestData.UserJson()),
            new CliResult(-1, "", "", TimedOut: true),
            ScriptedRunner.Ok(TestData.UserJson(storage: FiftyGigabytes)));

        Assert.Equal(ApplyStatus.Applied, (await Service(runner).ApplyAsync(TestData.Review(TestData.Quota("50")))).Status);
    }

    [Fact]
    public async Task An_answer_that_also_changes_the_other_value_needs_attention()
    {
        var runner = new ScriptedRunner(
            ScriptedRunner.Ok(TestData.UserJson()),
            ScriptedRunner.Ok(TestData.UserJson(FiftyGigabytes, "2040-01-01T00:00:00.000000Z")));

        Assert.Equal(ApplyStatus.NeedsAttention, (await Service(runner).ApplyAsync(TestData.Review(TestData.Quota("50")))).Status);
    }

    [Fact]
    public async Task Never_repeats_a_write()
    {
        var runner = new ScriptedRunner(
            ScriptedRunner.Ok(TestData.UserJson()),
            ScriptedRunner.Fail("Error: HTTP 503"),
            ScriptedRunner.Fail("Error: HTTP 503"));

        var outcome = await Service(runner).ApplyAsync(TestData.Review(TestData.Quota("50")));

        Assert.Equal(ApplyStatus.NeedsAttention, outcome.Status);
        Assert.Null(outcome.Current);
        Assert.Single(runner.Calls, IsWrite);
    }

    [Fact]
    public async Task Detects_a_cli_without_the_needed_options()
    {
        const string help = "--account --all --json --no-input --storage --yes";
        var runner = new ScriptedRunner(
            ScriptedRunner.Ok("ente 0.9.0\n"), ScriptedRunner.Ok(help), ScriptedRunner.Ok(help), ScriptedRunner.Ok(help));

        var status = await Service(runner).GetCliStatusAsync();

        Assert.Equal(new CliStatus("0.9.0", SupportsRequiredCommands: false), status);
    }

    [Fact]
    public async Task Reports_a_missing_installation_without_launching_anything()
    {
        var runner = new ScriptedRunner { IsInstalled = false };

        var exception = await Assert.ThrowsAsync<CliFailureException>(() => Service(runner).GetUsersAsync());

        Assert.Equal(CliFailureKind.NotInstalled, exception.Failure.Kind);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task Output_that_is_not_json_is_reported()
    {
        var exception = await Assert.ThrowsAsync<CliFailureException>(
            () => Service(new ScriptedRunner(ScriptedRunner.Ok("No users."))).GetUsersAsync());

        Assert.Equal(CliFailureKind.UnexpectedOutput, exception.Failure.Kind);
    }
}

public class ChangeReviewTests
{
    [Fact]
    public void Each_change_touches_only_its_own_value()
    {
        var quota = TestData.Review(TestData.Quota("50"));
        Assert.Equal(quota.Before.ExpiresAt, quota.After.ExpiresAt);
        Assert.NotEqual(quota.Before.StorageBytes, quota.After.StorageBytes);

        var expiry = TestData.Review(TestData.ExpiresOn("31/12/2030"));
        Assert.Equal(expiry.Before.StorageBytes, expiry.After.StorageBytes);
        Assert.NotEqual(expiry.Before.ExpiresAt, expiry.After.ExpiresAt);
    }

    [Fact]
    public void Rejects_a_change_that_changes_nothing()
    {
        Assert.False(ChangeReview.TryCreate(TestData.User, TestData.Quota("40"), out _, out var error));
        Assert.Contains("ya es la cuota", error);
    }

    public static TheoryData<Subscription?> NotEditable => new()
    {
        (Subscription?)null,
        new Subscription("pro_plan", 1, TestData.Expiry),
        new Subscription(null, 1, TestData.Expiry),
        new Subscription("free", null, TestData.Expiry),
        new Subscription("free", 1, null),
    };

    [Theory]
    [MemberData(nameof(NotEditable))]
    public void Rejects_users_that_cannot_be_reviewed_safely(Subscription? subscription) => Assert.False(
        ChangeReview.TryCreate(TestData.User with { Subscription = subscription }, TestData.Quota("50"), out _, out _));
}
