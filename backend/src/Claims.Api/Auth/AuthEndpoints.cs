using Claims.Api.Infrastructure.Persistence;
using Claims.Domain;
using Microsoft.EntityFrameworkCore;

namespace Claims.Api.Auth;

public record LoginRequest(string Email);
public record UserDto(Guid Id, string Email, string DisplayName, UserRole Role);
public record LoginResponse(string Token, UserDto User);

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/auth/login", async (LoginRequest request, ClaimsDbContext db, TokenService tokens, CancellationToken ct) =>
        {
            var email = request.Email?.Trim() ?? "";
            var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Email == email, ct);
            return user is null
                ? Results.Problem(title: "Unknown user", detail: "No demo user has that email.", statusCode: StatusCodes.Status401Unauthorized)
                : Results.Ok(new LoginResponse(tokens.Issue(user), ToDto(user)));
        }).AllowAnonymous()
          .WithName("Login").WithTags("Auth")
          .Produces<LoginResponse>().ProducesProblem(StatusCodes.Status401Unauthorized);

        app.MapGet("/api/me", async (CurrentUser current, ClaimsDbContext db, CancellationToken ct) =>
        {
            var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == current.Id, ct);
            return user is null ? Results.Unauthorized() : Results.Ok(ToDto(user));
        }).RequireAuthorization()
          .WithName("GetMe").WithTags("Auth")
          .Produces<UserDto>().ProducesProblem(StatusCodes.Status401Unauthorized);

        return app;
    }

    private static UserDto ToDto(User u) => new(u.Id, u.Email, u.DisplayName, u.Role);
}
