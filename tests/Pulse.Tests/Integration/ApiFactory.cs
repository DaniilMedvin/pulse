using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Pulse.Api.Checks;
using Pulse.Api.Users;
using Testcontainers.PostgreSql;

namespace Pulse.Tests.Integration;

// Приложение в памяти на настоящем PostgreSQL в контейнере; база общая для всех тестов — см. IntegrationCollection
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string OwnerLogin = "owner";
    public const string OwnerPassword = "owner-password";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17").Build();

    public Task InitializeAsync() => _postgres.StartAsync();

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    // UseSetting, а не ConfigureAppConfiguration: Program читает строку подключения сразу при сборке хоста
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Postgres", _postgres.GetConnectionString());

        // Тесты идут в Development и видят User Secrets разработчика: без этого слали бы сообщения настоящему боту
        builder.UseSetting("Telegram:BotToken", "");
        builder.UseSetting("Telegram:ChatId", "");

        // Свой владелец, а не из User Secrets: тесты знают его пароль и входят им
        builder.UseSetting("Owner:Login", OwnerLogin);
        builder.UseSetting("Owner:PasswordHash", Passwords.Hash(OwnerPassword));

        // Каждый тестовый клиент входит заново, все с одного адреса — боевой лимит 5 в минуту уронил бы прогон
        builder.UseSetting("Auth:LoginAttemptsPerMinute", "1000");

        // Воркеры меняли бы и удаляли данные под ногами у тестов, CheckWorker ещё и ходил бы в сеть; кому нужен — добавляет сам
        builder.ConfigureTestServices(services =>
        {
            services.Remove(services.Single(d => d.ImplementationType == typeof(CheckWorker)));
            services.Remove(services.Single(d => d.ImplementationType == typeof(CleanupWorker)));
        });
    }
}
