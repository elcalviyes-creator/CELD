# ---------- Etapa 1: compilar el cliente React + TypeScript ----------
FROM node:22-alpine AS client
WORKDIR /client
COPY client/package.json client/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY client/ ./
ENV CELD_CLIENT_OUT=/client/dist
RUN npm run build

# ---------- Etapa 2: compilar y publicar la API ----------
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Primero solo los .csproj: la restauración queda en caché si no cambian las dependencias
COPY src/Celd.Domain/Celd.Domain.csproj src/Celd.Domain/
COPY src/Celd.Application/Celd.Application.csproj src/Celd.Application/
COPY src/Celd.Infrastructure/Celd.Infrastructure.csproj src/Celd.Infrastructure/
COPY src/Celd.Api/Celd.Api.csproj src/Celd.Api/
RUN dotnet restore src/Celd.Api/Celd.Api.csproj

COPY src/ src/
COPY --from=client /client/dist src/Celd.Api/wwwroot/
RUN dotnet publish src/Celd.Api/Celd.Api.csproj -c Release -o /app --no-restore /p:UseAppHost=false

# ---------- Etapa 3: imagen final, solo el runtime ----------
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app

# SHA del commit para identificar la versión (Render además expone RENDER_GIT_COMMIT)
ARG GIT_SHA=desconocido
ENV GIT_SHA=$GIT_SHA \
    ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_RUNNING_IN_CONTAINER=true

COPY --from=build /app .

# La imagen oficial trae el usuario sin privilegios "app": la aplicación no corre como root
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Celd.Api.dll"]
