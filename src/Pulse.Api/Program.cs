using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Pulse.Api.Checks;
using Pulse.Api.Data;
using Pulse.Api.Monitors;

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

// Проверка сайтов — typed client. Встроенный таймаут выключен: его отмену не отличить от остановки, таймаут ставит SiteChecker
builder.Services.AddHttpClient<SiteChecker>((sp, http) =>
{
    http.Timeout = Timeout.InfiniteTimeSpan;
    http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
        sp.GetRequiredService<IOptions<CheckerOptions>>().Value.UserAgent);
});

// Один тик проверок; scoped — как AppDbContext, который он использует
builder.Services.AddScoped<CheckRunner>();

// Текущее время только через TimeProvider: в тестах подменяется на FakeTimeProvider (D10)
builder.Services.AddSingleton(TimeProvider.System);

// Enum в JSON строкой: "Up", а не 1
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

// Схема базы обновляется при старте, до приёма запросов (D8)
using (var scope = app.Services.CreateScope())
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();

app.MapHealthChecks("/health");
app.MapMonitorEndpoints();

app.Run();
