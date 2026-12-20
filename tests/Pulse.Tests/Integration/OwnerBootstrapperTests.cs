using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Pulse.Api.Data;
using Pulse.Api.Users;

namespace Pulse.Tests.Integration;

// База общая и владелец в ней уже есть (ApiFactory): каждый тест убирает пользователей внутри транзакции и откатывает её
[Collection(IntegrationCollection.Name)]
public class OwnerBootstrapperTests(ApiFactory factory)
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
    private static readonly string Hash = Passwords.Hash("secret");

    [Fact]
    public void Startup_creates_owner_from_settings()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var owner = db.Users.Single(u => u.IsOwner);
        Assert.Equal(ApiFactory.OwnerLogin, owner.Login);
        Assert.True(Passwords.Verify(owner.PasswordHash, ApiFactory.OwnerPassword));
    }

    [Fact]
    public async Task Creates_owner_when_there_is_none()
    {
        await InEmptyUsersAsync(async db =>
        {
            await RunAsync(db, " Boss ");

            var owner = await db.Users.SingleAsync();
            Assert.Equal("boss", owner.Login);
            Assert.Equal(Hash, owner.PasswordHash);
            Assert.True(owner.IsOwner);
            Assert.Equal(Now, owner.CreatedAt);
        });
    }

    [Fact]
    public async Task Does_not_create_second_owner()
    {
        await InEmptyUsersAsync(async db =>
        {
            await RunAsync(db, "boss");
            await RunAsync(db, "other");

            Assert.Equal("boss", (await db.Users.SingleAsync()).Login);
        });
    }

    [Fact]
    public async Task Regular_user_does_not_count_as_owner()
    {
        await InEmptyUsersAsync(async db =>
        {
            db.Users.Add(new User { Login = "someone", PasswordHash = Hash, CreatedAt = Now });
            await db.SaveChangesAsync();

            await RunAsync(db, "boss");

            Assert.True(await db.Users.AnyAsync(u => u.IsOwner && u.Login == "boss"));
        });
    }

    [Fact]
    public async Task Empty_login_creates_nobody()
    {
        await InEmptyUsersAsync(async db =>
        {
            await RunAsync(db, "", "");

            Assert.False(await db.Users.AnyAsync());
        });
    }

    [Fact]
    public void Password_instead_of_hash_fails_startup()
    {
        using var broken = factory.WithWebHostBuilder(b => b.UseSetting("Owner:PasswordHash", "owner-password"));

        var ex = Assert.Throws<OptionsValidationException>(() => broken.CreateClient());
        Assert.Contains("PasswordHash", ex.Message);
    }

    private static Task RunAsync(AppDbContext db, string login, string? passwordHash = null) =>
        new OwnerBootstrapper(
                db,
                Options.Create(new OwnerOptions { Login = login, PasswordHash = passwordHash ?? Hash }),
                new FakeTimeProvider(Now),
                NullLogger<OwnerBootstrapper>.Instance)
            .RunAsync(CancellationToken.None);

    private async Task InEmptyUsersAsync(Func<AppDbContext, Task> test)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Users.ExecuteDeleteAsync();

        await test(db);
    }
}
