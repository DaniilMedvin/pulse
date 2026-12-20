using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Pulse.Api.Data;

namespace Pulse.Api.Users;

public class OwnerBootstrapper(AppDbContext db, IOptions<OwnerOptions> options, TimeProvider time, ILogger<OwnerBootstrapper> logger)
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        // Владелец уже есть — Owner:* больше не читаем: новый хеш в .env пароль не меняет
        if (await db.Users.AnyAsync(u => u.IsOwner, cancellationToken))
            return;

        var owner = options.Value;
        if (!owner.Enabled)
        {
            logger.LogWarning("Owner:Login is empty and there is no owner, nobody can sign in");
            return;
        }

        var login = User.NormalizeLogin(owner.Login);
        db.Users.Add(new User
        {
            Login = login,
            PasswordHash = owner.PasswordHash,
            IsOwner = true,
            CreatedAt = time.GetUtcNowForDb(),
        });
        await db.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Owner {Login} created", login);
    }
}
