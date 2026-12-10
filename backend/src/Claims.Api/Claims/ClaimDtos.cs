using Claims.Domain;

namespace Claims.Api.Claims;

public record SubmitClaimRequest(ClaimType Type, Market Market, string PolicyNumber, DateOnly IncidentDate,
    string Description, decimal ClaimedAmount, MotorDetails? Motor, PropertyDetails? Property);

public record ClaimSummaryDto(Guid Id, string Reference, ClaimType Type, Market Market, ClaimStatus Status,
    ClaimPriority Priority, decimal ClaimedAmount, decimal Reserve, Guid? AssignedOfficerId,
    string? AssignedOfficerName, DateTimeOffset SubmittedAt, int AgeDays);

public record InformationRequestDto(Guid Id, string Question, DateTimeOffset RequestedAt, string? Response, DateTimeOffset? RespondedAt);

public record DocumentDto(Guid Id, string FileName, string ContentType, long SizeBytes, DateTimeOffset UploadedAt);

public record TimelineEntryDto(string EventType, string Summary, DateTimeOffset OccurredAt);

public record ClaimDetailDto(ClaimSummaryDto Summary, string PolicyNumber, DateOnly IncidentDate, string Description,
    MotorDetails? Motor, PropertyDetails? Property, decimal? SettledAmount, string? DecisionNotes,
    IReadOnlyList<InformationRequestDto> InformationRequests, IReadOnlyList<DocumentDto> Documents,
    IReadOnlyList<TimelineEntryDto> Timeline);

public record RespondRequest(string Response);

public record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);

public record RequestInformationRequest(string Question);

public record AdjustReserveRequest(decimal Amount);

public record SettleRequest(decimal Amount, string? Notes);

public record RejectRequest(string Reason);
