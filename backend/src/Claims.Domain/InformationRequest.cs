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
    public bool IsOpen => Response is null;

    internal void Respond(string response, DateTimeOffset now)
    {
        Response = response;
        RespondedAt = now;
    }
}
