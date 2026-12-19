using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Pulse.Api.Checks;
using Testcontainers.PostgreSql;

namespace Pulse.Tests.Integration;

// Приложение в памяти на настоящем PostgreSQL в контейнере; база общая для всех тестов — см. IntegrationCollection
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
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

        // Воркеры меняли бы и удаляли данные под ногами у тестов, CheckWorker ещё и ходил бы в сеть; кому нужен — добавляет сам
        builder.ConfigureTestServices(services =>
        {
            services.Remove(services.Single(d => d.ImplementationType == typeof(CheckWorker)));
            services.Remove(services.Single(d => d.ImplementationType == typeof(CleanupWorker)));
        });
    }
}
