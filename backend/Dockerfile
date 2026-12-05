# SDS API imajı: .NET 8 yayımı ve PostgreSQL 16 istemci araçları; root olmayan kullanıcıyla çalışır.
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY backend/SDS.Domain/SDS.Domain.csproj SDS.Domain/
COPY backend/SDS.Application/SDS.Application.csproj SDS.Application/
COPY backend/SDS.Infrastructure/SDS.Infrastructure.csproj SDS.Infrastructure/
COPY backend/SDS.Api/SDS.Api.csproj SDS.Api/
RUN dotnet restore SDS.Api/SDS.Api.csproj
COPY backend/ ./
RUN dotnet publish SDS.Api/SDS.Api.csproj --configuration Release --no-restore --output /app

FROM mcr.microsoft.com/dotnet/aspnet:8.0
RUN apt-get update \
    && apt-get install -y --no-install-recommends ca-certificates curl \
    && install -d /usr/share/postgresql-common/pgdg \
    && curl -fsSL -o /usr/share/postgresql-common/pgdg/apt.postgresql.org.asc https://www.postgresql.org/media/keys/ACCC4CF8.asc \
    && . /etc/os-release \
    && echo "deb [signed-by=/usr/share/postgresql-common/pgdg/apt.postgresql.org.asc] https://apt.postgresql.org/pub/repos/apt ${VERSION_CODENAME}-pgdg main" > /etc/apt/sources.list.d/pgdg.list \
    && apt-get update \
    && apt-get install -y --no-install-recommends postgresql-client-16 \
    && rm -rf /var/lib/apt/lists/*
RUN install -d -o "$APP_UID" -g "$APP_UID" -m 0750 /var/lib/sds/backups
WORKDIR /app
COPY --from=build /app ./
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "SDS.Api.dll"]
