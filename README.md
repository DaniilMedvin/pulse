# Pulse

Мониторинг доступности сайтов, аналог Uptime Kuma. Фоновый сервис проверяет сайты по расписанию, хранит статус и время ответа, при падении и восстановлении пишет в Telegram. Страница статуса показывает uptime за 24 часа и 7 дней.

Учебный проект. План — `docs/PLAN.md`, текущее состояние — `docs/STATE.md`, архитектура и соглашения — `CLAUDE.md`.

## Что нужно

- .NET SDK 11 (версия закреплена в `global.json`)
- Docker с Compose

## Запуск с нуля

```bash
cp .env.example .env              # поменять POSTGRES_PASSWORD
docker compose up -d --wait postgres   # только база, 127.0.0.1:5434: api из compose гонял бы проверки параллельно с dotnet run
dotnet user-secrets set "ConnectionStrings:Postgres" \
  "Host=localhost;Port=5434;Database=pulse;Username=pulse;Password=<пароль из .env>" \
  --project src/Pulse.Api
# владелец создаётся при первом старте; хранится хеш, пароль вводится скрыто
dotnet user-secrets set "Owner:Login" "<логин>" --project src/Pulse.Api
dotnet user-secrets set "Owner:PasswordHash" "$(dotnet run --project src/Pulse.Api -- hash-password)" --project src/Pulse.Api
dotnet run --project src/Pulse.Api
```

Проверка: `curl http://localhost:<порт из вывода>/health` → `Healthy`, в логе — `Owner <логин> created`.

Уведомления в Telegram — у каждого пользователя свой бот, задаётся после входа:

```bash
# токен — от @BotFather; chat_id — из https://api.telegram.org/bot<токен>/getUpdates после первого сообщения боту
curl -c jar -X POST localhost:<порт>/api/auth/login -H 'Content-Type: application/json' -d '{"login":"<логин>","password":"<пароль>"}'
curl -b jar -X PUT localhost:<порт>/api/me/telegram -H 'Content-Type: application/json' -d '{"botToken":"<токен>","chatId":"<chat_id>"}'
```

## Всё в Docker

```bash
cp .env.example .env              # пароль базы, OWNER_LOGIN и OWNER_PASSWORD_HASH
docker compose up -d --build --wait
```

Страница — `http://127.0.0.1:8080`. Наружу — через nginx с TLS на машине, он передаёт `X-Forwarded-For` и `X-Forwarded-Proto` (D18).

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
