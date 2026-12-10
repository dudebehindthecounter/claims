using System.Globalization;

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
    public string Summary => $"Triaged as {Priority} priority, reserve {Gbp.Format(ReserveMinor)}";
}

public record ClaimAssigned(Guid ClaimId, DateTimeOffset OccurredAt, Guid OfficerId, Guid ClaimantId, string Reference) : IDomainEvent
{
    public string Summary => "Claim picked up for review";
}

public record InformationRequested(Guid ClaimId, DateTimeOffset OccurredAt, Guid RequestId, Guid ClaimantId, string Reference,
    string Question) : IDomainEvent
{
    public string Summary => $"Information requested: {Question}";
}

public record InformationProvided(Guid ClaimId, DateTimeOffset OccurredAt, Guid RequestId, Guid OfficerId, string Reference) : IDomainEvent
{
    public string Summary => "Information provided by claimant";
}

public record ReserveAdjusted(Guid ClaimId, DateTimeOffset OccurredAt, long OldMinor, long NewMinor) : IDomainEvent
{
    public string Summary => $"Reserve adjusted from {Gbp.Format(OldMinor)} to {Gbp.Format(NewMinor)}";
}

public record ClaimSettled(Guid ClaimId, DateTimeOffset OccurredAt, Guid ClaimantId, string Reference, long AmountMinor) : IDomainEvent
{
    public string Summary => $"Claim settled for {Gbp.Format(AmountMinor)}";
}

public record ClaimRejected(Guid ClaimId, DateTimeOffset OccurredAt, Guid ClaimantId, string Reference, string Reason) : IDomainEvent
{
    public string Summary => $"Claim rejected: {Reason}";
}

public record DocumentUploaded(Guid ClaimId, DateTimeOffset OccurredAt, Guid DocumentId, string FileName, Guid UploadedBy) : IDomainEvent
{
    public string Summary => $"Document uploaded: {FileName}";
}

/// <summary>Formats minor units for event summaries as GBP (Assumption 1), independent of the server's culture.</summary>
internal static class Gbp
{
    private static readonly CultureInfo EnGb = CultureInfo.GetCultureInfo("en-GB");

    public static string Format(long minor) => string.Create(EnGb, $"£{Money.FromMinor(minor):N2}");
}
