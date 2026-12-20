using Microsoft.EntityFrameworkCore;
using Npgsql;
using Pulse.Api.Data;

namespace Pulse.Api.Users;

public static class UserEndpoints
{
    public static void MapUserEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/users")
            .RequireAuthorization(policy => policy.RequireRole(AuthEndpoints.OwnerRole));

        group.MapGet("/", async (AppDbContext db, CancellationToken ct) =>
            await db.Users.AsNoTracking()
                .OrderBy(u => u.Id)
                .Select(u => UserResponse.From(u))
                .ToListAsync(ct));

        group.MapPost("/", async (CreateUserRequest request, AppDbContext db, TimeProvider time, CancellationToken ct) =>
        {
            var errors = request.Validate();
            if (errors.Count > 0)
                return Results.ValidationProblem(errors);

            var login = User.NormalizeLogin(request.Login!);
            var taken = Results.ValidationProblem(new Dictionary<string, string[]> { ["login"] = ["Логин занят"] });

            // Частый случай — без исключения: EF пишет неудачный INSERT в лог как fail, а это опечатка, не сбой
            if (await db.Users.AnyAsync(u => u.Login == login, ct))
                return taken;

            var user = new User
            {
                Login = login,
                PasswordHash = Passwords.Hash(request.Password!),
                CreatedAt = time.GetUtcNowForDb(),
            };
            db.Users.Add(user);

            // Окончательно занятость решает уникальный индекс: два одновременных запроса прошли бы проверку выше оба
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                return taken;
            }

            return Results.Created((string?)null, UserResponse.From(user));
        });

        group.MapDelete("/{id:int}", async (int id, AppDbContext db, CancellationToken ct) =>
        {
            if (await db.Users.Where(u => u.Id == id && !u.IsOwner).ExecuteDeleteAsync(ct) > 0)
                return Results.NoContent();

            return await db.Users.AnyAsync(u => u.Id == id, ct)
                ? Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Owner cannot be deleted")
                : Results.NotFound();
        });
    }
}
