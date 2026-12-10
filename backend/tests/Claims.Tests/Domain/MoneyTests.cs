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
    public void FromMinor_converts_pence_to_pounds() => Assert.Equal(12.34m, Money.FromMinor(1234));
}
