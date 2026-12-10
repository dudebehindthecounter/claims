namespace Claims.Domain;

public static class Money
{
    public static long ToMinor(decimal amount)
    {
        if (amount < 0) throw new ClaimValidationException("Amount must not be negative.");
        try
        {
            var minor = amount * 100m; // overflows decimal above ~7.9e26
            if (minor != decimal.Truncate(minor))
                throw new ClaimValidationException("Amount must have at most 2 decimal places.");
            return checked((long)minor);
        }
        catch (OverflowException) { throw new ClaimValidationException("Amount is too large."); }
    }

    public static decimal FromMinor(long minor) => minor / 100m;
}
