# syntax=docker/dockerfile:1
# Multi-target build for the API and the Worker.
#   docker build --target api    -t simtracehub-api    backend
#   docker build --target worker -t simtracehub-worker backend

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
# Restore first (better layer caching)
COPY Directory.Build.props SimTraceHub.sln ./
COPY SimTraceHub.Domain/SimTraceHub.Domain.csproj SimTraceHub.Domain/
COPY SimTraceHub.Application/SimTraceHub.Application.csproj SimTraceHub.Application/
COPY SimTraceHub.Infrastructure/SimTraceHub.Infrastructure.csproj SimTraceHub.Infrastructure/
COPY SimTraceHub.Api/SimTraceHub.Api.csproj SimTraceHub.Api/
COPY SimTraceHub.Worker/SimTraceHub.Worker.csproj SimTraceHub.Worker/
RUN dotnet restore SimTraceHub.Api/SimTraceHub.Api.csproj && dotnet restore SimTraceHub.Worker/SimTraceHub.Worker.csproj
COPY SimTraceHub.Domain/ SimTraceHub.Domain/
COPY SimTraceHub.Application/ SimTraceHub.Application/
COPY SimTraceHub.Infrastructure/ SimTraceHub.Infrastructure/
COPY SimTraceHub.Api/ SimTraceHub.Api/
COPY SimTraceHub.Worker/ SimTraceHub.Worker/
RUN dotnet publish SimTraceHub.Api/SimTraceHub.Api.csproj -c Release -o /out/api --no-restore \
 && dotnet publish SimTraceHub.Worker/SimTraceHub.Worker.csproj -c Release -o /out/worker --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine AS api
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_RUNNING_IN_CONTAINER=true
RUN apk add --no-cache krb5-libs tzdata && mkdir -p /data/storage && chown -R app:app /data
COPY --from=build /out/api .
USER app
EXPOSE 8080
HEALTHCHECK --interval=10s --timeout=3s --start-period=20s --retries=5 \
  CMD wget -qO- http://127.0.0.1:8080/health/ready >/dev/null || exit 1
ENTRYPOINT ["dotnet", "SimTraceHub.Api.dll"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine AS worker
WORKDIR /app
RUN apk add --no-cache krb5-libs tzdata && mkdir -p /data/storage && chown -R app:app /data
COPY --from=build /out/worker .
USER app
ENTRYPOINT ["dotnet", "SimTraceHub.Worker.dll"]
