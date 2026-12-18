using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Breakout.Api;
using Breakout.Infrastructure;
using Breakout.Infrastructure.Data;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;

var builder = WebApplication.CreateBuilder(args);

var adminPassword = builder.Configuration["Auth:AdminPassword"];
if (string.IsNullOrWhiteSpace(adminPassword) || adminPassword.Length < 8)
    throw new InvalidOperationException("ADMIN_PASSWORD must be set (at least 8 characters) in .env.");

builder.Services.AddBreakoutData(builder.Configuration);
builder.Services.AddSingleton(new AdminCredentials(adminPassword));
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// Keys stored in PostgreSQL so login cookies survive container restarts.
builder.Services.AddDataProtection().SetApplicationName("Breakout").PersistKeysToDbContext<BreakoutDbContext>();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = "breakout_auth";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Strict;
        // Served over plain HTTP on the home network; becomes Secure automatically behind HTTPS.
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        o.ExpireTimeSpan = TimeSpan.FromDays(30);
        o.SlidingExpiration = true;
        // An API: answer 401/403 instead of redirecting to a login page.
        o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
        o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
    });
builder.Services.AddAuthorization();

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1) }));
});

builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    // nginx in the web container forwards the client IP (used for login rate limiting).
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<BreakoutDbContext>();
    var log = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    await DatabaseInitializer.MigrateAsync(db, log, CancellationToken.None);
    var md = scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<MarketDataOptions>>().Value;
    await DatabaseInitializer.SeedUniverseAsync(db, app.Configuration["Seed:UniverseFile"] ?? "data/oslo-universe.csv",
        md.DailyCallLimit, md.CallsPerInstrument, log, CancellationToken.None);
    await DatabaseInitializer.SeedTemplatesAsync(db, TimeProvider.System, CancellationToken.None);
}

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));
app.MapAuthEndpoints();
app.MapBreakoutEndpoints();

app.Run();
