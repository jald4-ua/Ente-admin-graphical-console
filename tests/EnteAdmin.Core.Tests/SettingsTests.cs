using EnteAdmin.Core.Settings;

namespace EnteAdmin.Core.Tests;

public class SettingsTests
{
    private const string Valid = """
        { "accountAlias": "prueba", "webUrl": "https://web.example", "apiUrl": "https://web.example:8443", "siloHealthUrl": "https://web.example:9443/live" }
        """;

    [Fact]
    public void Reads_valid_settings() => Assert.Equal("prueba", AppSettings.Parse(Valid).AccountAlias);

    [Fact]
    public void The_file_shipped_with_the_app_is_valid_and_has_only_the_expected_keys()
    {
        var settings = AppSettings.Load(AppContext.BaseDirectory);
        Assert.False(string.IsNullOrEmpty(settings.AccountAlias));

        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, AppSettings.FileName));
        using var document = System.Text.Json.JsonDocument.Parse(text, new() { CommentHandling = System.Text.Json.JsonCommentHandling.Skip });
        Assert.Equal(
            ["accountAlias", "webUrl", "apiUrl", "siloHealthUrl"],
            document.RootElement.EnumerateObject().Select(property => property.Name));
    }

    [Theory]
    [InlineData("https://web.example:8443", "http://web.example:8443")]
    [InlineData("https://web.example:8443", "https://user:clave@web.example:8443")]
    [InlineData("https://web.example:8443", "web.example")]
    [InlineData("\"prueba\"", "\"--yes\"")]
    [InlineData("\"accountAlias\": \"prueba\",", "")]
    [InlineData("}", "")]
    public void Rejects_unsafe_or_incomplete_settings(string original, string replacement) =>
        Assert.Throws<SettingsException>(() => AppSettings.Parse(Valid.Replace(original, replacement)));

    [Fact]
    public void A_missing_file_is_a_clear_error() =>
        Assert.Throws<SettingsException>(() => AppSettings.Load(Path.Combine(AppContext.BaseDirectory, "no-existe")));
}
