# Pulse

Мониторинг доступности сайтов, аналог Uptime Kuma. Фоновый сервис проверяет сайты по расписанию, хранит статус и время ответа, при падении и восстановлении пишет в Telegram. Страница статуса показывает uptime за 24 часа и 7 дней.

Учебный проект. План — `docs/PLAN.md`, текущее состояние — `docs/STATE.md`, архитектура и соглашения — `CLAUDE.md`.

## Что нужно

- .NET SDK 11 (версия закреплена в `global.json`)
- Docker с Compose

## Запуск с нуля

```bash
cp .env.example .env              # поменять POSTGRES_PASSWORD
docker compose up -d --wait       # PostgreSQL на 127.0.0.1:5434
dotnet user-secrets set "ConnectionStrings:Postgres" \
  "Host=localhost;Port=5434;Database=pulse;Username=pulse;Password=<пароль из .env>" \
  --project src/Pulse.Api
dotnet run --project src/Pulse.Api
```

Проверка: `curl http://localhost:<порт из вывода>/health` → `Healthy`.

Уведомления в Telegram (без них приложение работает, в лог при старте — предупреждение):

```bash
# токен — от @BotFather; chat_id — из https://api.telegram.org/bot<токен>/getUpdates после первого сообщения боту
dotnet user-secrets set "Telegram:BotToken" "<токен>" --project src/Pulse.Api
dotnet user-secrets set "Telegram:ChatId" "<chat_id>" --project src/Pulse.Api
```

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
