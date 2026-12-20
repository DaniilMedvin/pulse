using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Pulse.Api.Data;

namespace Pulse.Api.Users;

public static class AuthEndpoints
{
    public const string OwnerRole = "owner";
    public const string LoginRateLimit = "login";

    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth");

        group.MapPost("/login", async (LoginRequest request, AppDbContext db, HttpContext http, CancellationToken ct) =>
        {
            var login = User.NormalizeLogin(request.Login ?? "");
            var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Login == login, ct);

            // Хеш считаем и для несуществующего логина: иначе ответ «нет логина» быстрее «не тот пароль» и логины подбираются по времени
            var passwordOk = Passwords.Verify(user?.PasswordHash ?? Passwords.DummyHash, request.Password ?? "");
            if (user is null || !passwordOk)
                return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Wrong login or password");

            Claim[] claims =
            [
                new(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new(ClaimTypes.Name, user.Login),
                .. user.IsOwner ? [new Claim(ClaimTypes.Role, OwnerRole)] : Array.Empty<Claim>(),
            ];
            var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
            await http.SignInAsync(principal, new AuthenticationProperties { IsPersistent = true });

            return Results.NoContent();
        })
        .AllowAnonymous()
        .RequireRateLimiting(LoginRateLimit);

        group.MapPost("/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync();
            return Results.NoContent();
        })
        .AllowAnonymous();

        group.MapGet("/me", (ClaimsPrincipal user) =>
            new MeResponse(user.Identity!.Name!, user.IsInRole(OwnerRole)));
    }
}
