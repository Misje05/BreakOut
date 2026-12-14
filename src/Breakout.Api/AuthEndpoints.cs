using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Breakout.Api;

public sealed class AdminCredentials(string password)
{
    private readonly byte[] _hash = SHA256.HashData(Encoding.UTF8.GetBytes(password));

    /// <summary>Constant-time comparison so response timing does not leak the password.</summary>
    public bool Verify(string? candidate) =>
        candidate is not null &&
        CryptographicOperations.FixedTimeEquals(_hash, SHA256.HashData(Encoding.UTF8.GetBytes(candidate)));
}

public sealed record LoginRequest(string? Password);

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth");

        auth.MapPost("/login", async (LoginRequest req, AdminCredentials creds, HttpContext ctx, ILogger<AdminCredentials> log) =>
        {
            if (!creds.Verify(req.Password))
            {
                log.LogWarning("Failed login from {Ip}", ctx.Connection.RemoteIpAddress);
                return Results.Problem("Feil passord.", statusCode: 401);
            }
            var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, "admin")], CookieAuthenticationDefaults.AuthenticationScheme);
            await ctx.SignInAsync(new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = true });
            return Results.NoContent();
        }).RequireRateLimiting("login");

        auth.MapPost("/logout", async (HttpContext ctx) =>
        {
            await ctx.SignOutAsync();
            return Results.NoContent();
        });

        auth.MapGet("/me", (ClaimsPrincipal user) =>
            user.Identity?.IsAuthenticated == true ? Results.Ok(new { name = user.Identity.Name }) : Results.Unauthorized());
    }
}
