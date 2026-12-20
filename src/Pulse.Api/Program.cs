using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Pulse.Api.Checks;
using Pulse.Api.Data;
using Pulse.Api.Monitors;
using Pulse.Api.Notifications;
using Pulse.Api.Status;
using Pulse.Api.Users;

// Хеш пароля владельца для .env: dotnet run -- hash-password. До сборки приложения — база не нужна
if (args is ["hash-password"])
    return HashPasswordCommand.Run();

var builder = WebApplication.CreateBuilder(args);

// Строка подключения: User Secrets локально, переменная окружения в Docker
var connectionString = builder.Configuration.GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("Нет строки подключения ConnectionStrings:Postgres");

// EF Core на PostgreSQL, имена таблиц и колонок в snake_case
builder.Services.AddDbContext<AppDbContext>(options => options
    .UseNpgsql(connectionString)
    .UseSnakeCaseNamingConvention());

// Проверки здоровья: процесс жив и база отвечает
builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>();

// Настройки проверок из секции Checker; неверные значения роняют старт, а не первый тик
builder.Services.AddOptions<CheckerOptions>()
    .BindConfiguration(CheckerOptions.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();

// Telegram: токен и чат из User Secrets / .env; пустой токен выключает уведомления
builder.Services.AddOptions<TelegramOptions>()
    .BindConfiguration(TelegramOptions.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();

// Владелец из Owner:* (User Secrets / .env): Login и хеш пароля. Пусто — без владельца, половина или пароль вместо хеша — роняет старт
builder.Services.AddOptions<OwnerOptions>()
    .BindConfiguration(OwnerOptions.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();

// Создание владельца при старте; scoped — нужен AppDbContext
builder.Services.AddScoped<OwnerBootstrapper>();

// Проверка сайтов — typed client. Встроенный таймаут выключен: его отмену не отличить от остановки, таймаут ставит SiteChecker
builder.Services.AddHttpClient<SiteChecker>((sp, http) =>
{
    http.Timeout = Timeout.InfiniteTimeSpan;
    http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
        sp.GetRequiredService<IOptions<CheckerOptions>>().Value.UserAgent);
});

// Каждый запрос HttpClient пишет 4 строки Info; итог проверки и так пишет CheckRunner
builder.Logging.AddFilter("System.Net.Http.HttpClient.SiteChecker", LogLevel.Warning);

// Telegram — typed client. Свой таймаут: зависший Telegram не должен надолго держать тик
builder.Services.AddHttpClient<TelegramNotifier>(http => http.Timeout = TimeSpan.FromSeconds(10));

// Токен бота в адресе запроса — не пишем адреса запросов Telegram в лог
builder.Logging.AddFilter($"System.Net.Http.HttpClient.{nameof(TelegramNotifier)}", LogLevel.Warning);

// Один тик проверок; scoped — как AppDbContext, который он использует
builder.Services.AddScoped<CheckRunner>();

// Проверки в фоне, в том же процессе: цикл тиков раз в Checker:TickSeconds (D4)
builder.Services.AddHostedService<CheckWorker>();

// Чистка проверок старше Checker:RetentionDays: при старте и раз в сутки
builder.Services.AddHostedService<CleanupWorker>();

// Текущее время только через TimeProvider: в тестах подменяется на FakeTimeProvider (D10)
builder.Services.AddSingleton(TimeProvider.System);

// Enum в JSON строкой: "Up", а не 1
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

// Схема базы обновляется при старте, до приёма запросов (D8)
using (var scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();

    // Владелец при первом старте — после миграций (нужна таблица users), до приёма запросов (D15)
    await scope.ServiceProvider.GetRequiredService<OwnerBootstrapper>().RunAsync(app.Lifetime.ApplicationStopping);
}

// Выключенные уведомления не должны пройти незамеченными — одна строка в лог при старте
if (!app.Services.GetRequiredService<IOptions<TelegramOptions>>().Value.Enabled)
    app.Logger.LogWarning("Telegram:BotToken is empty, notifications are disabled");

// Страница статуса из wwwroot: «/» отдаёт index.html, сборки фронта нет (D9)
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapHealthChecks("/health");
app.MapMonitorEndpoints();
app.MapStatusEndpoints();

await app.RunAsync();
return 0;
