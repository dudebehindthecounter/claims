namespace Claims.Domain;

public static class Money
{
    public static long ToMinor(decimal amount)
    {
        if (amount < 0) throw new ClaimValidationException("Amount must not be negative.");
        var minor = amount * 100m;
        if (minor != decimal.Truncate(minor))
            throw new ClaimValidationException("Amount must have at most 2 decimal places.");
        try { return checked((long)minor); }
        catch (OverflowException) { throw new ClaimValidationException("Amount is too large."); }
    }

    public static decimal FromMinor(long minor) => minor / 100m;
}
