# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:10.0.404 AS build
WORKDIR /source
COPY Directory.Build.props Directory.Packages.props global.json ./
COPY src/FactoryPulse.Api/FactoryPulse.Api.csproj src/FactoryPulse.Api/
COPY src/FactoryPulse.Application/FactoryPulse.Application.csproj src/FactoryPulse.Application/
COPY src/FactoryPulse.Domain/FactoryPulse.Domain.csproj src/FactoryPulse.Domain/
COPY src/FactoryPulse.Infrastructure/FactoryPulse.Infrastructure.csproj src/FactoryPulse.Infrastructure/
RUN dotnet restore src/FactoryPulse.Api/FactoryPulse.Api.csproj
COPY src/ src/
RUN dotnet publish src/FactoryPulse.Api/FactoryPulse.Api.csproj -c Release --no-restore -o /publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
RUN install -d -m 0700 -o "$APP_UID" /var/lib/factorypulse/data /var/lib/factorypulse/keys \
    && touch /var/lib/factorypulse/data/.keep /var/lib/factorypulse/keys/.keep
COPY --from=build /publish/ ./
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "FactoryPulse.Api.dll"]
