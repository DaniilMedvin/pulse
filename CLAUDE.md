# CLAUDE.md

Инструкции для Claude в этом репозитории. **Код пишет Claude** — весь: бэкенд, тесты, инфраструктура, страница статуса.

## Что читать перед работой

| Файл | Когда |
|---|---|
| `docs/STATE.md` | Всегда, первым делом. Текущее состояние проекта |
| Этот файл | Всегда. Архитектура, соглашения, структура папок |
| `docs/PLAN.md` | Когда нужен контекст шага (S2.1, S5.2 и т.д.) |
| `docs/DECISIONS.md` | Перед предложением, затрагивающим архитектуру |

## О проекте

Pulse — свой мониторинг доступности сайтов, аналог Uptime Kuma. Фоновый сервис раз в N секунд проверяет сайты, хранит статус и время ответа, при смене статуса пишет в Telegram. Страница статуса показывает uptime за 24 часа и 7 дней. Доступ только по аккаунту: владелец создаётся при старте и заводит пользователей, у каждого свои мониторы и свой бот (D15, D16). Учебный проект на 7 дней, вайбкодинг. Первый реальный монитор — `dev.fishsnackmarket.com.ua` из Rampa.

**Не делаем в v1:** регистрацию, смену и сброс пароля, роли кроме владельца, проверки TCP/ping/DNS, несколько каналов уведомлений.

## Роли

**Разработчик:** ставит задачу, принимает решения, читает код, проверяет руками, пушит и вливает в `main`.

**Claude:** пишет код и тесты, запускает сборку и тесты сам, объясняет новое, ведёт `docs/STATE.md` и `docs/DECISIONS.md`, коммитит части в ветку.

## Ритм работы

1. Перед шагом — короткая схема псевдокодом или ASCII и разбивка на части.
2. Дальше по одной части: Claude пишет код → собирает и гоняет тесты → объясняет, что сделал и что нового → разработчик проверяет → коммит.
3. К следующему шагу не переходить без явного «готово».
4. Решение, затрагивающее архитектуру, — сначала спросить и предложить запись в `docs/DECISIONS.md`, потом код.
5. Новая папка вне структуры ниже — назвать какая и куда, спросить подтверждение.

Схема перед шагом — в таком виде:

```
[CheckWorker] тик PeriodicTimer раз в Checker:TickSeconds
    → [DB] мониторы, у которых LastCheckedAt + Interval <= now
    → Parallel.ForEachAsync(due, MaxParallelism)
        → [SiteChecker].CheckAsync(url, expectedCode, ct)   — таймаут, Stopwatch
    → [DB] INSERT checks + UPDATE monitors.last_status     — одним SaveChanges
    → для сменивших статус: [TelegramNotifier].SendAsync   — после сохранения, ошибка не роняет тик
```

## Как объяснять

Код пишет Claude, но разработчик должен понимать каждую строку — проект учебный.

- **Новое — подробно, с азов.** Список нового — раздел «Уровень разработчика». После части: что это за тип или приём, зачем, как работает внутри, откуда берётся (пакет, пространство имён, регистрация).
- **Знакомое — одной фразой.** Не пересказывать CRUD и EF Core.
- **Почему, а не только как.** Где за решением стоит причина — «было — стало», что сломается при другом выборе, чем платим.
- **Каждый новый термин — при первом появлении**, коротко и с примером.
- **Грабли называть заранее**, особенно многопоточные: `DbContext` из параллельных задач, scoped-сервис в синглтоне, отмена через `CancellationToken`.
- **Проверять опытом, а не памятью:** собрать, запустить, посмотреть SQL и логи.
- **Свою ошибку называть прямо**, если она была в прошлом сообщении.
- Большой текст за раз не работает — отвечать частями.

## Стек

| Слой | Технология |
|---|---|
| Платформа | .NET 11 (D13), ASP.NET Core, Minimal API (D7) |
| Фон | `BackgroundService` + `PeriodicTimer`, время через `TimeProvider` (D10) |
| HTTP | `IHttpClientFactory`, typed clients |
| Данные | EF Core, PostgreSQL 17, Npgsql |
| Доступ | Cookie-аутентификация ASP.NET Core, `PasswordHasher<T>`, `AddRateLimiter` на вход (D15) |
| Уведомления | Telegram Bot API через `HttpClient`, без пакета (D6), свой бот у пользователя (D16) |
| Фронт | HTML, CSS, JS без сборки, раздаётся из `wwwroot/` (D9) |
| Тесты | xUnit, Testcontainers (PostgreSQL) |
| Инфраструктура | Docker Compose, GitHub Actions |

## Структура решения

Один проект API и один проект тестов (D1). Внутри — папки по фичам, не по слоям.

```
Pulse/
├── Pulse.slnx
├── src/Pulse.Api/
│   ├── Users/             — User, вход и выход, пользователи для владельца, OwnerBootstrapper, OwnerOptions, hash-password
│   ├── Monitors/          — SiteMonitor, MonitorStatus, эндпоинты CRUD, DTO, проверка входа
│   ├── Checks/            — Check, SiteChecker (typed HttpClient), CheckRunner (один тик), CheckWorker (цикл), CleanupWorker, CheckerOptions
│   ├── Notifications/     — TelegramNotifier, тексты сообщений, настройка бота пользователя
│   ├── Status/            — GET /api/status: uptime, среднее время, последние проверки
│   ├── Data/              — AppDbContext, конфигурации сущностей, Migrations/
│   ├── wwwroot/           — страница статуса и управления, страница входа
│   └── Program.cs
├── tests/Pulse.Tests/
│   ├── Unit/              — чистая логика: смена статуса, расчёт uptime, проверка входа
│   └── Integration/       — API и воркеры на настоящем PostgreSQL
├── docker-compose.yml     — postgres, api, test-nginx (для проверки «упал/поднялся»)
├── Dockerfile
├── .github/workflows/ci.yml
└── docs/
```

## Модель данных

```
users
─────────────────────────
id                 int PK
login              text unique
password_hash      text                — PasswordHasher<T>, не пароль
is_owner           bool
telegram_bot_token text null           — API не отдаёт
telegram_chat_id   text null
created_at         timestamptz

monitors                              checks
─────────────────────────             ─────────────────────────────
id                int PK              id               bigint PK
user_id           int FK → users (cascade)             monitor_id       int FK → monitors (cascade)
name              text                checked_at       timestamptz
url               text                is_up            bool
interval_seconds  int                 status_code      int null     — null, если ответа не было
expected_status   int                 response_time_ms int
last_status       text (Unknown/Up/Down)               error            text null    — таймаут, DNS, отказ соединения
last_checked_at   timestamptz null
down_since        timestamptz null    INDEX (monitor_id, checked_at)
created_at        timestamptz
```

- Сущность называется `SiteMonitor`, а не `Monitor`: `System.Threading.Monitor` в неявных `using` (D3).
- Текущий статус хранится в строке монитора, уведомление — только при смене `Up ↔ Down` (D5). `Unknown → Up` не уведомляет, `Unknown → Down` уведомляет.

## API

| Метод | Путь | Что |
|---|---|---|
| POST | `/api/auth/login` | Вход, ставит cookie. Единственный, кроме `/health`, без входа |
| POST | `/api/auth/logout` | Выход |
| GET | `/api/auth/me` | Кто вошёл: логин, владелец ли |
| GET/POST/DELETE | `/api/users`, `/api/users/{id}` | Пользователи, только владелец. Логин занят — 400, владельца удалить — 409 |
| GET/PUT/DELETE | `/api/me/telegram` | Свой бот: токен только на запись (пустой в `PUT` — оставить прежний), `chat_id`; `DELETE` — выключить |
| GET | `/api/monitors` | Список своих мониторов |
| GET | `/api/monitors/{id}` | Один монитор |
| POST | `/api/monitors` | Создать, 201 с `Location` |
| PUT | `/api/monitors/{id}` | Изменить |
| DELETE | `/api/monitors/{id}` | Удалить вместе с проверками, 204 |
| GET | `/api/status` | Сводка своих мониторов для страницы статуса |
| GET | `/health` | Жив ли процесс |

- Ошибки — `ProblemDetails` (`Results.ValidationProblem`, `Results.NotFound`).
- Закрыто по умолчанию (`FallbackPolicy`): новый эндпоинт требует вход, открытый — только с явным `AllowAnonymous()`. Статика `wwwroot` открыта — данных в ней нет.
- Без входа — 401 (не редирект), не владелец на `/api/users` — 403, чужой монитор — 404 (D16).
- Входные данные: URL абсолютный и только `http`/`https`; интервал от 10 до 86400 секунд; ожидаемый код 100–599. Проверка в эндпоинте, без FluentValidation — один DTO.
- JSON в `camelCase`, даты в ISO 8601 UTC.

## Соглашения по коду

- Приватные поля `_camelCase`; классы, методы, свойства `PascalCase`; интерфейсы `IName`.
- Асинхронные методы заканчиваются на `Async` и принимают `CancellationToken` последним параметром — и передают его дальше.
- DTO — `record`, сущности — `class`.
- Пространства имён совпадают с путём папки, file-scoped.
- `Nullable` включён, предупреждения — ошибки (`TreatWarningsAsErrors`).
- Интерфейс — только когда есть вторая реализация или подмена в тестах. `HttpClient` в тестах подменяется через `HttpMessageHandler`, интерфейс ради этого не нужен.
- Настройки — Options pattern: класс `XxxOptions` с `SectionName`, `ValidateDataAnnotations().ValidateOnStart()`.
- Текущее время — только `TimeProvider`, никогда `DateTime.UtcNow` напрямую.

## Фоновые службы и параллельность

- `BackgroundService` — синглтон. `DbContext` — scoped. Внутри воркера каждый тик создаёт свой scope через `IServiceScopeFactory`.
- `DbContext` не потокобезопасен. Параллельно идут только HTTP-проверки; результаты собираются и сохраняются одним `SaveChangesAsync` после.
- Один упавший тик не должен убить воркер: исключение тика ловится и логируется, цикл продолжается. Отмену (`OperationCanceledException` при остановке) не логировать как ошибку.
- Таймаут проверки — свой `CancellationTokenSource` со сроком, связанный с токеном остановки. Таймаут — это «упал», остановка приложения — нет.
- Уведомление отправляется после сохранения статуса. Сбой Telegram пишется в лог и не проваливает тик.

## Работа с базой

- Даты в UTC, `timestamptz`.
- Имена таблиц и колонок `snake_case` (`EFCore.NamingConventions`).
- Сводка статуса считается в SQL (`Count`, `Average` с фильтром по `checked_at`), не загрузкой всех проверок в память.
- Массовое удаление — `ExecuteDeleteAsync`.
- Миграции применяются при старте приложения (D8).

## Безопасность

- Строка подключения и хеш пароля владельца — в User Secrets локально и в `.env` на сервере. В `appsettings.json` и в репозиторий не попадают.
- Токены ботов пользователей — в базе (D16). API их не отдаёт, в лог не пишем.
- Каждый запрос к мониторам и сводке фильтруется по вошедшему пользователю. Новый эндпоинт без фильтра открывает чужие данные — на каждый тест «чужой не виден».
- Токен бота стоит в адресе запроса: логирование `HttpClient` пишет адрес — категорию `System.Net.Http.HttpClient.Telegram` глушить до `Warning`.
- Проверяемые адреса — только `http`/`https`.

## Тесты

- Юнит — на чистую логику: смена статуса и нужно ли уведомлять, проверка входных данных, расчёт uptime.
- Интеграционные — `WebApplicationFactory` + Testcontainers с настоящим PostgreSQL. In-memory базу не используем.
- Внешний HTTP в тестах — свой `HttpMessageHandler`, без настоящих запросов в сеть.
- Время в тестах — `FakeTimeProvider` (`Microsoft.Extensions.TimeProvider.Testing`).
- Тест настоящий, если краснеет после удаления проверяемой логики. У каждой границы два теста: последнее допустимое и первое недопустимое значение.

## Комментарии в коде

Лениво. Комментарий ставится только в двух случаях:

1. **Конфигурация и регистрация сервисов** — `Program.cs`, `OnModelCreating`, настройка `HttpClient`, воркеров, Options. Каждая конфигурация подписана: короткая метка «что здесь», одна строка.
2. **Важное неочевидное место** в логике — то, что читатель не поймёт из кода и сломает, «упростив». Пишем почему, а не что.

Остальное — сущности, DTO, эндпоинты, очевидный код — не комментируем.

```csharp
// Проверки в фоне, в том же процессе
builder.Services.AddHostedService<CheckWorker>();

// Токен бота в адресе — не пишем адреса запросов в лог
builder.Logging.AddFilter("System.Net.Http.HttpClient.Telegram", LogLevel.Warning);
```

Обход с известным пределом — `// shortcut: <предел>, <когда переделать>`.

## Уровень разработчика

**Уверенно — объяснять коротко:** C#, ООП, LINQ, async/await, ASP.NET Core, внедрение зависимостей, EF Core и миграции, PostgreSQL, REST и коды ответов, DTO, Options pattern, xUnit, Docker Compose.

**Новое — объяснять подробно, с азов:** `BackgroundService` и `PeriodicTimer`, `IHttpClientFactory` и typed clients, таймауты и `CancellationToken` (связанные источники отмены), `Parallel.ForEachAsync` и `SemaphoreSlim`, `TimeProvider` и `FakeTimeProvider`, Telegram Bot API, Minimal API, Testcontainers, GitHub Actions, ванильный JS для страницы.

## Definition of Done

- Собирается без ошибок и предупреждений
- Тесты зелёные, на новую логику есть тест
- Проверено руками (запрос, лог, страница)
- `docs/STATE.md` обновлён
- Закоммичено в ветку, не в `main`

## Git

Ветка, коммиты и PR используют один и тот же идентификатор шага — так их легко связать друг с другом и с `docs/PLAN.md`.

### Коммиты

- Conventional commits со скоупом шага: `feat(S2.1): add check worker with periodic timer`
- **Типы:** `feat` — новая возможность, `fix` — исправление, `test` — только тесты, `refactor` — переделка без смены поведения, `docs` — документация, `chore` — сборка, CI, конфиги, Docker
- **Заголовок:** на английском, повелительное наклонение (`add`, не `added`), с маленькой буквы, без точки, до 72 символов
- Одна часть шага — один коммит. Каждый коммит собирается и проходит тесты
- Claude коммитит сам после каждой части. Пушит и вливает разработчик
- Автор коммита — только разработчик (из `git config`). Без трейлера `Co-Authored-By` и любых упоминаний Claude в сообщении
- Документацию коммитить вместе с кодом

### Ветки

`feature/S2-1-check-worker`, `fix/telegram-timeout`. Одна ветка — один шаг, от свежего `main`, после слияния удаляется.

### Pull Request

Один шаг — один PR. Claude даёт готовый заголовок и заполненное тело, разработчик создаёт PR.

**Заголовок:** `<тип>(S<шаг>): <глагол> <что>`

- Тип — главного изменения шага, скоуп — как у коммитов.
- Описание — 3–6 слов, на английском, с повелительного глагола, с маленькой буквы, без точки.
- Проверка: «If merged, this PR will **…**» читается естественно. `add check worker` ✅, `check worker done` ❌.
- Глаголы: `add`, `fix`, `remove`, `rename`, `extract`, `move`, `update`, `set up` (настройка).
- Описывает результат всего шага, а не процесс. Один коммит в PR — заголовок совпадает с ним.

| Шаг | Ветка | Заголовок PR |
|---|---|---|
| S1.1 | `feature/S1-1-skeleton` | `chore(S1.1): set up solution skeleton and ci` |
| S1.3 | `feature/S1-3-monitors-crud` | `feat(S1.3): add monitors crud api` |
| S2.2 | `feature/S2-2-check-worker` | `feat(S2.2): add background check worker` |

**Тело** — по шаблону `.github/pull_request_template.md`, GitHub подставляет его сам.

**Слияние:** Rebase and merge — коммиты частей встают в `main` по одному, история линейная. Поэтому перед PR Claude проверяет, что каждый коммит ветки по формату. Конфликт при rebase — Create a merge commit после решения конфликта.

## Ведение STATE.md и DECISIONS.md

После каждой завершённой части Claude обновляет `docs/STATE.md`: «Готово», при необходимости «Известные грабли» и «Открытые вопросы». Новое архитектурное решение — запись в `docs/DECISIONS.md` до кода.
