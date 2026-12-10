namespace Claims.Domain;

public static class TriagePolicy
{
    /// <summary>Claimed amount at or above which a claim is High priority (GBP 10,000 in pence).</summary>
    public const long HighValueThresholdMinor = 1_000_000;

    public static (ClaimPriority Priority, long ReserveMinor) Assess(Claim claim)
    {
        var high = claim.ClaimedAmountMinor >= HighValueThresholdMinor
                   || (claim.Type == ClaimType.Motor && claim.Motor?.ThirdPartyInvolved == true);
        return (high ? ClaimPriority.High : ClaimPriority.Normal, claim.ClaimedAmountMinor);
    }
}
