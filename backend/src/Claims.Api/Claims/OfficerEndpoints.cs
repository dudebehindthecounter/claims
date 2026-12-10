using Claims.Api.Auth;
using Claims.Api.Infrastructure.Persistence;
using Claims.Domain;
using Microsoft.EntityFrameworkCore;

namespace Claims.Api.Claims;

public static class OfficerEndpoints
{
    public static IEndpointRouteBuilder MapOfficerEndpoints(this IEndpointRouteBuilder app)
    {
        var officer = app.MapGroup("/api/claims").RequireAuthorization("Officer");

        officer.MapGet("/", async (ClaimStatus? status, Market? market, ClaimType? type, ClaimPriority? priority,
            string? assigned, int? page, int? pageSize, CurrentUser user, ClaimsDbContext db, TimeProvider time) =>
            Results.Ok(await ClaimQueries.ListQueueAsync(db, new QueueFilter(status, market, type, priority, assigned ?? "any"),
                page ?? 1, pageSize ?? 20, user.Id, time.GetUtcNow())));

        officer.MapPost("/{id:guid}/pickup", (Guid id, CurrentUser user, ClaimsDbContext db, TimeProvider time) =>
            Command(id, user, db, time, (c, now) => c.PickUp(user.Id, now)));

        officer.MapPost("/{id:guid}/information-requests", async (Guid id, RequestInformationRequest body, CurrentUser user,
            ClaimsDbContext db, TimeProvider time) =>
        {
            var detail = await RunAsync(id, user, db, time, (c, now) => c.RequestInformation(user.Id, body.Question ?? "", now));
            return Results.Created($"/api/claims/{id}", detail);
        });

        officer.MapPut("/{id:guid}/reserve", (Guid id, AdjustReserveRequest body, CurrentUser user, ClaimsDbContext db, TimeProvider time) =>
            Command(id, user, db, time, (c, now) => c.AdjustReserve(user.Id, Money.ToMinor(body.Amount), now)));

        officer.MapPost("/{id:guid}/settle", (Guid id, SettleRequest body, CurrentUser user, ClaimsDbContext db, TimeProvider time) =>
            Command(id, user, db, time, (c, now) => c.Settle(user.Id, Money.ToMinor(body.Amount), body.Notes, now)));

        officer.MapPost("/{id:guid}/reject", (Guid id, RejectRequest body, CurrentUser user, ClaimsDbContext db, TimeProvider time) =>
            Command(id, user, db, time, (c, now) => c.Reject(user.Id, body.Reason ?? "", now)));

        return app;
    }

    private static async Task<IResult> Command(Guid id, CurrentUser user, ClaimsDbContext db, TimeProvider time,
        Action<Claim, DateTimeOffset> action) => Results.Ok(await RunAsync(id, user, db, time, action));

    /// <summary>Load the claim, call one domain method, save, and return the new detail.</summary>
    private static async Task<ClaimDetailDto> RunAsync(Guid id, CurrentUser user, ClaimsDbContext db, TimeProvider time,
        Action<Claim, DateTimeOffset> action)
    {
        var now = time.GetUtcNow();
        var claim = await db.Claims.Include(c => c.InformationRequests).FirstOrDefaultAsync(c => c.Id == id)
                    ?? throw new NotFoundException("Claim not found.");
        action(claim, now);
        await db.SaveChangesAsync();
        return await ClaimQueries.GetDetailAsync(db, id, user, now);
    }
}
