using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Pulse.Api.Data;
using Pulse.Api.Users;

namespace Pulse.Api.Notifications;

public static class TelegramSettingsEndpoints
{
    public static void MapTelegramSettingsEndpoints(this IEndpointRouteBuilder app)
    {
        // Бот вошедшего пользователя (D16). Токен только на запись: ответ говорит лишь, задан ли он
        var group = app.MapGroup("/api/me/telegram");

        group.MapGet("/", async (ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
            await db.Users.AsNoTracking()
                .Where(u => u.Id == user.GetUserId())
                .Select(u => new TelegramSettingsResponse(u.TelegramBotToken != null, u.TelegramChatId))
                .SingleAsync(ct));

        group.MapPut("/", async (TelegramSettingsRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            var errors = request.Validate();
            if (errors.Count > 0)
                return Results.ValidationProblem(errors);

            var me = await db.Users.SingleAsync(u => u.Id == user.GetUserId(), ct);

            // Пустой токен — оставить прежний: страница не знает токена и не может прислать его обратно при смене chat_id
            if (request.HasBotToken)
                me.TelegramBotToken = request.BotToken!.Trim();
            else if (me.TelegramBotToken is null)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["botToken"] = ["Бот ещё не задан — нужен токен"] });

            me.TelegramChatId = request.ChatId!.Trim();
            await db.SaveChangesAsync(ct);

            return Results.Ok(new TelegramSettingsResponse(true, me.TelegramChatId));
        });

        group.MapDelete("/", async (ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            await db.Users
                .Where(u => u.Id == user.GetUserId())
                .ExecuteUpdateAsync(s => s
                    .SetProperty(u => u.TelegramBotToken, (string?)null)
                    .SetProperty(u => u.TelegramChatId, (string?)null), ct);
            return Results.NoContent();
        });
    }
}
