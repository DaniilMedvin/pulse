using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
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

// Владелец из Owner:* (User Secrets / .env): Login и хеш пароля. Пусто — без владельца, половина или пароль вместо хеша — роняет старт
builder.Services.AddOptions<OwnerOptions>()
    .BindConfiguration(OwnerOptions.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();

// Создание владельца при старте; scoped — нужен AppDbContext
builder.Services.AddScoped<OwnerBootstrapper>();

// Вход: лимит попыток из секции Auth
builder.Services.AddOptions<AuthOptions>()
    .BindConfiguration(AuthOptions.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();

// Вход по cookie (D15). HttpOnly — JS её не читает; SameSite=Strict — чужой сайт не отправит запрос от имени вошедшего
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "pulse_auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.ExpireTimeSpan = TimeSpan.FromDays(14);
        options.SlidingExpiration = true;

        // Каждый запрос с cookie: пользователь ещё есть в базе — один запрос по первичному ключу
        options.Events.OnValidatePrincipal = UserClaims.RejectDeletedUserAsync;

        // По умолчанию схема отвечает редиректом 302 на /Account/Login — для API нужен код, страница сама решит, куда идти
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });

// Закрыто по умолчанию: эндпоинт без явного AllowAnonymous требует вход — забытый новый эндпоинт не окажется открытым
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

// Перебор пароля: попыток входа с одного IP в минуту — Auth:LoginAttemptsPerMinute, сверх — 429
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(AuthEndpoints.LoginRateLimit, http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = http.RequestServices.GetRequiredService<IOptions<AuthOptions>>().Value.LoginAttemptsPerMinute,
            Window = TimeSpan.FromMinutes(1),
        }));
});

// За своим nginx (D18): IP клиента и https — из X-Forwarded-*, но только от подсети compose. Пусто — заголовкам не верим
var proxyNetwork = builder.Configuration["ForwardedHeaders:KnownNetwork"];
if (!string.IsNullOrWhiteSpace(proxyNetwork))
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        // По умолчанию доверен loopback: внутри контейнера это сам контейнер, а не nginx
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(proxyNetwork));
    });
}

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

// Первым: лимит входа и cookie ниже должны видеть уже настоящий IP и схему. Без настройки KnownNetwork ничего не делает
app.UseForwardedHeaders();

// Страница статуса из wwwroot: «/» отдаёт index.html, сборки фронта нет (D9)
app.UseDefaultFiles();
app.UseStaticFiles();

// Статика выше проверки входа — открыта: в HTML и JS нет данных, данные отдаёт API под входом
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapHealthChecks("/health").AllowAnonymous();
app.MapAuthEndpoints();
app.MapUserEndpoints();
app.MapMonitorEndpoints();
app.MapStatusEndpoints();
app.MapTelegramSettingsEndpoints();

await app.RunAsync();
return 0;
