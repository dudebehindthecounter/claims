namespace Claims.Domain;

public class InformationRequest
{
    private InformationRequest() { }

    internal InformationRequest(Guid claimId, string question, Guid requestedBy, DateTimeOffset requestedAt)
    {
        Id = Guid.NewGuid();
        ClaimId = claimId;
        Question = question;
        RequestedBy = requestedBy;
        RequestedAt = requestedAt;
    }

    public Guid Id { get; private set; }
    public Guid ClaimId { get; private set; }
    public string Question { get; private set; } = "";
    public Guid RequestedBy { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public string? Response { get; private set; }
    public DateTimeOffset? RespondedAt { get; private set; }
    /// <summary>Set when the claim closed while the request was unanswered; the claimant can no longer respond.</summary>
    public DateTimeOffset? CancelledAt { get; private set; }
    public bool IsOpen => Response is null && CancelledAt is null;

    internal void Respond(string response, DateTimeOffset now)
    {
        Response = response;
        RespondedAt = now;
    }

    internal void Cancel(DateTimeOffset now) => CancelledAt = now;
}
