using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Pulse.Api.Checks;
using Pulse.Api.Notifications;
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

        // Свой владелец, а не из User Secrets: тесты знают его пароль и входят им
        builder.UseSetting("Owner:Login", OwnerLogin);
        builder.UseSetting("Owner:PasswordHash", Passwords.Hash(OwnerPassword));

        // Каждый тестовый клиент входит заново, все с одного адреса — боевой лимит 5 в минуту уронил бы прогон
        builder.UseSetting("Auth:LoginAttemptsPerMinute", "1000");

        // Ни один тест не ходит в настоящий Telegram: у тестовых пользователей есть боты, а воркер CheckWorkerTests проверяет всю общую базу.
        // ConfigureServices, а не ConfigureTestServices: тест со своей заглушкой (WithWebHostBuilder) регистрирует её позже и перекрывает эту
        builder.ConfigureServices(services => services.AddHttpClient<TelegramNotifier>()
            .ConfigurePrimaryHttpMessageHandler(() => new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)))));

        // Воркеры меняли бы и удаляли данные под ногами у тестов, CheckWorker ещё и ходил бы в сеть; кому нужен — добавляет сам
        builder.ConfigureTestServices(services =>
        {
            services.Remove(services.Single(d => d.ImplementationType == typeof(CheckWorker)));
            services.Remove(services.Single(d => d.ImplementationType == typeof(CleanupWorker)));
        });
    }
}
