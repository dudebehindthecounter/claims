using Claims.Domain;

namespace Claims.Api.Auth;

/// <summary>The authenticated caller, read verbatim from the sub and role claims.</summary>
public sealed class CurrentUser(IHttpContextAccessor accessor)
{
    private System.Security.Claims.ClaimsPrincipal Principal =>
        accessor.HttpContext?.User ?? throw new InvalidOperationException("No HTTP context.");

    public Guid Id => Guid.Parse(Principal.FindFirst("sub")?.Value
                                 ?? throw new InvalidOperationException("Missing sub claim."));

    public UserRole Role => Enum.Parse<UserRole>(Principal.FindFirst("role")?.Value
                                                 ?? throw new InvalidOperationException("Missing role claim."));

    public bool IsOfficer => Role == UserRole.ClaimsOfficer;
}
