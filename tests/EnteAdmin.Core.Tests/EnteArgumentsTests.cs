using EnteAdmin.Core.Cli;

namespace EnteAdmin.Core.Tests;

public class EnteArgumentsTests
{
    [Fact]
    public void Lists_every_user_as_json() => Assert.Equal(
        ["admin", "user", "list", "--account", "prueba", "--all", "--json", "--no-input"],
        TestData.Arguments.UserList());

    [Fact]
    public void Views_one_user_by_email() => Assert.Equal(
        ["admin", "user", "view", "ana@example.com", "--account", "prueba", "--json", "--no-input"],
        TestData.Arguments.UserView(TestData.ValidEmail()));

    [Fact]
    public void A_quota_change_never_sends_the_expiry()
    {
        var arguments = TestData.Arguments.UpdateSubscription(TestData.ValidEmail(), TestData.Quota("50"));

        Assert.Equal(
            ["admin", "user", "update-subscription", "ana@example.com", "--storage", "50GB", "--account", "prueba", "--yes", "--json", "--no-input"],
            arguments);
        Assert.DoesNotContain("--expires", arguments);
        Assert.DoesNotContain("--no-limit", arguments);
    }

    [Fact]
    public void An_expiry_change_never_sends_the_quota()
    {
        var arguments = TestData.Arguments.UpdateSubscription(TestData.ValidEmail(), TestData.ExpiresOn("31/12/2030"));

        Assert.Equal(
            ["admin", "user", "update-subscription", "ana@example.com", "--expires", "2030-12-31T00:00:00+01:00", "--account", "prueba", "--yes", "--json", "--no-input"],
            arguments);
        Assert.DoesNotContain("--storage", arguments);
        Assert.DoesNotContain("--no-limit", arguments);
    }

    [Fact]
    public void An_unusual_email_stays_in_a_single_argument()
    {
        var email = TestData.ValidEmail("ana&calc|%PATH%'$x@example.com");
        Assert.Equal("ana&calc|%PATH%'$x@example.com", TestData.Arguments.UserView(email)[3]);
    }

    [Fact]
    public void Login_is_interactive_and_always_names_the_server()
    {
        var arguments = new EnteArguments("prueba", new Uri("https://server.example:8443/ruta")).Login();

        Assert.Equal(
            ["account", "login", "--account", "prueba", "--app", "photos", "--host", "https://server.example:8443"],
            arguments);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("--json")]
    [InlineData("a\nb")]
    public void Rejects_an_alias_that_could_be_read_as_an_option(string alias) =>
        Assert.Throws<ArgumentException>(() => new EnteArguments(alias, TestData.Server));
}
