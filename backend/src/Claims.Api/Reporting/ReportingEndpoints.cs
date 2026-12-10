using Claims.Api.Auth;
using Claims.Api.Infrastructure.Persistence;

namespace Claims.Api.Reporting;

public static class ReportingEndpoints
{
    public static IEndpointRouteBuilder MapReportingEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api").RequireAuthorization("Officer").WithTags("Reporting")
            .ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status403Forbidden);

        g.MapGet("/workload/me", async (CurrentUser user, ClaimsDbContext db, TimeProvider time) =>
            Results.Ok(await WorkloadQueries.MineAsync(db, user.Id, time.GetUtcNow())))
            .WithName("GetMyWorkload").Produces<MyWorkloadDto>();
        g.MapGet("/workload/team", async (ClaimsDbContext db, TimeProvider time) =>
            Results.Ok(await WorkloadQueries.TeamAsync(db, time.GetUtcNow())))
            .WithName("GetTeamWorkload").Produces<TeamWorkloadDto>();
        g.MapGet("/liability/summary", async (ClaimsDbContext db, TimeProvider time) =>
            Results.Ok(await LiabilityQueries.SummaryAsync(db, time.GetUtcNow())))
            .WithName("GetLiabilitySummary").Produces<LiabilitySummaryDto>();

        return app;
    }
}
