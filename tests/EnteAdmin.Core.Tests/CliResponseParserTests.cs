using EnteAdmin.Core.Cli;

namespace EnteAdmin.Core.Tests;

public class CliResponseParserTests
{
    [Fact]
    public void Reads_the_version() => Assert.Equal("0.4.10", CliResponseParser.ParseVersion("ente 0.4.10\r\n"));

    [Theory]
    [InlineData("")]
    [InlineData("Version v0.2.3")]
    [InlineData("otra cosa 1.0.0")]
    public void Rejects_programs_that_are_not_the_new_cli(string output) =>
        Assert.Throws<CliFormatException>(() => CliResponseParser.ParseVersion(output));

    [Fact]
    public void Reads_saved_accounts()
    {
        const string json = """[{"id":"3","name":"prueba","email":"admin@example.com","host":"https://server.example:8443","apps":["photos"],"selected":true}]""";

        var account = Assert.Single(CliResponseParser.ParseAccounts(json));
        Assert.Equal("prueba", account.Name);
        Assert.Equal("admin@example.com", account.Email);
        Assert.Equal("https://server.example:8443", account.Host);
        Assert.Equal(["photos"], account.Apps);
        Assert.True(account.Selected);
    }

    [Fact]
    public void Reads_the_user_list_and_keeps_large_ids_exact()
    {
        const string json = """
            [{"id":"9007199254740993","email":"ana@example.com","createdAt":"2026-01-05T10:12:00.000000Z"},
             {"id":"4","email":"luis@example.com","createdAt":"2026-02-01T00:00:00.000001Z","campoNuevo":true}]
            """;

        var users = CliResponseParser.ParseUsers(json);
        Assert.Equal(["9007199254740993", "4"], users.Select(user => user.Id));
        Assert.Equal(new DateTimeOffset(2026, 1, 5, 10, 12, 0, TimeSpan.Zero), users[0].CreatedAt);
    }

    [Fact]
    public void An_empty_list_is_valid() => Assert.Empty(CliResponseParser.ParseUsers("[]\n"));

    [Fact]
    public void Reads_the_user_detail()
    {
        var user = CliResponseParser.ParseUser(TestData.UserJson());
        Assert.Equal(TestData.User, user);
    }

    [Theory]
    [InlineData("""{"id":"4","email":"ana@example.com","createdAt":"2026-01-05T10:12:00Z","subscription":null}""")]
    [InlineData("""{"id":"4","email":"ana@example.com"}""")]
    public void A_missing_subscription_stays_empty(string json) =>
        Assert.Null(CliResponseParser.ParseUser(json).Subscription);

    [Fact]
    public void Missing_fields_stay_empty_instead_of_being_invented()
    {
        var user = CliResponseParser.ParseUser("""{"id":"4","email":"ana@example.com","subscription":{"productId":"free"}}""");

        Assert.Null(user.CreatedAt);
        Assert.Null(user.Subscription!.StorageBytes);
        Assert.Null(user.Subscription.ExpiresAt);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Email    ana@example.com")]
    [InlineData("[]")]
    [InlineData("""{"email":"ana@example.com"}""")]
    [InlineData("""{"id":4,"email":"ana@example.com"}""")]
    [InlineData("""{"id":"4","email":"ana@example.com","subscription":"free"}""")]
    [InlineData("""{"id":"4","email":"ana@example.com","subscription":{"storage":"40 GB"}}""")]
    [InlineData("""{"id":"4","email":"ana@example.com","subscription":{"storage":1.5}}""")]
    [InlineData("""{"id":"4","email":"ana@example.com","subscription":{"expiresAt":"nunca"}}""")]
    public void Unexpected_output_is_a_clear_error(string output) =>
        Assert.Throws<CliFormatException>(() => CliResponseParser.ParseUser(output));

    [Fact]
    public void Truncated_output_is_a_clear_error() =>
        Assert.Throws<CliFormatException>(() => CliResponseParser.ParseUsers("""[{"id":"4","email":"an"""));
}

public class CliFailureClassifierTests
{
    private const string Context = "Error: admin action using account \"prueba\" at https://server.example:8443: ";

    [Theory]
    [InlineData("administrator login is too old; run account login --account \"prueba\" --app photos and retry: HTTP 400 BAD_REQUEST at /admin/users", CliFailureKind.LoginTooOld)]
    [InlineData("HTTP 401 at /admin/user", CliFailureKind.LoginRejected)]
    [InlineData("HTTP 404 at /admin/user", CliFailureKind.UserNotFound)]
    [InlineData("user is not on a free plan", CliFailureKind.PaidPlan)]
    [InlineData("server did not return a subscription", CliFailureKind.SubscriptionMissing)]
    [InlineData("error sending request for url (https://server.example:8443/admin/user): client error (Connect): invalid peer certificate: Expired", CliFailureKind.Certificate)]
    [InlineData("error sending request for url (https://server.example:8443/admin/user): client error (Connect): tcp connect error", CliFailureKind.Network)]
    [InlineData("HTTP 500 INTERNAL_ERROR at /admin/user", CliFailureKind.Unknown)]
    public void Explains_known_errors_and_keeps_the_original(string message, CliFailureKind expected)
    {
        var failure = CliFailureClassifier.Classify(new CliResult(1, "", Context + message + "\n"));

        Assert.Equal(expected, failure.Kind);
        Assert.NotEmpty(failure.Message);
        Assert.Equal(Context + message, failure.TechnicalDetail);
    }

    [Theory]
    [InlineData("Error: no account named \"prueba\"; use account list", CliFailureKind.AccountMissing)]
    [InlineData("Error: no saved vault key for this CLI home", CliFailureKind.VaultLocked)]
    public void Explains_local_errors(string message, CliFailureKind expected) =>
        Assert.Equal(expected, CliFailureClassifier.Classify(new CliResult(1, "", message)).Kind);

    [Fact]
    public void A_wrong_command_line_is_reported_as_an_incompatible_cli() => Assert.Equal(
        CliFailureKind.BadArguments,
        CliFailureClassifier.Classify(new CliResult(2, "", "error: unexpected argument '--json' found")).Kind);

    [Fact]
    public void An_error_without_a_message_still_reports_the_exit_code() =>
        Assert.Contains("101", CliFailureClassifier.Classify(new CliResult(101, "", "")).TechnicalDetail);

    [Fact]
    public void Removes_terminal_control_sequences() =>
        Assert.Equal("Error: rojo\nfin", CliFailureClassifier.Sanitize("\u001b[31mError: rojo\u001b[0m\r\nfin\u0007"));
}
