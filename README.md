# Pulse

Свой мониторинг доступности сайтов, аналог Uptime Kuma. Фоновый сервис раз в N секунд проверяет сайты, хранит статус и время ответа, при падении и восстановлении пишет в Telegram. Страница показывает uptime за 24 часа и 7 дней и последние 60 проверок каждого сайта.

![Страница статуса](docs/screenshot-status-light.png)

| Тёмная тема | Телефон |
|---|---|
| ![Тёмная тема](docs/screenshot-status-dark.png) | <img src="docs/screenshot-phone.png" alt="Телефон" width="260"> |

## Что умеет

- **Проверки по расписанию.** HTTP/HTTPS, свой интервал у каждого монитора (10 с — сутки), ожидаемый код ответа, таймаут. До 10 проверок параллельно, упавшая проверка не останавливает остальные.
- **Сообщения в Telegram.** Только при смене статуса: «упал» с кодом или ошибкой, «поднялся» — сколько лежал. У каждого пользователя свой бот.
- **Страница статуса.** Uptime за 24 часа и 7 дней, среднее время ответа, полоска из 60 последних проверок с подсказкой. Обновляется сама каждые 10 секунд, светлая и тёмная тема, работает с телефона.
- **Управление со страницы.** Мониторы, бот, пользователи — без `curl`.
- **Доступ по аккаунту.** Регистрации нет: владелец создаётся при первом старте и заводит остальных. Каждый видит только свои мониторы. Лимит попыток входа.
- **История 30 дней.** Старые проверки удаляются раз в сутки.

| Вход | Бот Telegram |
|---|---|
| ![Вход](docs/screenshot-login.png) | ![Бот Telegram](docs/screenshot-bot-dialog.png) |

## Как устроено

Один процесс ASP.NET Core: API, страница из `wwwroot/` без сборки фронта и фоновые воркеры. Данные — PostgreSQL.

```
[CheckWorker] тик раз в 5 с (Checker:TickSeconds)
    → мониторы, которым пора
    → параллельно HTTP-проверки, у каждой свой таймаут
    → одним SaveChanges: строки в checks + статус монитора
    → сменился Up ↔ Down — сообщение через бота владельца монитора
```

**Стек:** .NET 11, ASP.NET Core Minimal API, `BackgroundService` + `PeriodicTimer`, EF Core + PostgreSQL 17, Telegram Bot API через `HttpClient`, ванильные HTML/CSS/JS, xUnit + Testcontainers, Docker Compose.

Учебный проект. План — `docs/PLAN.md`, текущее состояние — `docs/STATE.md`, решения — `docs/DECISIONS.md`, соглашения — `CLAUDE.md`.

## Что нужно

- .NET SDK 11 (версия закреплена в `global.json`)
- Docker с Compose

## Разработка

```bash
cp .env.example .env              # поменять POSTGRES_PASSWORD
docker compose up -d --wait postgres   # только база, 127.0.0.1:5434: api из compose гонял бы проверки параллельно с dotnet run
dotnet user-secrets set "ConnectionStrings:Postgres" \
  "Host=localhost;Port=5434;Database=pulse;Username=pulse;Password=<пароль из .env>" \
  --project src/Pulse.Api
# владелец создаётся при первом старте; хранится хеш, пароль вводится скрыто
dotnet user-secrets set "Owner:Login" "<логин>" --project src/Pulse.Api
# --no-build: иначе dotnet run пишет «Сборка…» в stdout, и она попадёт в секрет вместе с хешем
dotnet build src/Pulse.Api -v q
dotnet user-secrets set "Owner:PasswordHash" "$(dotnet run --no-build --project src/Pulse.Api -- hash-password)" --project src/Pulse.Api
dotnet run --project src/Pulse.Api
```

Проверка: `curl http://localhost:<порт из вывода>/health` → `Healthy`, в логе — `Owner <логин> created`. Дальше — страница по тому же адресу, вход владельцем.

## Всё в Docker

```bash
cp .env.example .env              # пароль базы, OWNER_LOGIN и OWNER_PASSWORD_HASH (хеш — командой выше)
docker compose up -d --build --wait
```

Страница — `http://127.0.0.1:8080` (порт — `PULSE_PORT` в `.env`). Первые секунды после старта уходят на миграции. Сайт для проверки «упал/поднялся» — монитор на `http://test-nginx`, затем `docker compose stop test-nginx` и `start`.

## На сервере

Pulse слушает только `127.0.0.1`, наружу — через nginx на машине с TLS. Блок nginx:

```nginx
server {
    server_name pulse.example.com;

    # Один адрес клиента: по нему Pulse считает лимит входа. Proto — для Secure у cookie
    proxy_set_header Host              $host;
    proxy_set_header X-Forwarded-For   $remote_addr;
    proxy_set_header X-Forwarded-Proto $scheme;

    location / {
        client_max_body_size 64k;
        proxy_pass http://127.0.0.1:8080;
    }

    listen 80;
}
```

```bash
sudo nginx -t && sudo systemctl reload nginx
sudo certbot --nginx -d pulse.example.com     # сертификат, 443 и редирект с http
```

Заголовкам `X-Forwarded-*` Pulse верит только от подсети compose (`PULSE_SUBNET`, по умолчанию `172.30.0.0/24`) — подробности в D18. За Cloudflare настоящий адрес клиента nginx берёт из `CF-Connecting-IP` (`real_ip_header`, только от адресов Cloudflare).

## Бот Telegram

У каждого пользователя свой бот — «Настройки → Бот Telegram» на странице.

1. Создать бота у [@BotFather](https://t.me/BotFather), скопировать токен.
2. Написать боту любое сообщение и открыть `https://api.telegram.org/bot<токен>/getUpdates` — число в `chat.id` (у группы — с минусом).
3. Ввести токен и Chat ID в окне. Токен страница больше не показывает — только «подключён».

## Забыл пароль владельца

Сброса в v1 нет. Владелец создаётся только при первом старте, поэтому новый хеш пишем прямо в базу:

```bash
dotnet build src/Pulse.Api -v q
dotnet run --no-build --project src/Pulse.Api -- hash-password     # новый пароль дважды, на экране — хеш
docker compose exec postgres psql -U pulse -d pulse \
  -c "update users set password_hash = '<хеш>' where is_owner"
```

На сервере — та же команда `docker compose exec` в папке Pulse. Тот же хеш — в `OWNER_PASSWORD_HASH` в `.env` и в `Owner:PasswordHash` в User Secrets, чтобы не разъехались.

## Тесты

```bash
dotnet test
```

Нужен запущенный Docker: интеграционные тесты поднимают свой PostgreSQL через Testcontainers. Локальная база из compose им не нужна.

## Миграции

Применяются сами при старте приложения. Новая миграция:

```bash
dotnet tool restore     # один раз: ставит dotnet-ef из dotnet-tools.json
dotnet ef migrations add <Имя> --project src/Pulse.Api --output-dir Data/Migrations
```

## Перед коммитом

```bash
dotnet format          # то же форматирование, что проверяет CI
```
