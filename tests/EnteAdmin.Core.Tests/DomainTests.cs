using EnteAdmin.Core.Domain;

namespace EnteAdmin.Core.Tests;

public class EmailAddressTests
{
    [Theory]
    [InlineData("ana@example.com")]
    [InlineData("  ana@example.com  ")]
    [InlineData("ana.lopez+fotos@sub.example.org")]
    [InlineData("josé@example.com")]
    public void Accepts_valid_addresses_and_trims_spaces(string input)
    {
        Assert.True(EmailAddress.TryCreate(input, out var email, out var error));
        Assert.Equal(input.Trim(), email.Value);
        Assert.Null(error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ana")]
    [InlineData("@example.com")]
    [InlineData("ana@")]
    [InlineData("ana@example")]
    [InlineData("ana@@example.com")]
    [InlineData("ana@-example.com")]
    [InlineData("ana@example..com")]
    [InlineData("ana lopez@example.com")]
    [InlineData("ana@example.com\nadmin@example.com")]
    [InlineData("ana@example.com;calc.exe")]
    [InlineData("\"ana\"@example.com")]
    public void Rejects_invalid_addresses(string? input)
    {
        Assert.False(EmailAddress.TryCreate(input, out var email, out var error));
        Assert.Null(email);
        Assert.NotEmpty(error);
    }

    [Theory]
    [InlineData("--no-limit@example.com")]
    [InlineData("-x@example.com")]
    public void Rejects_text_that_the_cli_would_read_as_an_option(string input) =>
        Assert.False(EmailAddress.TryCreate(input, out _, out _));

    [Fact]
    public void Rejects_addresses_over_the_length_limit() =>
        Assert.False(EmailAddress.TryCreate(new string('a', 250) + "@example.com", out _, out _));
}

public class StorageQuotaTests
{
    [Theory]
    [InlineData("40", StorageUnit.GB, "40GB", 42_949_672_960)]
    [InlineData("1", StorageUnit.GB, "1GB", 1_073_741_824)]
    [InlineData("1,5", StorageUnit.TB, "1.5TB", 1_649_267_441_664)]
    [InlineData("1.5", StorageUnit.TB, "1.5TB", 1_649_267_441_664)]
    [InlineData("040,00", StorageUnit.GB, "40GB", 42_949_672_960)]
    [InlineData("100", StorageUnit.GB, "100GB", 107_374_182_400)]
    [InlineData("100", StorageUnit.TB, "100TB", 109_951_162_777_600)]
    [InlineData("1,1", StorageUnit.GB, "1.1GB", 1_181_116_006)]
    public void Produces_the_cli_value_and_the_same_bytes_as_the_cli(string amount, StorageUnit unit, string cli, long bytes)
    {
        Assert.True(StorageQuota.TryCreate(amount, unit, out var quota, out _));
        Assert.Equal(cli, quota.CliValue);
        Assert.Equal(bytes, quota.Bytes);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("0,5")]
    [InlineData("-5")]
    [InlineData("1e3")]
    [InlineData("40GB")]
    [InlineData("1,234,5")]
    [InlineData("1,2345")]
    [InlineData("NaN")]
    [InlineData("٤٠")]
    [InlineData("102401")]
    [InlineData("999999999999999999999")]
    public void Rejects_invalid_amounts(string? amount)
    {
        Assert.False(StorageQuota.TryCreate(amount, StorageUnit.GB, out var quota, out var error));
        Assert.Null(quota);
        Assert.NotEmpty(error);
    }

    [Theory]
    [InlineData("1.500")]
    [InlineData("1,500")]
    [InlineData("1 500")]
    public void Rejects_ambiguous_thousands_separators_instead_of_guessing(string amount)
    {
        Assert.False(StorageQuota.TryCreate(amount, StorageUnit.GB, out _, out var error));
        Assert.Contains("miles", error);
    }

    [Theory]
    [InlineData(42_949_672_960, "40 GB")]
    [InlineData(1_649_267_441_664, "1,5 TB")]
    [InlineData(1_181_116_006, "≈ 1,1 GB")]
    [InlineData(5_242_880, "5 MB")]
    [InlineData(0, "0 MB")]
    public void Formats_bytes_for_people(long bytes, string expected) =>
        Assert.Equal(expected, StorageQuota.Format(bytes));
}

public class ExpiryDateTests
{
    private static readonly DateOnly Today = new(2026, 12, 25);

    [Theory]
    [InlineData("31/12/2030", "2030-12-31T00:00:00+01:00")]
    [InlineData("1/7/2030", "2030-07-01T00:00:00+02:00")]
    [InlineData(" 26/12/2026 ", "2026-12-26T00:00:00+01:00")]
    [InlineData("29/02/2028", "2028-02-29T00:00:00+01:00")]
    public void Uses_local_midnight_with_an_explicit_offset(string input, string cli)
    {
        Assert.True(ExpiryDate.TryCreate(input, Today, TestData.Madrid, out var expiry, out _));
        Assert.Equal(cli, expiry.CliValue);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("2030-12-31")]
    [InlineData("12/31/2030")]
    [InlineData("31/12/30")]
    [InlineData("29/02/2027")]
    [InlineData("31/04/2030")]
    [InlineData("31-12-2030")]
    [InlineData("mañana")]
    [InlineData("25/12/2026")]
    [InlineData("01/01/2020")]
    [InlineData("26/12/2126")]
    public void Rejects_dates_that_are_invalid_past_or_too_far(string? input)
    {
        Assert.False(ExpiryDate.TryCreate(input, Today, TestData.Madrid, out var expiry, out var error));
        Assert.Null(expiry);
        Assert.NotEmpty(error);
    }

    [Fact]
    public void Uses_the_first_existing_time_when_the_clock_change_skips_midnight()
    {
        var rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
            new DateTime(2000, 1, 1),
            new DateTime(2100, 12, 31),
            TimeSpan.FromHours(1),
            TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 0, 0, 0), 3, 10),
            TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 3, 0, 0), 10, 10));
        var zone = TimeZoneInfo.CreateCustomTimeZone("prueba", TimeSpan.FromHours(-3), "prueba", "prueba", "verano", [rule]);

        Assert.True(ExpiryDate.TryCreate("10/03/2030", Today, zone, out var expiry, out _));
        Assert.Equal("2030-03-10T01:00:00-02:00", expiry.CliValue);
    }
}
