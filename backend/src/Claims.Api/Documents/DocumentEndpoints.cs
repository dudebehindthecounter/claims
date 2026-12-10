using Claims.Api.Auth;
using Claims.Api.Claims;
using Claims.Api.Infrastructure.Documents;
using Claims.Api.Infrastructure.Persistence;
using Claims.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Claims.Api.Documents;

public static class DocumentEndpoints
{
    private const long DefaultMaxBytes = 10 * 1024 * 1024;
    private const int MaxFileNameLength = 255;

    // Declared content type -> magic bytes the content must start with.
    private static readonly Dictionary<string, byte[]> Signatures = new(StringComparer.OrdinalIgnoreCase)
    {
        ["application/pdf"] = "%PDF"u8.ToArray(),
        ["image/jpeg"] = [0xFF, 0xD8, 0xFF],
        ["image/png"] = [0x89, 0x50, 0x4E, 0x47],
    };

    public static IEndpointRouteBuilder MapDocumentEndpoints(this IEndpointRouteBuilder app)
    {
        var maxBytes = app.ServiceProvider.GetRequiredService<IConfiguration>().GetValue("Documents:MaxBytes", DefaultMaxBytes);
        // Allow the request through a little above the limit so oversize files get our 400, not the server's 413.
        var requestLimit = maxBytes + 1024 * 1024;

        app.MapPost("/api/claims/{id:guid}/documents", async (Guid id, IFormFile? file, CurrentUser user, ClaimsDbContext db,
                DocumentStorage storage, TimeProvider time, CancellationToken ct) =>
            {
                var claim = await db.Claims.Include(c => c.InformationRequests).FirstOrDefaultAsync(c => c.Id == id, ct);
                if (claim is null || (!user.IsOfficer && claim.ClaimantId != user.Id)) throw new NotFoundException("Claim not found.");

                var contentType = await ValidateAsync(file, maxBytes, ct);
                var documentId = Guid.NewGuid();
                var fileName = Path.GetFileName(file!.FileName);
                if (fileName.Length > MaxFileNameLength) fileName = fileName[..MaxFileNameLength];

                string key;
                await using (var stream = file.OpenReadStream()) key = await storage.SaveAsync(stream, ct);
                try
                {
                    // On a retry the tracker is cleared, so the document row is added again with the reloaded claim,
                    // and the clock is read again so the retried attempt is stamped with its own time.
                    var now = default(DateTimeOffset);
                    await ClaimCommand.ExecuteAsync(db, id, c =>
                    {
                        now = time.GetUtcNow();
                        c.RecordDocument(user.Id, documentId, fileName, now);
                        db.Documents.Add(new ClaimDocument
                        {
                            Id = documentId, ClaimId = id, FileName = fileName, ContentType = contentType, SizeBytes = file.Length,
                            StorageKey = key, UploadedBy = user.Id, UploadedAt = now,
                        });
                    }, loaded: claim, ct);
                    return Results.Created($"/api/claims/{id}/documents/{documentId}",
                        new DocumentDto(documentId, fileName, contentType, file.Length, now));
                }
                catch
                {
                    storage.Delete(key);
                    throw;
                }
            }).RequireAuthorization()
            .DisableAntiforgery()
            .WithMetadata(new RequestSizeLimitAttribute(requestLimit),
                new RequestFormLimitsAttribute { MultipartBodyLengthLimit = requestLimit })
            .WithName("UploadDocument").WithTags("Documents")
            .Produces<DocumentDto>(StatusCodes.Status201Created).ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        app.MapGet("/api/claims/{id:guid}/documents/{documentId:guid}",
            async (Guid id, Guid documentId, CurrentUser user, ClaimsDbContext db, DocumentStorage storage, CancellationToken ct) =>
            {
                var claim = await db.Claims.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
                if (claim is null || (!user.IsOfficer && claim.ClaimantId != user.Id)) throw new NotFoundException("Document not found.");
                var document = await db.Documents.AsNoTracking().FirstOrDefaultAsync(d => d.Id == documentId && d.ClaimId == id, ct)
                               ?? throw new NotFoundException("Document not found.");
                return Results.File(storage.OpenRead(document.StorageKey), document.ContentType, document.FileName);
            }).RequireAuthorization()
            .WithName("DownloadDocument").WithTags("Documents")
            .Produces(StatusCodes.Status200OK, typeof(void), "application/pdf", "image/jpeg", "image/png")
            .ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }

    /// <summary>Checks presence, size, declared type and magic bytes. Returns the normalised content type.</summary>
    private static async Task<string> ValidateAsync(IFormFile? file, long maxBytes, CancellationToken ct)
    {
        if (file is null || file.Length == 0) throw new ClaimValidationException("A non-empty file is required.");
        if (file.Length > maxBytes) throw new ClaimValidationException($"File exceeds the {maxBytes / (1024 * 1024)} MB limit.");
        var declared = (file.ContentType ?? "").Split(';')[0].Trim().ToLowerInvariant();
        if (!Signatures.TryGetValue(declared, out var signature))
            throw new ClaimValidationException("Only PDF, JPEG and PNG files are accepted.");

        var head = new byte[signature.Length];
        await using var stream = file.OpenReadStream();
        var read = await stream.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false, ct);
        if (read < signature.Length || !head.AsSpan().SequenceEqual(signature))
            throw new ClaimValidationException("File content does not match its declared type.");
        return declared;
    }
}
