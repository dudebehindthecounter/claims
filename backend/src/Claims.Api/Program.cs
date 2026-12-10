using Claims.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;

var builder = WebApplication.CreateBuilder(args);

builder.Services.TryAddSingleton(TimeProvider.System);
var connectionString = builder.Configuration.GetConnectionString("Claims")
                       ?? throw new InvalidOperationException("ConnectionStrings:Claims is not configured.");
builder.Services.AddDbContext<ClaimsDbContext>(o => o.UseSqlite(connectionString));

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();
    var dataSource = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(connectionString).DataSource;
    if (Path.GetDirectoryName(dataSource) is { Length: > 0 } dir) Directory.CreateDirectory(dir);
    await db.Database.EnsureCreatedAsync();
    await SeedData.SeedAsync(db, app.Configuration.GetValue<bool>("Seed:SampleClaims"),
        scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow());
}

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.Run();

public partial class Program;
