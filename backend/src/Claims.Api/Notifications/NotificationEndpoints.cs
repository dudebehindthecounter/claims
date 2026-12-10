using Claims.Api.Auth;
using Claims.Api.Infrastructure.Persistence;
using Claims.Domain;
using Microsoft.EntityFrameworkCore;

namespace Claims.Api.Notifications;

public record NotificationDto(Guid Id, Guid ClaimId, string Message, DateTimeOffset CreatedAt, bool Read);

public static class NotificationEndpoints
{
    public static IEndpointRouteBuilder MapNotificationEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/notifications", async (bool? unreadOnly, CurrentUser user, ClaimsDbContext db) =>
        {
            var query = db.Notifications.AsNoTracking().Where(n => n.UserId == user.Id);
            if (unreadOnly == true) query = query.Where(n => n.ReadAt == null);
            var items = await query.OrderByDescending(n => n.CreatedAt).Take(50)
                .Select(n => new NotificationDto(n.Id, n.ClaimId, n.Message, n.CreatedAt, n.ReadAt != null))
                .ToListAsync();
            return Results.Ok(items);
        }).RequireAuthorization()
            .WithName("ListNotifications").WithTags("Notifications")
            .Produces<List<NotificationDto>>().ProducesProblem(StatusCodes.Status401Unauthorized);

        app.MapPost("/api/notifications/{id:guid}/read", async (Guid id, CurrentUser user, ClaimsDbContext db, TimeProvider time) =>
        {
            // Someone else's notification is reported exactly like a missing one.
            var notification = await db.Notifications.FirstOrDefaultAsync(n => n.Id == id && n.UserId == user.Id)
                               ?? throw new NotFoundException("Notification not found.");
            notification.ReadAt ??= time.GetUtcNow();
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAuthorization()
            .WithName("MarkNotificationRead").WithTags("Notifications")
            .Produces(StatusCodes.Status204NoContent).ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }
}
