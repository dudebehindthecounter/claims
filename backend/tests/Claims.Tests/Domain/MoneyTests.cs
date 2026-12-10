using Claims.Domain;

namespace Claims.Tests.Domain;

public class MoneyTests
{
    [Fact]
    public void ToMinor_converts_pounds_to_pence() => Assert.Equal(1234L, Money.ToMinor(12.34m));

    [Fact]
    public void ToMinor_rejects_more_than_two_decimal_places() =>
        Assert.Throws<ClaimValidationException>(() => Money.ToMinor(12.345m));

    [Fact]
    public void ToMinor_rejects_negative() =>
        Assert.Throws<ClaimValidationException>(() => Money.ToMinor(-1m));

    [Fact]
    public void ToMinor_rejects_amount_beyond_long_range() =>
        Assert.Throws<ClaimValidationException>(() => Money.ToMinor(100_000_000_000_000_000m));

    [Fact]
    public void ToMinor_rejects_amount_whose_pence_overflow_decimal() =>
        Assert.Throws<ClaimValidationException>(() => Money.ToMinor(decimal.MaxValue));

    [Fact]
    public void FromMinor_converts_pence_to_pounds() => Assert.Equal(12.34m, Money.FromMinor(1234));
}
