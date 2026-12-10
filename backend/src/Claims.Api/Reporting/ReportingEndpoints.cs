using Claims.Api.Auth;
using Claims.Api.Infrastructure.Persistence;

namespace Claims.Api.Reporting;

public static class ReportingEndpoints
{
    public static IEndpointRouteBuilder MapReportingEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api").RequireAuthorization("Officer");

        g.MapGet("/workload/me", async (CurrentUser user, ClaimsDbContext db, TimeProvider time) =>
            Results.Ok(await WorkloadQueries.MineAsync(db, user.Id, time.GetUtcNow())));
        g.MapGet("/workload/team", async (ClaimsDbContext db, TimeProvider time) =>
            Results.Ok(await WorkloadQueries.TeamAsync(db, time.GetUtcNow())));
        g.MapGet("/liability/summary", async (ClaimsDbContext db, TimeProvider time) =>
            Results.Ok(await LiabilityQueries.SummaryAsync(db, time.GetUtcNow())));

        return app;
    }
}
