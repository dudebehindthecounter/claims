using Claims.Domain;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Claims.Api.Errors;

/// <summary>Maps domain and concurrency exceptions to RFC 7807 problem responses.</summary>
public sealed class DomainExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        var (status, title) = exception switch
        {
            ClaimValidationException e => (StatusCodes.Status400BadRequest, e.Message),
            InvalidClaimTransitionException e => (StatusCodes.Status409Conflict, e.Message),
            DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, "The claim was changed by someone else; reload and retry"),
            NotFoundException e => (StatusCodes.Status404NotFound, e.Message),
            BadHttpRequestException e => (e.StatusCode, "The request body could not be read."),
            _ => (0, ""),
        };
        if (status == 0) return false;

        context.Response.StatusCode = status;
        await context.Response.WriteAsJsonAsync(new ProblemDetails { Status = status, Title = title },
            options: null, contentType: "application/problem+json", cancellationToken: ct);
        return true;
    }
}
