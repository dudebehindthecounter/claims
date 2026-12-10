using Claims.Domain;

namespace Claims.Tests.Domain;

public class ClaimTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Claimant = Guid.NewGuid();
    private static readonly Guid Officer = Guid.NewGuid();

    private static Claim NewMotor(long claimedMinor = 250_000, bool thirdParty = false) =>
        Claim.Submit(new NewClaim(Claimant, ClaimType.Motor, Market.UK, "POL-1", new DateOnly(2026, 12, 1),
            "Rear-ended at lights", claimedMinor, new MotorDetails("AB12 CDE", thirdParty), null), Now);

    private static Claim UnderReview()
    {
        var c = NewMotor();
        c.PickUp(Officer, Now);
        return c;
    }

    [Fact]
    public void Submit_valid_motor_claim_is_Submitted_and_Unassessed_with_one_event()
    {
        var c = NewMotor();
        Assert.Equal(ClaimStatus.Submitted, c.Status);
        Assert.Equal(ClaimPriority.Unassessed, c.Priority);
        Assert.Single(c.DomainEvents);
        Assert.IsType<ClaimSubmitted>(c.DomainEvents[0]);
        Assert.Equal("CLM-" + c.Id.ToString("N")[..12].ToUpperInvariant(), c.Reference);
        Assert.True(c.IsOpen);
    }

    [Fact]
    public void Submit_rejects_future_incident_date() =>
        Assert.Throws<ClaimValidationException>(() => Claim.Submit(new NewClaim(Claimant, ClaimType.Motor, Market.UK,
            "POL-1", new DateOnly(2026, 12, 11), "x", 100, new MotorDetails("A", false), null), Now));

    [Fact]
    public void Submit_rejects_zero_amount() =>
        Assert.Throws<ClaimValidationException>(() => NewMotor(0));

    [Fact]
    public void Submit_rejects_motor_without_motor_details() =>
        Assert.Throws<ClaimValidationException>(() => Claim.Submit(new NewClaim(Claimant, ClaimType.Motor, Market.UK,
            "POL-1", new DateOnly(2026, 12, 1), "x", 100, null, null), Now));

    [Fact]
    public void Triage_sets_High_for_third_party_and_reserve_equal_to_claimed()
    {
        Assert.Equal((ClaimPriority.High, 250_000L), TriagePolicy.Assess(NewMotor(250_000, thirdParty: true)));
        Assert.Equal(ClaimPriority.Normal, TriagePolicy.Assess(NewMotor(999_999)).Priority);
        Assert.Equal(ClaimPriority.High, TriagePolicy.Assess(NewMotor(1_000_000)).Priority);
    }

    [Fact]
    public void ApplyTriage_twice_is_noop_second_time()
    {
        var c = NewMotor();
        c.ApplyTriage(ClaimPriority.Normal, 250_000, Now);
        c.ApplyTriage(ClaimPriority.High, 1, Now);
        Assert.Equal(2, c.DomainEvents.Count);
        Assert.Equal(ClaimPriority.Normal, c.Priority);
        Assert.Equal(250_000, c.ReserveAmountMinor);
    }

    [Fact]
    public void ApplyTriage_after_pickup_keeps_UnderReview()
    {
        var c = UnderReview();
        c.ApplyTriage(ClaimPriority.Normal, 250_000, Now);
        Assert.Equal(ClaimStatus.UnderReview, c.Status);
        Assert.Equal(ClaimPriority.Normal, c.Priority);
    }

    [Fact]
    public void ApplyTriage_does_not_overwrite_officer_reserve()
    {
        var c = UnderReview();
        c.AdjustReserve(Officer, 100_000, Now);
        c.ApplyTriage(ClaimPriority.Normal, 250_000, Now);
        Assert.Equal(100_000, c.ReserveAmountMinor);
    }

    [Fact]
    public void ApplyTriage_keeps_officer_set_zero_reserve()
    {
        var c = UnderReview();
        c.AdjustReserve(Officer, 0, Now);
        c.ApplyTriage(ClaimPriority.High, 250_000, Now);
        Assert.Equal(0, c.ReserveAmountMinor);
        Assert.Equal(ClaimPriority.High, c.Priority);
        Assert.Equal(ClaimStatus.UnderReview, c.Status);
        Assert.Equal(0, Assert.IsType<ClaimTriaged>(c.DomainEvents[^1]).ReserveMinor);
    }

    [Fact]
    public void ApplyTriage_on_closed_claim_is_noop()
    {
        var c = UnderReview();
        c.Reject(Officer, "Not covered", Now);
        var events = c.DomainEvents.Count;
        c.ApplyTriage(ClaimPriority.Normal, 250_000, Now);
        Assert.Equal(events, c.DomainEvents.Count);
        Assert.Equal(ClaimPriority.Unassessed, c.Priority);
    }

    [Fact]
    public void PickUp_twice_throws_InvalidClaimTransition()
    {
        var c = UnderReview();
        Assert.Throws<InvalidClaimTransitionException>(() => c.PickUp(Guid.NewGuid(), Now));
    }

    [Fact]
    public void Settle_by_non_assigned_officer_throws()
    {
        var c = UnderReview();
        Assert.Throws<InvalidClaimTransitionException>(() => c.Settle(Guid.NewGuid(), 100, null, Now));
    }

    [Fact]
    public void Settle_above_claimed_amount_throws_validation()
    {
        var c = UnderReview();
        Assert.Throws<ClaimValidationException>(() => c.Settle(Officer, 250_001, null, Now));
    }

    [Fact]
    public void Settle_sets_reserve_zero_and_closes()
    {
        var c = UnderReview();
        c.ApplyTriage(ClaimPriority.Normal, 250_000, Now);
        c.Settle(Officer, 200_000, "ok", Now);
        Assert.Equal(ClaimStatus.Settled, c.Status);
        Assert.Equal(200_000, c.SettledAmountMinor);
        Assert.Equal(0, c.ReserveAmountMinor);
        Assert.Equal(Now, c.ClosedAt);
        Assert.False(c.IsOpen);
    }

    [Fact]
    public void RequestInformation_then_ProvideInformation_returns_to_UnderReview()
    {
        var c = UnderReview();
        var r = c.RequestInformation(Officer, "Photos?", Now);
        Assert.Equal(ClaimStatus.InformationRequested, c.Status);
        Assert.True(r.IsOpen);
        c.ProvideInformation(Claimant, r.Id, "Attached", Now);
        Assert.Equal(ClaimStatus.UnderReview, c.Status);
        Assert.False(r.IsOpen);
    }

    [Fact]
    public void ProvideInformation_by_other_claimant_throws()
    {
        var c = UnderReview();
        var r = c.RequestInformation(Officer, "Photos?", Now);
        Assert.Throws<NotFoundException>(() => c.ProvideInformation(Guid.NewGuid(), r.Id, "x", Now));
    }


    [Fact]
    public void ProvideInformation_after_reject_throws_and_status_stays_Rejected()
    {
        var c = UnderReview();
        var r = c.RequestInformation(Officer, "Photos?", Now);
        c.Reject(Officer, "Not covered", Now);
        Assert.Throws<InvalidClaimTransitionException>(() => c.ProvideInformation(Claimant, r.Id, "x", Now));
        Assert.Equal(ClaimStatus.Rejected, c.Status);
    }

    [Fact]
    public void Reject_cancels_open_information_requests()
    {
        var c = UnderReview();
        var answered = c.RequestInformation(Officer, "Photos?", Now);
        var open = c.RequestInformation(Officer, "Police report?", Now);
        c.ProvideInformation(Claimant, answered.Id, "Attached", Now);
        var later = Now.AddHours(1);

        c.Reject(Officer, "Not covered", later);

        Assert.All(c.InformationRequests, r => Assert.False(r.IsOpen));
        Assert.Null(open.Response); // no fake claimant response
        Assert.Equal(later, open.CancelledAt);
        Assert.Null(answered.CancelledAt);
        Assert.Equal("Attached", answered.Response);
    }

    [Fact]
    public void Event_summaries_format_money_as_GBP_regardless_of_current_culture()
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("de-DE");
        try
        {
            var id = Guid.NewGuid();
            Assert.Equal("Triaged as High priority, reserve £12,000.00",
                new ClaimTriaged(id, Now, ClaimPriority.High, 1_200_000).Summary);
            Assert.Equal("Reserve adjusted from £12,000.00 to £800.50", new ReserveAdjusted(id, Now, 1_200_000, 80_050).Summary);
            Assert.Equal("Claim settled for £900.00", new ClaimSettled(id, Now, Claimant, "CLM-1", 90_000).Summary);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Reject_requires_reason()
    {
        var c = UnderReview();
        Assert.Throws<ClaimValidationException>(() => c.Reject(Officer, "  ", Now));
    }

    [Fact]
    public void Every_mutation_increments_Version()
    {
        var c = NewMotor();
        var later = Now.AddMinutes(5);
        var v = c.Version;
        void Step(Action a)
        {
            var events = c.DomainEvents.Count;
            a();
            Assert.Equal(v + 1, c.Version);
            Assert.Equal(events + 1, c.DomainEvents.Count);
            Assert.Equal(later, c.UpdatedAt);
            v = c.Version;
        }
        Step(() => c.ApplyTriage(ClaimPriority.Normal, 250_000, later));
        Step(() => c.PickUp(Officer, later));
        InformationRequest? req = null;
        Step(() => req = c.RequestInformation(Officer, "Q", later));
        Step(() => c.ProvideInformation(Claimant, req!.Id, "A", later));
        Step(() => c.AdjustReserve(Officer, 5, later));
        Step(() => c.RecordDocument(Claimant, Guid.NewGuid(), "a.pdf", later));
        Step(() => c.Settle(Officer, 100, null, later));

        var r = UnderReview();
        v = r.Version;
        c = r;
        Step(() => r.Reject(Officer, "No cover", later));
    }

    [Fact]
    public void Notifiable_events_carry_reference_and_recipients()
    {
        var c = UnderReview();
        var assigned = Assert.IsType<ClaimAssigned>(c.DomainEvents[^1]);
        Assert.Equal((Officer, Claimant, c.Reference), (assigned.OfficerId, assigned.ClaimantId, assigned.Reference));
        var request = c.RequestInformation(Officer, "Photos?", Now);
        Assert.Equal(c.Reference, Assert.IsType<InformationRequested>(c.DomainEvents[^1]).Reference);
        c.ProvideInformation(Claimant, request.Id, "Attached", Now);
        var provided = Assert.IsType<InformationProvided>(c.DomainEvents[^1]);
        Assert.Equal((Officer, c.Reference), (provided.OfficerId, provided.Reference));
        c.Reject(Officer, "Not covered", Now);
        Assert.Equal(c.Reference, Assert.IsType<ClaimRejected>(c.DomainEvents[^1]).Reference);
    }

    [Fact]
    public void RecordDocument_event_records_the_uploader()
    {
        var c = NewMotor();
        c.RecordDocument(Claimant, Guid.NewGuid(), "a.pdf", Now);
        Assert.Equal(Claimant, Assert.IsType<DocumentUploaded>(c.DomainEvents[^1]).UploadedBy);
    }
}
