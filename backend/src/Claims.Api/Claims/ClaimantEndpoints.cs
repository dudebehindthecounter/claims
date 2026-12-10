using Claims.Api.Auth;
using Claims.Api.Infrastructure.Persistence;
using Claims.Domain;
using Microsoft.EntityFrameworkCore;

namespace Claims.Api.Claims;

public static class ClaimantEndpoints
{
    public static IEndpointRouteBuilder MapClaimantEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/claims", async (SubmitClaimRequest request, CurrentUser user, ClaimsDbContext db, TimeProvider time) =>
        {
            var now = time.GetUtcNow();
            var claim = Claim.Submit(new NewClaim(user.Id, request.Type, request.Market, request.PolicyNumber ?? "",
                request.IncidentDate, request.Description ?? "", Money.ToMinor(request.ClaimedAmount),
                request.Motor, request.Property), now);
            db.Claims.Add(claim);
            await db.SaveChangesAsync();
            return Results.Created($"/api/claims/{claim.Id}", await ClaimQueries.GetDetailAsync(db, claim.Id, user, now));
        }).RequireAuthorization("Claimant")
            .WithName("SubmitClaim").WithTags("Claims")
            .Produces<ClaimDetailDto>(StatusCodes.Status201Created).ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status403Forbidden);

        app.MapGet("/api/claims/mine", async (CurrentUser user, ClaimsDbContext db, TimeProvider time) =>
            Results.Ok(await ClaimQueries.ListForClaimantAsync(db, user.Id, time.GetUtcNow())))
            .RequireAuthorization("Claimant")
            .WithName("ListMyClaims").WithTags("Claims")
            .Produces<List<ClaimSummaryDto>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status403Forbidden);

        app.MapGet("/api/claims/{id:guid}", async (Guid id, CurrentUser user, ClaimsDbContext db, TimeProvider time) =>
            Results.Ok(await ClaimQueries.GetDetailAsync(db, id, user, time.GetUtcNow())))
            .RequireAuthorization()
            .WithName("GetClaim").WithTags("Claims")
            .Produces<ClaimDetailDto>().ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        app.MapPost("/api/claims/{id:guid}/information-requests/{requestId:guid}/response",
            async (Guid id, Guid requestId, RespondRequest request, CurrentUser user, ClaimsDbContext db, TimeProvider time) =>
            {
                var now = time.GetUtcNow();
                await ClaimCommand.ExecuteAsync(db, id, claim =>
                {
                    if (claim.ClaimantId != user.Id) throw new NotFoundException("Claim not found.");
                    claim.ProvideInformation(user.Id, requestId, request.Response ?? "", now);
                });
                return Results.Ok(await ClaimQueries.GetDetailAsync(db, id, user, now));
            }).RequireAuthorization("Claimant")
            .WithName("RespondToInformationRequest").WithTags("Claims")
            .Produces<ClaimDetailDto>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);

        return app;
    }
}
