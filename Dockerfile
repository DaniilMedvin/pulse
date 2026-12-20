# Сборка: SDK только на этом этапе, в итоговый образ не попадает
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

# Сначала только файлы проекта: слой restore берётся из кеша, пока не поменялись пакеты
COPY global.json Directory.Build.props ./
COPY src/Pulse.Api/Pulse.Api.csproj src/Pulse.Api/
RUN dotnet restore src/Pulse.Api/Pulse.Api.csproj

COPY src/Pulse.Api/ src/Pulse.Api/
RUN dotnet publish src/Pulse.Api/Pulse.Api.csproj -c Release --no-restore -o /app

# Запуск: только среда ASP.NET Core, без SDK
FROM mcr.microsoft.com/dotnet/aspnet:11.0
WORKDIR /app
COPY --from=build /app .

# Ключи Data Protection (ими подписана cookie входа) ASP.NET Core сам кладёт в $HOME/.aspnet. Каталог заранее с владельцем app:
# том, смонтированный в него, берёт этого владельца, а созданный Docker на пустом месте был бы root и недоступен на запись
RUN mkdir -p /home/app/.aspnet/DataProtection-Keys && chown -R $APP_UID /home/app/.aspnet

# Не root: пользователь app (APP_UID) уже заведён в образе, порт по умолчанию 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Pulse.Api.dll"]
