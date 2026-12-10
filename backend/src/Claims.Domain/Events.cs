namespace Claims.Domain;

public interface IDomainEvent
{
    Guid ClaimId { get; }
    DateTimeOffset OccurredAt { get; }
    string Summary { get; }
}

public record ClaimSubmitted(Guid ClaimId, DateTimeOffset OccurredAt, Guid ClaimantId, string Reference) : IDomainEvent
{
    public string Summary => $"Claim {Reference} submitted";
}

public record ClaimTriaged(Guid ClaimId, DateTimeOffset OccurredAt, ClaimPriority Priority, long ReserveMinor) : IDomainEvent
{
    public string Summary => $"Triaged as {Priority} priority, reserve {Money.FromMinor(ReserveMinor):0.00}";
}

public record ClaimAssigned(Guid ClaimId, DateTimeOffset OccurredAt, Guid OfficerId) : IDomainEvent
{
    public string Summary => "Claim picked up for review";
}

public record InformationRequested(Guid ClaimId, DateTimeOffset OccurredAt, Guid RequestId, Guid ClaimantId, string Question) : IDomainEvent
{
    public string Summary => $"Information requested: {Question}";
}

public record InformationProvided(Guid ClaimId, DateTimeOffset OccurredAt, Guid RequestId, Guid OfficerId) : IDomainEvent
{
    public string Summary => "Information provided by claimant";
}

public record ReserveAdjusted(Guid ClaimId, DateTimeOffset OccurredAt, long OldMinor, long NewMinor) : IDomainEvent
{
    public string Summary => $"Reserve adjusted from {Money.FromMinor(OldMinor):0.00} to {Money.FromMinor(NewMinor):0.00}";
}

public record ClaimSettled(Guid ClaimId, DateTimeOffset OccurredAt, Guid ClaimantId, long AmountMinor) : IDomainEvent
{
    public string Summary => $"Claim settled for {Money.FromMinor(AmountMinor):0.00}";
}

public record ClaimRejected(Guid ClaimId, DateTimeOffset OccurredAt, Guid ClaimantId, string Reason) : IDomainEvent
{
    public string Summary => $"Claim rejected: {Reason}";
}

public record DocumentUploaded(Guid ClaimId, DateTimeOffset OccurredAt, Guid DocumentId, string FileName) : IDomainEvent
{
    public string Summary => $"Document uploaded: {FileName}";
}
