# =============================================================================
# CineRush - Production Multi-Stage Dockerfile (.NET 10 LTS + TypeScript esbuild)
# - Runs as non-root ($APP_UID)
# - Dynamically binds to $PORT (Render / Container Apps / Cloud Run compatible)
# =============================================================================

# Stage 1: Build TypeScript frontend bundles (SignalR seat map, notifications, QR scanner)
FROM node:22-alpine AS frontend-build
WORKDIR /frontend
COPY src/CineRush.Web/package.json src/CineRush.Web/package-lock.json* ./
RUN npm ci --no-audit --no-fund
COPY src/CineRush.Web/tsconfig.json src/CineRush.Web/eslint.config.mjs src/CineRush.Web/.prettierrc.json ./
COPY src/CineRush.Web/wwwroot/ts ./wwwroot/ts
COPY src/CineRush.Web/wwwroot/js/site.js ./wwwroot/js/site.js
RUN npm run typecheck && npm run lint && npm run build

# Stage 2: Restore & publish .NET 10 solution
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS dotnet-build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src

# Copy csproj files first for optimal Docker layer caching
COPY src/CineRush.Domain/CineRush.Domain.csproj src/CineRush.Domain/
COPY src/CineRush.Application/CineRush.Application.csproj src/CineRush.Application/
COPY src/CineRush.Infrastructure/CineRush.Infrastructure.csproj src/CineRush.Infrastructure/
COPY src/CineRush.Web/CineRush.Web.csproj src/CineRush.Web/
RUN dotnet restore src/CineRush.Web/CineRush.Web.csproj

# Copy full source and compiled TypeScript bundles
COPY src/ src/
COPY --from=frontend-build /frontend/wwwroot/js/dist src/CineRush.Web/wwwroot/js/dist

RUN dotnet publish src/CineRush.Web/CineRush.Web.csproj \
    -c $BUILD_CONFIGURATION \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false

# Stage 3: Minimal non-root runtime image
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

ENV ASPNETCORE_ENVIRONMENT=Production
ENV DOTNET_EnableDiagnostics=0
ENV PORT=8080

COPY --from=dotnet-build /app/publish ./

# Official .NET images include built-in non-root user 'app' ($APP_UID = 1654)
USER $APP_UID
EXPOSE 8080

# Use exec so dotnet receives SIGTERM cleanly as PID 1 during Render restarts/deploys
ENTRYPOINT ["sh", "-c", "ASPNETCORE_URLS=http://+:${PORT:-8080} exec dotnet CineRush.Web.dll"]
