using Claims.Api.Infrastructure.Persistence;
using Claims.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Claims.Tests.Api;

/// <summary>
/// A factory whose DbContexts carry <see cref="InterleavingInterceptor"/>, so a test can make another writer save a claim
/// exactly between some operation's load and its save (a deterministic optimistic-concurrency conflict).
/// </summary>
public sealed class InterleavingFactory : ClaimsApiFactory
{
    public InterleavingInterceptor Interceptor { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureServices(s => s.ConfigureDbContext<ClaimsDbContext>(o => o.AddInterceptors(Interceptor)));
    }

    /// <summary>Saves <paramref name="change"/> to the claim from a separate context (another writer).</summary>
    public async Task InterleaveAsync(Guid claimId, Action<Claim> change)
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();
        var claim = await db.Claims.Include(c => c.InformationRequests).SingleAsync(c => c.Id == claimId);
        change(claim);
        await db.SaveChangesAsync();
    }
}

/// <summary>
/// When armed, the next SaveChanges that updates an existing claim first runs the interloper (once), so the claim's
/// Version moves on underneath it and that save fails with DbUpdateConcurrencyException.
/// </summary>
public sealed class InterleavingInterceptor : SaveChangesInterceptor
{
    private Func<Guid, Task>? _interloper;

    public void ArmOnce(Func<Guid, Task> interloper) => Volatile.Write(ref _interloper, interloper);

    public bool Fired { get; private set; }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
        InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        var modified = eventData.Context?.ChangeTracker.Entries<Claim>().FirstOrDefault(e => e.State == EntityState.Modified);
        if (modified is not null && Interlocked.Exchange(ref _interloper, null) is { } interloper)
        {
            await interloper(modified.Entity.Id);
            Fired = true;
        }
        return result;
    }
}
