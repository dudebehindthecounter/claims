namespace Claims.Domain;

public record NewClaim(Guid ClaimantId, ClaimType Type, Market Market, string PolicyNumber, DateOnly IncidentDate,
    string Description, long ClaimedAmountMinor, MotorDetails? Motor, PropertyDetails? Property);

public class Claim
{
    private readonly List<InformationRequest> _informationRequests = [];
    private readonly List<IDomainEvent> _domainEvents = [];

    /// <summary>Hex characters of the id used in the reference: 12 = 48 bits, so collisions are negligible at insurer
    /// volumes (about a 1 in 560 chance of any collision at 10^6 claims); a unique index rejects the rare one. A per-market sequence is future work.</summary>
    public const int ReferenceHexLength = 12;

    private Claim() { }

    public Guid Id { get; private set; }
    public string Reference { get; private set; } = "";
    public Guid ClaimantId { get; private set; }
    public ClaimType Type { get; private set; }
    public Market Market { get; private set; }
    public string PolicyNumber { get; private set; } = "";
    public DateOnly IncidentDate { get; private set; }
    public string Description { get; private set; } = "";
    public ClaimStatus Status { get; private set; }
    public ClaimPriority Priority { get; private set; }
    public Guid? AssignedOfficerId { get; private set; }
    public long ClaimedAmountMinor { get; private set; }
    public long ReserveAmountMinor { get; private set; }
    /// <summary>True once an officer has set the reserve (even to 0); triage then never replaces it.</summary>
    public bool ReserveSetByOfficer { get; private set; }
    public long? SettledAmountMinor { get; private set; }
    public string? DecisionNotes { get; private set; }
    public DateTimeOffset SubmittedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public int Version { get; private set; }
    public MotorDetails? Motor { get; private set; }
    public PropertyDetails? Property { get; private set; }

    public IReadOnlyList<InformationRequest> InformationRequests => _informationRequests;
    public IReadOnlyList<IDomainEvent> DomainEvents => _domainEvents;
    public bool IsOpen => Status is not (ClaimStatus.Settled or ClaimStatus.Rejected);

    public static Claim Submit(NewClaim input, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(input.Description)) throw new ClaimValidationException("Description is required.");
        if (string.IsNullOrWhiteSpace(input.PolicyNumber)) throw new ClaimValidationException("Policy number is required.");
        if (input.IncidentDate > DateOnly.FromDateTime(now.UtcDateTime))
            throw new ClaimValidationException("Incident date cannot be in the future.");
        if (input.ClaimedAmountMinor <= 0) throw new ClaimValidationException("Claimed amount must be greater than zero.");
        switch (input.Type)
        {
            case ClaimType.Motor when input.Motor is null || input.Property is not null:
                throw new ClaimValidationException("A motor claim requires motor details and no property details.");
            case ClaimType.Property when input.Property is null || input.Motor is not null:
                throw new ClaimValidationException("A property claim requires property details and no motor details.");
        }

        var id = Guid.NewGuid();
        var claim = new Claim
        {
            Id = id,
            Reference = "CLM-" + id.ToString("N")[..ReferenceHexLength].ToUpperInvariant(),
            ClaimantId = input.ClaimantId,
            Type = input.Type,
            Market = input.Market,
            PolicyNumber = input.PolicyNumber.Trim(),
            IncidentDate = input.IncidentDate,
            Description = input.Description.Trim(),
            Status = ClaimStatus.Submitted,
            Priority = ClaimPriority.Unassessed,
            ClaimedAmountMinor = input.ClaimedAmountMinor,
            SubmittedAt = now,
            UpdatedAt = now,
            Motor = input.Motor,
            Property = input.Property,
        };
        claim._domainEvents.Add(new ClaimSubmitted(id, now, input.ClaimantId, claim.Reference));
        return claim;
    }

    public void ApplyTriage(ClaimPriority priority, long initialReserveMinor, DateTimeOffset now)
    {
        if (Priority != ClaimPriority.Unassessed || !IsOpen) return;
        Priority = priority;
        if (!ReserveSetByOfficer) ReserveAmountMinor = initialReserveMinor;
        Touch(now, new ClaimTriaged(Id, now, Priority, ReserveAmountMinor));
    }

    public void PickUp(Guid officerId, DateTimeOffset now)
    {
        if (Status != ClaimStatus.Submitted || AssignedOfficerId is not null)
            throw new InvalidClaimTransitionException("Only an unassigned, submitted claim can be picked up.");
        AssignedOfficerId = officerId;
        Status = ClaimStatus.UnderReview;
        Touch(now, new ClaimAssigned(Id, now, officerId, ClaimantId, Reference));
    }

    public InformationRequest RequestInformation(Guid officerId, string question, DateTimeOffset now)
    {
        RequireAssignedOfficer(officerId);
        if (Status is not (ClaimStatus.UnderReview or ClaimStatus.InformationRequested))
            throw new InvalidClaimTransitionException($"Information cannot be requested while the claim is {Status}.");
        if (string.IsNullOrWhiteSpace(question)) throw new ClaimValidationException("Question is required.");
        var request = new InformationRequest(Id, question.Trim(), officerId, now);
        _informationRequests.Add(request);
        Status = ClaimStatus.InformationRequested;
        Touch(now, new InformationRequested(Id, now, request.Id, ClaimantId, Reference, request.Question));
        return request;
    }

    public void ProvideInformation(Guid claimantId, Guid requestId, string response, DateTimeOffset now)
    {
        // Another claimant's claim is reported as not found so existence is not leaked.
        if (claimantId != ClaimantId) throw new NotFoundException("Claim not found.");
        if (!IsOpen) throw new InvalidClaimTransitionException("A closed claim cannot receive information.");
        var request = _informationRequests.FirstOrDefault(r => r.Id == requestId && r.IsOpen)
                      ?? throw new NotFoundException("Open information request not found.");
        if (string.IsNullOrWhiteSpace(response)) throw new ClaimValidationException("Response is required.");
        request.Respond(response.Trim(), now);
        if (_informationRequests.All(r => !r.IsOpen)) Status = ClaimStatus.UnderReview;
        Touch(now, new InformationProvided(Id, now, request.Id, request.RequestedBy, Reference));
    }

    public void AdjustReserve(Guid officerId, long reserveMinor, DateTimeOffset now)
    {
        RequireAssignedOfficer(officerId);
        if (!IsOpen) throw new InvalidClaimTransitionException("A closed claim's reserve cannot be adjusted.");
        if (reserveMinor < 0) throw new ClaimValidationException("Reserve must not be negative.");
        var old = ReserveAmountMinor;
        ReserveAmountMinor = reserveMinor;
        ReserveSetByOfficer = true;
        Touch(now, new ReserveAdjusted(Id, now, old, reserveMinor));
    }

    public void Settle(Guid officerId, long amountMinor, string? notes, DateTimeOffset now)
    {
        RequireAssignedOfficer(officerId);
        if (Status != ClaimStatus.UnderReview)
            throw new InvalidClaimTransitionException($"A claim can only be settled while UnderReview (currently {Status}).");
        if (amountMinor <= 0 || amountMinor > ClaimedAmountMinor)
            throw new ClaimValidationException("Settlement must be greater than zero and not exceed the claimed amount.");
        SettledAmountMinor = amountMinor;
        DecisionNotes = notes;
        Status = ClaimStatus.Settled;
        Close(now);
        Touch(now, new ClaimSettled(Id, now, ClaimantId, Reference, amountMinor));
    }

    public void Reject(Guid officerId, string reason, DateTimeOffset now)
    {
        RequireAssignedOfficer(officerId);
        if (Status is not (ClaimStatus.UnderReview or ClaimStatus.InformationRequested))
            throw new InvalidClaimTransitionException($"A claim cannot be rejected while {Status}.");
        if (string.IsNullOrWhiteSpace(reason)) throw new ClaimValidationException("A rejection reason is required.");
        DecisionNotes = reason.Trim();
        Status = ClaimStatus.Rejected;
        Close(now);
        Touch(now, new ClaimRejected(Id, now, ClaimantId, Reference, DecisionNotes));
    }

    public void RecordDocument(Guid uploadedBy, Guid documentId, string fileName, DateTimeOffset now)
    {
        if (!IsOpen) throw new InvalidClaimTransitionException("Documents cannot be added to a closed claim.");
        Touch(now, new DocumentUploaded(Id, now, documentId, fileName, uploadedBy));
    }

    public void ClearDomainEvents() => _domainEvents.Clear();

    private void RequireAssignedOfficer(Guid officerId)
    {
        if (AssignedOfficerId is null || AssignedOfficerId != officerId)
            throw new InvalidClaimTransitionException("Only the assigned officer can perform this action.");
    }

    private void Close(DateTimeOffset now)
    {
        ClosedAt = now;
        ReserveAmountMinor = 0;
        // A closed claim cannot receive information, so unanswered requests are cancelled rather than left open.
        // (Settle requires UnderReview, which means none are open; Reject can come from InformationRequested.)
        foreach (var request in _informationRequests.Where(r => r.IsOpen)) request.Cancel(now);
    }

    private void Touch(DateTimeOffset now, IDomainEvent evt)
    {
        Version++;
        UpdatedAt = now;
        _domainEvents.Add(evt);
    }
}
