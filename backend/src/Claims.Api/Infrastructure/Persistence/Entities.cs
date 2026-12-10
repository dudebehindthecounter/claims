namespace Claims.Api.Infrastructure.Persistence;

public class OutboxMessage
{
    public Guid Id { get; set; }
    public Guid ClaimId { get; set; }
    public string EventType { get; set; } = "";
    public string Payload { get; set; } = "";
    public DateTimeOffset OccurredAt { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    public int Attempts { get; set; }
}

public class ClaimTimelineEntry
{
    public Guid Id { get; set; }
    public Guid ClaimId { get; set; }
    public string EventType { get; set; } = "";
    public string Summary { get; set; } = "";
    public DateTimeOffset OccurredAt { get; set; }
}

public class ClaimDocument
{
    public Guid Id { get; set; }
    public Guid ClaimId { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long SizeBytes { get; set; }
    public string StorageKey { get; set; } = "";
    public Guid UploadedBy { get; set; }
    public DateTimeOffset UploadedAt { get; set; }
}

public class Notification
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid ClaimId { get; set; }
    public string Message { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
}

public class ProcessedMessage
{
    public Guid EventId { get; set; }
    public string Handler { get; set; } = "";
    public DateTimeOffset ProcessedAt { get; set; }
}
