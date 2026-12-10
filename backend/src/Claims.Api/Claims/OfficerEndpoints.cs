using Claims.Api.Auth;
using Claims.Api.Infrastructure.Persistence;
using Claims.Domain;

namespace Claims.Api.Claims;

public static class OfficerEndpoints
{
    public static IEndpointRouteBuilder MapOfficerEndpoints(this IEndpointRouteBuilder app)
    {
        var officer = app.MapGroup("/api/claims").RequireAuthorization("Officer").WithTags("Claims")
            .ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status403Forbidden);

        officer.MapGet("/", async (ClaimStatus? status, Market? market, ClaimType? type, ClaimPriority? priority,
            string? assigned, bool? open, int? page, int? pageSize, CurrentUser user, ClaimsDbContext db, TimeProvider time) =>
            Results.Ok(await ClaimQueries.ListQueueAsync(db,
                new QueueFilter(status, market, type, priority, assigned ?? "any", open ?? false),
                page ?? 1, pageSize ?? 20, user.Id, time.GetUtcNow())))
            .WithName("ListClaimQueue").Produces<PagedResult<ClaimSummaryDto>>();

        officer.MapPost("/{id:guid}/pickup", (Guid id, CurrentUser user, ClaimsDbContext db, TimeProvider time) =>
            Command(id, user, db, time, (c, now) => c.PickUp(user.Id, now)))
            .WithName("PickUpClaim").Produces<ClaimDetailDto>().ProducesCommandErrors();

        officer.MapPost("/{id:guid}/information-requests", async (Guid id, RequestInformationRequest body, CurrentUser user,
            ClaimsDbContext db, TimeProvider time) =>
        {
            var detail = await RunAsync(id, user, db, time, (c, now) => c.RequestInformation(user.Id, body.Question ?? "", now));
            return Results.Created($"/api/claims/{id}", detail);
        }).WithName("RequestInformation").Produces<ClaimDetailDto>(StatusCodes.Status201Created).ProducesCommandErrors();

        officer.MapPut("/{id:guid}/reserve", (Guid id, AdjustReserveRequest body, CurrentUser user, ClaimsDbContext db, TimeProvider time) =>
            Command(id, user, db, time, (c, now) => c.AdjustReserve(user.Id, Money.ToMinor(body.Amount), now)))
            .WithName("AdjustReserve").Produces<ClaimDetailDto>().ProducesCommandErrors();

        officer.MapPost("/{id:guid}/settle", (Guid id, SettleRequest body, CurrentUser user, ClaimsDbContext db, TimeProvider time) =>
            Command(id, user, db, time, (c, now) => c.Settle(user.Id, Money.ToMinor(body.Amount), body.Notes, now)))
            .WithName("SettleClaim").Produces<ClaimDetailDto>().ProducesCommandErrors();

        officer.MapPost("/{id:guid}/reject", (Guid id, RejectRequest body, CurrentUser user, ClaimsDbContext db, TimeProvider time) =>
            Command(id, user, db, time, (c, now) => c.Reject(user.Id, body.Reason ?? "", now)))
            .WithName("RejectClaim").Produces<ClaimDetailDto>().ProducesCommandErrors();

        return app;
    }

    private static RouteHandlerBuilder ProducesCommandErrors(this RouteHandlerBuilder b) =>
        b.ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

    private static async Task<IResult> Command(Guid id, CurrentUser user, ClaimsDbContext db, TimeProvider time,
        Action<Claim, DateTimeOffset> action) => Results.Ok(await RunAsync(id, user, db, time, action));

    /// <summary>Load the claim, call one domain method, save (retrying once on a concurrency conflict), and return the new detail.</summary>
    private static async Task<ClaimDetailDto> RunAsync(Guid id, CurrentUser user, ClaimsDbContext db, TimeProvider time,
        Action<Claim, DateTimeOffset> action)
    {
        // The clock is read inside the lambda so a retried attempt is stamped with its own (later) time.
        await ClaimCommand.ExecuteAsync(db, id, c => action(c, time.GetUtcNow()));
        return await ClaimQueries.GetDetailAsync(db, id, user, time.GetUtcNow());
    }
}
